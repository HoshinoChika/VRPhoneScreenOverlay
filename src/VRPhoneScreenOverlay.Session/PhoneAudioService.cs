using System.Runtime.InteropServices;
using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Media;

namespace VRPhoneScreenOverlay.Session;

public enum PhoneAudioState
{
    Stopped,
    Starting,
    Playing,
    Degraded,
    Faulted,
    Stopping,
}

public sealed record PhoneAudioSnapshot(
    PhoneAudioState State,
    string ReasonCode,
    string Message,
    long DecodedPackets = 0,
    long DroppedBuffers = 0,
    TimeSpan BufferedDuration = default,
    string OutputDeviceId = "")
{
    internal bool CanResumePlayback => ReasonCode == "AUDIO_PHONE_PLAYBACK" || State == PhoneAudioState.Playing ||
        State == PhoneAudioState.Starting && ReasonCode == MediaReasonCodes.AudioCaptureReady;
    internal bool StartupEnded => State == PhoneAudioState.Faulted ||
        State == PhoneAudioState.Degraded && ReasonCode is MediaReasonCodes.AudioStartTimeout or MediaReasonCodes.AudioStartEnded;
    public VRPhoneScreenOverlay.Contracts.AudioPlaybackDiagnostic? PlaybackDiagnostic { get; init; }
}

public sealed class PhoneAudioChangedEventArgs(PhoneAudioSnapshot snapshot) : EventArgs
{
    public PhoneAudioSnapshot Snapshot { get; } = snapshot;
}

public interface IPhoneAudioService : IAsyncDisposable
{
    public PhoneAudioSnapshot Snapshot { get; }

    public PhoneAudioSnapshot DiagnosticSnapshot { get; }

    public event EventHandler<PhoneAudioChangedEventArgs>? StateChanged;

    public ValueTask StartAsync(string? deviceKey, CancellationToken cancellationToken);
    public ValueTask StartForVrAsync(string deviceKey, CancellationToken token) => StartAsync(deviceKey, token);

    public ValueTask StopAsync(CancellationToken cancellationToken);
}

public sealed class PhoneAudioService : IPhoneAudioService
{
    private readonly IPhoneAudioRoute? _routing;
    private const int _maximumAutomaticAttempts = 3;
    private readonly Func<IAudioDecoder> _createDecoder;
    private readonly Func<ValueTask<IAudioSink>> _createSink;
    private readonly Func<string, ValueTask<IAudioSink>> _createEndpointSink;
    private readonly TimeSpan _retryDelay;
    private readonly TimeProvider _clock;
    private readonly IAndroidAudioSessionFactory _audioSessions;
    private readonly IAndroidConnectionLogSink _log;
    private readonly TimeSpan _startupTimeout;
    private readonly object _gate = new();
    private PhoneAudioSnapshot _snapshot = new(
        PhoneAudioState.Stopped,
        MediaReasonCodes.AudioNotStarted,
        "手机音频未运行");
    private PhoneAudioSnapshot _diagnosticSnapshot = new(
        PhoneAudioState.Stopped,
        MediaReasonCodes.AudioNotStarted,
        "手机音频未运行");
    private PhoneAudioWorker? _worker;
    private long _workerGeneration;
    private long _stopRevision;

    public PhoneAudioService(
        IAndroidAudioSessionFactory audioSessions,
        IAndroidConnectionLogSink log,
        TimeSpan? startupTimeout = null,
        TimeSpan? retryDelay = null, IPhoneAudioRoute? routing = null)
        : this(audioSessions, log, AudioPipelineFactory.CreateOpusDecoder,
            AudioPipelineFactory.CreateRegulatedWasapiSinkAsync, startupTimeout, retryDelay, routing: routing)
    {
    }

    internal PhoneAudioService(
        IAndroidAudioSessionFactory audioSessions,
        IAndroidConnectionLogSink log,
        Func<IAudioDecoder> createDecoder,
        Func<ValueTask<IAudioSink>> createSink,
        TimeSpan? startupTimeout = null,
        TimeSpan? retryDelay = null,
        TimeProvider? clock = null, IPhoneAudioRoute? routing = null, Func<string, ValueTask<IAudioSink>>? createEndpointSink = null)
    {
        _routing = routing;
        _createEndpointSink = createEndpointSink ?? AudioPipelineFactory.CreatePhoneSinkAsync;
        _clock = clock ?? TimeProvider.System;
        _createDecoder = createDecoder ?? throw new ArgumentNullException(nameof(createDecoder));
        _createSink = createSink ?? throw new ArgumentNullException(nameof(createSink));
        _audioSessions = audioSessions ?? throw new ArgumentNullException(nameof(audioSessions));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _startupTimeout = startupTimeout ?? TimeSpan.FromSeconds(20);
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(3);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_startupTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(_retryDelay, TimeSpan.Zero);
    }

    public PhoneAudioSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    public PhoneAudioSnapshot DiagnosticSnapshot
    {
        get
        {
            lock (_gate)
            {
                return _diagnosticSnapshot;
            }
        }
    }

    public event EventHandler<PhoneAudioChangedEventArgs>? StateChanged;

    public async ValueTask StartForVrAsync(string deviceKey, CancellationToken token)
    {
        try { await StartAsync(deviceKey, token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            var (reason, _) = MapFailure(error);
            Publish(new PhoneAudioSnapshot(PhoneAudioState.Faulted, reason, "手机音频启动失败"));
            _log.TryWrite(new(DateTimeOffset.UtcNow, "audio_faulted", reason, "手机音频启动失败", deviceKey,
                ExceptionType: error.GetType().FullName));
        }
    }

    public async ValueTask StartAsync(string? deviceKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        PhoneAudioWorker worker;
        long workerGeneration;
        long stopRevision;
        while (true)
        {
            PhoneAudioWorker? completedWorker;
            lock (_gate)
            {
                completedWorker = _worker;
                if (completedWorker is null)
                {
                    worker = new PhoneAudioWorker(token => RunAsync(deviceKey, started, token));
                    _worker = worker;
                    _workerGeneration = checked(_workerGeneration + 1);
                    workerGeneration = _workerGeneration;
                    stopRevision = _stopRevision;
                    break;
                }

                if (!completedWorker.RunTask.IsCompleted)
                {
                    if (_snapshot.State is not (PhoneAudioState.Degraded or PhoneAudioState.Faulted))
                    {
                        return;
                    }
                }
            }

            await StopWorkerAsync(completedWorker).ConfigureAwait(false);
        }

        Task timeoutTask = Task.Delay(_startupTimeout, cancellationToken);
        try
        {
            Task completed = await Task.WhenAny(started.Task, worker.RunTask, timeoutTask)
                .ConfigureAwait(false);
            if (ReferenceEquals(completed, started.Task))
            {
                await started.Task.ConfigureAwait(false);
                return;
            }

            if (ReferenceEquals(completed, worker.RunTask))
            {
                await worker.RunTask.ConfigureAwait(false);
                if (worker.IsStopRequested)
                {
                    await StopWorkerAsync(worker).ConfigureAwait(false);
                    return;
                }

                await StopWorkerAsync(worker).ConfigureAwait(false);
                PublishIfLifecycleMatches(
                    workerGeneration,
                    stopRevision,
                    new PhoneAudioSnapshot(
                        PhoneAudioState.Degraded,
                        MediaReasonCodes.AudioStartEnded,
                        "手机音频启动流程提前结束，视频和控制不受影响"));
                return;
            }

            await timeoutTask.ConfigureAwait(false);
            await StopWorkerAsync(worker).ConfigureAwait(false);
            PublishIfLifecycleMatches(
                workerGeneration,
                stopRevision,
                new PhoneAudioSnapshot(
                    PhoneAudioState.Degraded,
                    MediaReasonCodes.AudioStartTimeout,
                    "手机音频启动超时，后台启动任务已停止；视频和控制不受影响"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await StopWorkerAsync(worker).ConfigureAwait(false);
            PublishIfLifecycleMatches(
                workerGeneration,
                stopRevision,
                new PhoneAudioSnapshot(
                    PhoneAudioState.Stopped,
                    MediaReasonCodes.AudioStartCancelled,
                    "手机音频启动已取消"));
            throw;
        }
        catch (OperationCanceledException) when (worker.IsStopRequested)
        {
            await StopWorkerAsync(worker).ConfigureAwait(false);
        }
        catch
        {
            await StopWorkerAsync(worker).ConfigureAwait(false);
            throw;
        }
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PhoneAudioWorker? worker;
        lock (_gate)
        {
            worker = _worker;
            if (worker is not null)
            {
                _stopRevision = checked(_stopRevision + 1);
            }
        }

        if (worker is null)
        {
            if (Snapshot.State != PhoneAudioState.Stopped)
            {
                Publish(new PhoneAudioSnapshot(
                    PhoneAudioState.Stopped,
                    MediaReasonCodes.AudioStopped,
                    "手机音频已停止"));
            }

            return;
        }

        Publish(Snapshot with
        {
            State = PhoneAudioState.Stopping,
            ReasonCode = MediaReasonCodes.AudioStopping,
            Message = "正在停止手机音频",
        });
        await StopWorkerAsync(worker).ConfigureAwait(false);
        Publish(new PhoneAudioSnapshot(
            PhoneAudioState.Stopped,
            MediaReasonCodes.AudioStopped,
            "手机音频已停止"));
    }

    public async ValueTask DisposeAsync() =>
        await StopAsync(CancellationToken.None).ConfigureAwait(false);

    private async Task RunAsync(
        string? deviceKey,
        TaskCompletionSource started,
        CancellationToken cancellationToken)
    {
        if (_routing is null)
        {
            await RunOutputAsync(deviceKey, started, "", cancellationToken).ConfigureAwait(false);
            return;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            string output = _routing.Effective;
            TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(object? sender, EventArgs args)
            {
                if (_routing.Effective != output) { changed.TrySetResult(); }
            }
            _routing.Changed += Observe;
            try
            {
                Observe(null, EventArgs.Empty);
                if (changed.Task.IsCompleted) { continue; }
                if (output == PhonePlaybackDevices.Phone)
                {
                    Publish(new(PhoneAudioState.Playing, "AUDIO_PHONE_PLAYBACK", "当前由手机播放", OutputDeviceId: PhonePlaybackDevices.Phone));
                    started.TrySetResult();
                    await changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }
                using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Task playing = RunOutputAsync(deviceKey, started, output, lifetime.Token);
                if (await Task.WhenAny(playing, changed.Task).ConfigureAwait(false) == changed.Task)
                {
                    await lifetime.CancelAsync().ConfigureAwait(false);
                    await playing.ConfigureAwait(false);
                }
                else
                {
                    await playing.ConfigureAwait(false);
                    if (cancellationToken.IsCancellationRequested) { return; }
                    await changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            finally { _routing.Changed -= Observe; }
        }
    }

    private async Task RunOutputAsync(string? deviceKey, TaskCompletionSource started, string endpoint, CancellationToken cancellationToken)
    {
        int consecutiveFailures = 0;
        while (consecutiveFailures < _maximumAutomaticAttempts)
        {
            Publish(new PhoneAudioSnapshot(
                PhoneAudioState.Starting,
                MediaReasonCodes.AudioStarting,
                consecutiveFailures == 0
                    ? "正在连接手机内部音频"
                    : $"正在重试手机音频（{consecutiveFailures + 1}/{_maximumAutomaticAttempts}）"));
            try
            {
                await RunSessionAsync(deviceKey, started, endpoint, () =>
                {
                    if (consecutiveFailures > 0)
                    {
                        _log.TryWrite(new(DateTimeOffset.UtcNow, "audio_recovery", "AUDIO_RECOVERY_STABLE",
                            $"已稳定播放，重置连续失败计数 {consecutiveFailures}", deviceKey));
                        consecutiveFailures = 0;
                    }
                }, cancellationToken).ConfigureAwait(false);
                throw new AudioPipelineException(
                    MediaReasonCodes.AudioStreamEnded,
                    "手机音频流已结束");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (_routing is null) { started.TrySetCanceled(cancellationToken); }
                return;
            }
            catch (Exception exception) when (IsExpectedAudioFailure(exception))
            {
                consecutiveFailures++;
                (string code, string message) = MapFailure(exception);
                Publish(new PhoneAudioSnapshot(
                    PhoneAudioState.Degraded,
                    code,
                    $"{message}；视频和控制继续可用"));
                started.TrySetResult();
                _log.TryWrite(new AndroidConnectionLogEntry(
                    DateTimeOffset.UtcNow,
                    "audio_degraded",
                    code,
                    $"{message}（连续失败 {consecutiveFailures}/{_maximumAutomaticAttempts}）",
                    deviceKey,
                    ExceptionType: exception.GetType().FullName,
                    ExceptionMessage: exception.Message));
                if (consecutiveFailures < _maximumAutomaticAttempts)
                {
                    try
                    {
                        await Task.Delay(_retryDelay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                }
            }
        }

        Publish(new PhoneAudioSnapshot(
            PhoneAudioState.Faulted,
            MediaReasonCodes.AudioRecoveryExhausted,
            "手机音频自动恢复失败，请等待手机重连或重新打开浮窗"));
        _log.TryWrite(new AndroidConnectionLogEntry(
            DateTimeOffset.UtcNow,
            "audio_faulted",
            MediaReasonCodes.AudioRecoveryExhausted,
            "手机音频自动恢复次数已耗尽",
            deviceKey));
    }

    private async Task RunSessionAsync(
        string? deviceKey,
        TaskCompletionSource started,
        string endpoint,
        Action confirmStable,
        CancellationToken cancellationToken)
    {
        await using IAndroidAudioSession session = await _audioSessions.OpenAsync(
            deviceKey,
            new AndroidAudioOptions(),
            cancellationToken).ConfigureAwait(false);
        if (session.Codec != AndroidAudioCodec.Opus)
        {
            throw new AudioPipelineException(
                MediaReasonCodes.AudioCodecUnsupported,
                $"当前音频编码 {session.Codec} 尚未接入播放");
        }

        await using IAudioDecoder decoder = _createDecoder();
        await using IAudioSink sink = endpoint.Length == 0 ? await _createSink().ConfigureAwait(false) :
            await _createEndpointSink(endpoint).ConfigureAwait(false);
        // A paused phone may have no first packet until it receives the media play command.
        cancellationToken.ThrowIfCancellationRequested();
        Publish(new(PhoneAudioState.Starting, MediaReasonCodes.AudioCaptureReady, "音频采集与输出已准备，等待手机音频", OutputDeviceId: sink.OutputDeviceId));
        long decodedPackets = 0;
        long droppedBuffers = 0;
        long? firstWrite = null;
        long previousWrite = 0;
        long lastDelivered = -1;
        long lastProgress = 0;
        bool stable = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using AndroidAudioStreamItem item = await session.ReadNextAsync(cancellationToken)
                .ConfigureAwait(false);
            if (item.Kind == AndroidAudioStreamItemKind.Configuration)
            {
                continue;
            }

            using DecodedAudioFrame frame = decoder.Decode(
                item.Payload.Span,
                item.PresentationTimeMicroseconds ?? 0);
            if (AudioBufferPolicy.ShouldReset(sink.BufferedDuration, frame.Duration))
            {
                sink.Clear();
                droppedBuffers++;
            }

            await sink.WriteTimestampedAsync(frame.Samples, frame.PresentationTimeMicroseconds, cancellationToken).ConfigureAwait(false);
            long now = _clock.GetTimestamp();
            var playback = sink.PlaybackDiagnostic;
            bool gap = decodedPackets == 0 || _clock.GetElapsedTime(previousWrite, now) > TimeSpan.FromSeconds(1);
            previousWrite = now;
            if (playback is { } measurement)
            {
                if (gap || measurement.DeliveredFrames != lastDelivered)
                {
                    lastProgress = now;
                    lastDelivered = measurement.DeliveredFrames;
                }
                else if (_clock.GetElapsedTime(lastProgress, now) >= TimeSpan.FromSeconds(3))
                {
                    throw new AudioPipelineException(MediaReasonCodes.AudioOutputUnavailable, "音频输出已停止消费，正在重新连接");
                }
            }
            if (!stable)
            {
                // A blocked reader or sink must not earn recovery credit during a packet gap.
                if (gap) { firstWrite = now; }
                if (firstWrite is long start && _clock.GetElapsedTime(start, now) >= TimeSpan.FromMinutes(1))
                {
                    confirmStable();
                    stable = true;
                }
            }
            decodedPackets++;
            PhoneAudioSnapshot playing = new(
                PhoneAudioState.Playing,
                MediaReasonCodes.AudioPlaying,
                "手机内部音频正在播放",
                decodedPackets,
                droppedBuffers,
                sink.BufferedDuration,
                sink.OutputDeviceId)
            { PlaybackDiagnostic = playback };
            Publish(playing);
            started.TrySetResult();
        }
    }

    private async ValueTask StopWorkerAsync(PhoneAudioWorker worker)
    {
        try
        {
            await worker.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_worker, worker))
                {
                    _worker = null;
                }
            }
        }
    }

    private void PublishIfLifecycleMatches(
        long expectedWorkerGeneration,
        long expectedStopRevision,
        PhoneAudioSnapshot snapshot)
    {
        bool meaningful;
        lock (_gate)
        {
            if (_workerGeneration != expectedWorkerGeneration ||
                _stopRevision != expectedStopRevision)
            {
                return;
            }

            meaningful = IsMeaningfulChange(_snapshot, snapshot);
            _snapshot = snapshot;
            RetainDiagnosticSnapshot(snapshot);
        }

        if (meaningful)
        {
            StateChanged?.Invoke(this, new PhoneAudioChangedEventArgs(snapshot));
        }
    }

    private void Publish(PhoneAudioSnapshot snapshot)
    {
        bool meaningful;
        lock (_gate)
        {
            meaningful = IsMeaningfulChange(_snapshot, snapshot);
            _snapshot = snapshot;
            RetainDiagnosticSnapshot(snapshot);
        }

        if (meaningful)
        {
            StateChanged?.Invoke(this, new PhoneAudioChangedEventArgs(snapshot));
        }
    }

    private static bool IsMeaningfulChange(
        PhoneAudioSnapshot current,
        PhoneAudioSnapshot next) =>
        current.State != next.State ||
        current.ReasonCode != next.ReasonCode ||
        next.DecodedPackets == 1 ||
        next.DecodedPackets / 100 != current.DecodedPackets / 100 ||
        next.DroppedBuffers != current.DroppedBuffers;

    private void RetainDiagnosticSnapshot(PhoneAudioSnapshot snapshot)
    {
        if (snapshot.DecodedPackets > 0 ||
            snapshot.DroppedBuffers > 0 ||
            snapshot.BufferedDuration > TimeSpan.Zero ||
            !string.IsNullOrWhiteSpace(snapshot.OutputDeviceId))
        {
            _diagnosticSnapshot = snapshot;
        }
    }

    private static bool IsExpectedAudioFailure(Exception exception) =>
        exception is AndroidConnectionException or AudioPipelineException or IOException or
            InvalidOperationException or COMException;

    private static (string Code, string Message) MapFailure(Exception exception) => exception switch
    {
        AndroidConnectionException failure => (failure.ReasonCode, failure.Message),
        AudioPipelineException failure => (failure.ReasonCode, failure.Message),
        COMException => (MediaReasonCodes.AudioOutputUnavailable, "Windows 音频输出设备暂时不可用"),
        _ => (MediaReasonCodes.AudioPipelineFailed, "手机音频链路暂时不可用"),
    };
}
