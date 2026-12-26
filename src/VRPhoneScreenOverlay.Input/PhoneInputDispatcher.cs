using System.Diagnostics;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Input;

public delegate ValueTask PhoneInputCommandSender(PhoneInputCommand command, CancellationToken cancellationToken);
public delegate ValueTask<PhoneInputWriteResult> PhoneInputResultSender(PhoneInputCommand command, CancellationToken cancellationToken);

public sealed record PhoneInputDispatcherSnapshot(long SentCommands, long ReplacedPointerMoves,
    int ReliableQueueDepth, double LastQueueDelayMilliseconds, bool IsFaulted)
{
    public InputDispatchDiagnostic? Details { get; init; }
}

public class InputDispatchException(string reasonCode, string message, Exception? inner = null) : InvalidOperationException(message, inner)
{
    public string ReasonCode { get; } = reasonCode;
}
public sealed class InputQueueRejectedException(string reasonCode) : InputDispatchException(reasonCode, "Input was not accepted by the bounded queue.");
public sealed class InputCommandSuppressedException(string reasonCode) : InputDispatchException(reasonCode, "Input was suppressed before its control write.");

public sealed class PhoneInputDispatcher : IAsyncDisposable
{
    public const int ReliableQueueCapacity = 64;
    private readonly object _gate = new();
    // 64 shared reliable entries + one reserved terminal per hand. Reserved termination preserves earlier
    // pointer order; termination can preempt buttons only after its Down is sent.
    // A queued Down keeps its earlier commands. Later Down admission is blocked.
    private readonly LinkedList<QueuedCommand> _reliable = new();
    private readonly SemaphoreSlim _available = new(0, 1);
    private readonly CancellationTokenSource _stopSource = new();
    private readonly PhoneInputResultSender _sender;
    private readonly Action? _abort;
    private readonly Action<InputDispatchDiagnostic>? _onFault;
    private readonly Task _worker, _watchdog;
    private Task? _disposeTask;
    // The sender remains single-owner. Each hand retains only its latest MOVE.
    private readonly PointerState _right = new(), _left = new();
    private sealed class PointerState
    {
        internal QueuedCommand? LatestMove, Terminal;
        internal PhoneInputCommand? Active;
        internal bool GestureOpen;
        internal long LogicalPointer;
    }

    private PointerState Pointer(long id) => id == PhoneTouchPointer.Left ? _left : _right;
    private QueuedCommand? _inFlight;
    private long _inFlightAt;
    private long _largestSequence;
    private long _sentCommands, _replacedMoves, _rejected, _reserved, _coalesced, _droppedMoves, _terminalAttempts, _terminalWrites;
    private long _discardedReliable, _discardedTerminals;
    private long _acceptedReliable, _acceptedMoves, _lastAcceptedSequence;
    private long _maintenance, _suppressed;
    private string? _lastSuppression;
    private double _lastQueueDelay;
    private InputDispatchException? _fault;
    private string? _failureType;
    private int? _failureHResult;
    private string? _secondaryFailureType;
    private int? _secondaryFailureHResult;
    private bool _pointerUnconfirmed;
    private string _termination = "none";
    private bool _stopping, _disposed, _aborted, _workerCompleted;
    private int _resourcesReleased;
    private Task _cancellation = Task.CompletedTask;

    public PhoneInputDispatcher(PhoneInputCommandSender sender, Action? abortPendingIo = null,
        Action<InputDispatchDiagnostic>? onFault = null)
        : this(Adapt(sender), abortPendingIo, onFault) { }

    public static PhoneInputDispatcher CreateWithResults(PhoneInputResultSender sender, Action? abortPendingIo = null,
        Action<InputDispatchDiagnostic>? onFault = null) => new(sender, abortPendingIo, onFault);

    private static PhoneInputResultSender Adapt(PhoneInputCommandSender sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        return async (command, token) => { await sender(command, token).ConfigureAwait(false); return new(true); };
    }

    private PhoneInputDispatcher(PhoneInputResultSender sender, Action? abortPendingIo,
        Action<InputDispatchDiagnostic>? onFault)
    {
        _sender = sender ?? throw new ArgumentNullException(nameof(sender));
        _abort = abortPendingIo;
        _onFault = onFault;
        _worker = RunAsync(_stopSource.Token);
        _watchdog = WatchAsync(_stopSource.Token);
    }

    // The session owner classifies the first failed operation. Historical server
    // output and subsequent cleanup errors are reported separately.
    public InputDispatchException? Failure { get { lock (_gate) { return _fault; } } }

    public PhoneInputDispatcherSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return new(_sentCommands, _replacedMoves, _reliable.Count, _lastQueueDelay, _fault is not null)
                {
                    Details = new(ReliableQueueCapacity, _reliable.Count, (_right.Terminal is null ? 0 : 1) + (_left.Terminal is null ? 0 : 1),
                    _rejected, _reserved, _coalesced, _droppedMoves, _terminalAttempts, _terminalWrites, _termination,
                    _pointerUnconfirmed || _right.Active is not null || _left.Active is not null || _inFlight?.Command.Kind == PhoneInputCommandKind.PointerDown,
                    _inFlight?.Command.Kind.ToString(), _fault?.ReasonCode, _failureType, _failureHResult, _workerCompleted)
                    {
                        SecondaryFailureType = _secondaryFailureType,
                        SecondaryFailureHResult = _secondaryFailureHResult,
                        DiscardedReliable = _discardedReliable,
                        DiscardedTerminals = _discardedTerminals,
                        AcceptedReliable = _acceptedReliable,
                        AcceptedMoves = _acceptedMoves,
                        LastAcceptedSequence = _lastAcceptedSequence,
                        MaintenanceCompletions = _maintenance,
                        SuppressedCommands = _suppressed,
                        LastSuppressionReason = _lastSuppression
                    }
                };
            }
        }
    }

    public ValueTask EnqueueAsync(PhoneInputCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task completion;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_fault is not null) { return ValueTask.FromException(_fault); }
            if (_stopping) { return Reject("PHONE_INPUT_STOPPING"); }
            _largestSequence = Math.Max(_largestSequence, command.Sequence);
            PointerState pointer = Pointer(command.PointerId);
            bool terminal = IsTerminal(command.Kind);
            if (command.Kind == PhoneInputCommandKind.PointerMove)
            {
                if (!pointer.GestureOpen || command.PointerId != pointer.LogicalPointer) { _droppedMoves++; return ValueTask.CompletedTask; }
                if (pointer.LatestMove is { } pending)
                {
                    pending.Command = command;
                    _replacedMoves++;
                }
                else { pointer.LatestMove = new(command, null); }
                _acceptedMoves++; _lastAcceptedSequence = command.Sequence;
                TryWake();
                return ValueTask.CompletedTask;
            }
            if (command.Kind == PhoneInputCommandKind.PointerDown && (pointer.GestureOpen || pointer.Terminal is not null))
            { return Reject("PHONE_INPUT_GESTURE_BUSY"); }
            if (terminal && pointer.GestureOpen && command.PointerId != pointer.LogicalPointer) { return Reject("PHONE_INPUT_POINTER_MISMATCH"); }
            if (terminal && pointer.Terminal is not null)
            {
                if (pointer.Terminal.Command.PointerId != command.PointerId) { return Reject("PHONE_INPUT_TERMINAL_BUSY"); }
                _coalesced++;
                _acceptedReliable++; _lastAcceptedSequence = command.Sequence;
                if (command.Kind == PhoneInputCommandKind.PointerCancel && pointer.Terminal.Command.Kind != PhoneInputCommandKind.PointerCancel)
                { pointer.Terminal.Command = command; }
                return WaitFor(pointer.Terminal.Completion!.Task, cancellationToken);
            }
            if (!terminal && _reliable.Count >= ReliableQueueCapacity) { return Reject("PHONE_INPUT_QUEUE_FULL"); }
            QueuedCommand queued = new(command, new(TaskCreationOptions.RunContinuationsAsynchronously));
            if (terminal)
            {
                if (pointer.LatestMove is not null)
                {
                    if (_reliable.Count < ReliableQueueCapacity - 1) { _reliable.AddLast(pointer.LatestMove); }
                    else { _replacedMoves++; _droppedMoves++; }
                    pointer.LatestMove = null;
                }
                pointer.GestureOpen = false;
                if (_reliable.Count == ReliableQueueCapacity) { pointer.Terminal = queued; _reserved++; }
                else { _reliable.AddLast(queued); }
            }
            else
            {
                _reliable.AddLast(queued);
                if (command.Kind == PhoneInputCommandKind.PointerDown) { pointer.GestureOpen = true; pointer.LogicalPointer = command.PointerId; }
            }
            completion = queued.Completion!.Task;
            _acceptedReliable++; _lastAcceptedSequence = command.Sequence;
            TryWake();
        }
        return WaitFor(completion, cancellationToken);
    }

    private ValueTask Reject(string reason) { _rejected++; return ValueTask.FromException(new InputQueueRejectedException(reason)); }
    private static ValueTask WaitFor(Task completion, CancellationToken token) => new(token.CanBeCanceled ? completion.WaitAsync(token) : completion);
    private static bool IsTerminal(PhoneInputCommandKind kind) => kind is PhoneInputCommandKind.PointerUp or PhoneInputCommandKind.PointerCancel;
    private static bool IsPointer(PhoneInputCommandKind kind) => kind is PhoneInputCommandKind.PointerDown or PhoneInputCommandKind.PointerMove or PhoneInputCommandKind.PointerUp or PhoneInputCommandKind.PointerCancel;

    public ValueTask DisposeAsync() { lock (_gate) { return new(_disposeTask ??= DisposeCoreAsync()); } }
    private async Task DisposeCoreAsync()
    {
        lock (_gate)
        {
            _disposed = true; _stopping = true; _left.GestureOpen = _right.GestureOpen = false;
            DropPending(cancel: true);
            TryWake();
        }
        try { await _worker.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            RequestCancellation();
            try { await _worker.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); }
            catch (TimeoutException) { Fail(new InputDispatchException("PHONE_INPUT_SHUTDOWN_TIMEOUT", "Owned sender did not finish shutdown."), abort: true); }
        }
        RequestCancellation();
        Task ownership = Task.WhenAll(_worker, _watchdog, _cancellation);
        if (ownership.IsCompleted) { CompleteOwnership(ownership); }
        else
        {
            // Lifecycle only: a non-cooperative sender retains these objects until it finishes.
            _ = ownership.ContinueWith(CompleteOwnership, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await _available.WaitAsync(token).ConfigureAwait(false);
                while (TryTake(out QueuedCommand queued))
                {
                    try
                    {
                        using CancellationTokenSource? terminal = queued.ShutdownTerminal ? new(TimeSpan.FromMilliseconds(500)) : null;
                        PhoneInputWriteResult result = await _sender(queued.Command, terminal?.Token ?? token).ConfigureAwait(false);
                        lock (_gate)
                        {
                            if (result.Written) { _sentCommands++; }
                            if (queued.Command.Kind == PhoneInputCommandKind.SynchronizeDisplayGeometry) { _maintenance++; }
                            if (result.SuppressionReason is not null) { _suppressed++; _lastSuppression = result.SuppressionReason; }
                            _lastQueueDelay = Math.Max(0, (DateTimeOffset.UtcNow - queued.Command.CreatedAt).TotalMilliseconds);
                            if (!_aborted)
                            {
                                PointerState pointer = Pointer(queued.Command.PointerId);
                                if (result.PointerTerminated)
                                {
                                    GeometryTerminated(_left, queued.Command);
                                    GeometryTerminated(_right, queued.Command);
                                    _termination = "sent-by-geometry";
                                }
                                if (result.Written)
                                {
                                    if (queued.Command.Kind == PhoneInputCommandKind.PointerDown) { pointer.Active = queued.Command; _termination = "active"; }
                                    else if (queued.Command.Kind == PhoneInputCommandKind.PointerMove && pointer.Active is not null) { pointer.Active = queued.Command; }
                                    else if (IsTerminal(queued.Command.Kind)) { pointer.Active = null; _termination = "sent"; }
                                }
                                else if (IsTerminal(queued.Command.Kind))
                                {
                                    _termination = pointer.Active is null ? "already-terminated" : "active";
                                    if (pointer.Active is { } active && pointer.Terminal is null &&
                                        !_reliable.Any(item => item.Command.PointerId == queued.Command.PointerId && (IsTerminal(item.Command.Kind) || item.Command.Kind == PhoneInputCommandKind.PointerDown)))
                                    { pointer.GestureOpen = true; pointer.LogicalPointer = active.PointerId; }
                                }
                                if (result.SuppressionReason is not null && queued.Command.Kind == PhoneInputCommandKind.PointerDown &&
                                    !HasPendingDown(pointer))
                                {
                                    pointer.GestureOpen = false;
                                    if (pointer.LatestMove is not null) { pointer.LatestMove = null; _droppedMoves++; }
                                    if (pointer.Active is null) { _termination = "suppressed"; }
                                }
                            }
                            if (result.Written && IsTerminal(queued.Command.Kind)) { _terminalWrites++; }
                            _inFlight = null;
                        }
                        if (result.SuppressionReason is { } reason) { queued.Completion?.TrySetException(new InputCommandSuppressedException(reason)); }
                        else { queued.Completion?.TrySetResult(); }
                    }
                    catch (Exception error)
                    {
                        InputDispatchException failure = error as InputDispatchException ?? new(
                            queued.ShutdownTerminal ? "PHONE_INPUT_TERMINATION_FAILED" : "PHONE_INPUT_SEND_FAILED", "Input transport write failed.", error);
                        Fail(failure, abort: true);
                        return;
                    }
                }
                lock (_gate) { if (_stopping || _fault is not null) { return; } }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { lock (_gate) { _inFlight = null; _workerCompleted = true; } }
    }

    private bool HasPendingDown(PointerState pointer) =>
        _reliable.Any(item => item.Command.Kind == PhoneInputCommandKind.PointerDown && Pointer(item.Command.PointerId) == pointer);

    private void GeometryTerminated(PointerState pointer, PhoneInputCommand current)
    {
        pointer.Active = null;
        if ((current.Kind == PhoneInputCommandKind.PointerDown && Pointer(current.PointerId) == pointer) || HasPendingDown(pointer)) { return; }
        pointer.GestureOpen = false;
        if (pointer.LatestMove is not null) { pointer.LatestMove = null; _droppedMoves++; }
    }

    private static PointerState? Older(PointerState right, QueuedCommand? first, PointerState left, QueuedCommand? second)
    {
        if (first is null) { return second is null ? null : left; }
        return second is null || first.Command.Sequence <= second.Command.Sequence ? right : left;
    }

    private bool TryTake(out QueuedCommand queued)
    {
        lock (_gate)
        {
            queued = null!;
            if (_aborted || _fault is not null) { return false; }
            if (_stopping)
            {
                if ((_right.Active ?? _left.Active) is not { } active) { return false; }
                queued = new(active with
                {
                    Sequence = _largestSequence < long.MaxValue ? _largestSequence + 1 : long.MaxValue,
                    Kind = PhoneInputCommandKind.PointerCancel,
                    CreatedAt = DateTimeOffset.UtcNow
                }, null, true);
            }
            else if (Older(_right, _right.Terminal, _left, _left.Terminal) is { } reserved)
            {
                LinkedListNode<QueuedCommand>? pointer = _reliable.First;
                if (reserved.Active is not null)
                {
                    while (pointer is not null && (!IsPointer(pointer.Value.Command.Kind) ||
                        pointer.Value.Command.Sequence > reserved.Terminal!.Command.Sequence)) { pointer = pointer.Next; }
                }
                if (pointer is not null) { queued = pointer.Value; _reliable.Remove(pointer); }
                else { queued = reserved.Terminal!; reserved.Terminal = null; }
            }
            else if (_reliable.First is { } first) { queued = first.Value; _reliable.RemoveFirst(); }
            else if (Older(_right, _right.LatestMove, _left, _left.LatestMove) is { } moving)
            { queued = moving.LatestMove!; moving.LatestMove = null; }
            else { return false; }
            _inFlight = queued;
            _inFlightAt = Stopwatch.GetTimestamp();
            if (IsTerminal(queued.Command.Kind)) { _terminalAttempts++; _termination = "sending"; }
            return true;
        }
    }

    private async Task WatchAsync(CancellationToken token)
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(100));
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                QueuedCommand? expired;
                lock (_gate)
                {
                    if (_workerCompleted) { return; }
                    TimeSpan budget = _inFlight?.ShutdownTerminal == true ? TimeSpan.FromMilliseconds(500) :
                        _inFlight is { } current && IsPointer(current.Command.Kind) ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(5);
                    expired = _inFlight is not null && Stopwatch.GetElapsedTime(_inFlightAt) >= budget ? _inFlight : null;
                }
                if (expired is not null && Fail(new InputDispatchException(expired.ShutdownTerminal ? "PHONE_INPUT_TERMINATION_TIMEOUT" : "PHONE_INPUT_SEND_TIMEOUT",
                    "Owned input write exceeded its deadline."), abort: true, expected: expired)) { return; }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private bool Fail(InputDispatchException error, bool abort, QueuedCommand? expected = null)
    {
        bool notify;
        bool shouldAbort;
        lock (_gate)
        {
            if (expected is not null && !ReferenceEquals(expected, _inFlight)) { return false; }
            if (expected is not null && _fault is not null) { return true; }
            notify = _fault is null;
            _fault ??= error;
            if (notify)
            {
                _failureType = error.InnerException?.GetType().FullName ?? error.GetType().FullName;
                _failureHResult = error.InnerException?.HResult ?? error.HResult;
            }
            else { _secondaryFailureType = error.InnerException?.GetType().FullName ?? error.GetType().FullName; _secondaryFailureHResult = error.InnerException?.HResult ?? error.HResult; }
            if (_left.Active is not null || _right.Active is not null || _inFlight?.Command.Kind == PhoneInputCommandKind.PointerDown || _termination == "sending")
            { _termination = "unconfirmed"; _pointerUnconfirmed = true; }
            _left.Active = _right.Active = null; _left.GestureOpen = _right.GestureOpen = false; _stopping = true;
            _inFlight?.Completion?.TrySetException(_fault);
            DropPending(cancel: false);
            shouldAbort = abort && !_aborted;
            if (abort) { _aborted = true; }
        }
        if (shouldAbort)
        {
            try { _abort?.Invoke(); }
            catch (Exception cleanup) { lock (_gate) { _secondaryFailureType = cleanup.GetType().FullName; _secondaryFailureHResult = cleanup.HResult; } }
        }
        RequestCancellation();
        if (notify)
        {
            try { _onFault?.Invoke(Snapshot.Details!); }
            catch (Exception) { /* Observers cannot change ownership or replace the original transport fault. */ }
        }
        return true;
    }

    private void DropPending(bool cancel)
    {
        DropPointer(_right, cancel);
        DropPointer(_left, cancel);
        foreach (QueuedCommand pending in _reliable)
        {
            if (pending.Command.Kind == PhoneInputCommandKind.PointerMove) { _droppedMoves++; }
            else { _discardedReliable++; }
            if (IsTerminal(pending.Command.Kind)) { _discardedTerminals++; }
            if (cancel) { pending.Completion?.TrySetCanceled(); } else { pending.Completion?.TrySetException(_fault!); }
        }
        _reliable.Clear();
    }

    private void DropPointer(PointerState pointer, bool cancel)
    {
        if (pointer.LatestMove is not null) { pointer.LatestMove = null; _droppedMoves++; }
        if (pointer.Terminal is not null) { _discardedTerminals++; }
        if (cancel) { pointer.Terminal?.Completion?.TrySetCanceled(); } else { pointer.Terminal?.Completion?.TrySetException(_fault!); }
        pointer.Terminal = null;
    }
    private void RequestCancellation() { lock (_gate) { if (!_stopSource.IsCancellationRequested) { _cancellation = _stopSource.CancelAsync(); } } }
    private void CompleteOwnership(Task ownership)
    {
        if (ownership.Exception is { } error)
        {
            lock (_gate)
            {
                _fault ??= new InputDispatchException("PHONE_INPUT_CANCELLATION_FAILED", "Input cancellation callback failed.", error);
                _secondaryFailureType = error.GetBaseException().GetType().FullName;
                _secondaryFailureHResult = error.GetBaseException().HResult;
            }
        }
        ReleaseResources();
    }
    private void ReleaseResources()
    { if (Interlocked.Exchange(ref _resourcesReleased, 1) != 0) { return; } _stopSource.Dispose(); _available.Dispose(); }
    // Producers hold _gate; the single reader can only consume an outstanding wake.
    private void TryWake() { if (_available.CurrentCount == 0) { _available.Release(); } }

    private sealed class QueuedCommand(PhoneInputCommand command, TaskCompletionSource? completion, bool shutdownTerminal = false)
    {
        // Coalescing changes only a pending hand slot, before the worker takes ownership.
        public PhoneInputCommand Command { get; set; } = command;
        public TaskCompletionSource? Completion { get; } = completion;
        public bool ShutdownTerminal { get; } = shutdownTerminal;
    }
}
