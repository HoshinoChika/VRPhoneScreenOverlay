using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrSharedPlayspaceInput(
    bool PhonePollerActive,
    bool PlayspaceEnabled,
    bool DragPressed,
    bool ResetPressed,
    float Multiplier = 1,
    OpenVrPlayspaceInputSample InputSample = default,
    long InputRevision = 0,
    bool FlingEnabled = false,
    OpenVrPlayspaceMotionOptions? MotionOptions = null,
    OpenVrMotionSaveState MotionSaveState = OpenVrMotionSaveState.None);

internal enum OpenVrMotionSaveState { None, Pending, Saved, Failed }

internal sealed record OpenVrPlayspaceControlRequest(bool Enabled, float Multiplier,
    bool? FlingEnabled = null, OpenVrPlayspaceMotionOptions? MotionOptions = null);

internal sealed class OpenVrActionUpdateCoordinator
{
    private readonly object _gate = new();
    private ControllerKeyMap _keyMap = ControllerKeyMap.Default;
    public ControllerKeyMap KeyMap => Volatile.Read(ref _keyMap);
    public void SetKeyMap(ControllerKeyMap map) => Volatile.Write(ref _keyMap, map);

    private bool _phonePollerActive;
    private bool _playspaceEnabled;
    private OpenVrPlayspaceInputSample _inputSample;
    private long _inputRevision;
    private float _multiplier = 1;
    private bool _flingEnabled;
    private OpenVrMotionSaveState _motionSaveState;
    private OpenVrPlayspaceMotionOptions _motionOptions = OpenVrPlayspaceMotionOptions.Default;
    // One latest-value command slot, owned by the playspace worker. New clicks
    // coalesce while the worker is busy; no command is created per pointer move.
    private OpenVrPlayspaceControlRequest? _pendingControls;
    private long _coalescedControls;
    // Capacity one, latest click wins; consumed by the playspace worker on a frame.
    // Expires after 500 ms; cleared on poller release or suspended motion.
    private bool _pendingReset;
    private long _resetRequestedAt;
    private long _coalescedResets;
    public long CoalescedResets { get { lock (_gate) { return _coalescedResets; } } }
    // A physical reset is a release/hold edge. Retain one edge until the next
    // compositor frame, with the same expiry as the menu reset.
    private long? _keyResetAt;
    public void RequestKeyReset()
    {
        lock (_gate) { _keyResetAt = Environment.TickCount64; }
    }
    public bool TakeKeyReset()
    {
        lock (_gate)
        {
            long? at = _keyResetAt;
            _keyResetAt = null;
            return at.HasValue && Environment.TickCount64 - at.Value <= 500;
        }
    }

    public void RequestReset()
    {
        lock (_gate)
        {
            if (_pendingReset) { _coalescedResets++; }
            _pendingReset = true;
            _resetRequestedAt = Environment.TickCount64;
        }
    }
    public bool TakeReset()
    {
        lock (_gate)
        {
            bool requested = _pendingReset && Environment.TickCount64 - _resetRequestedAt <= 500;
            _pendingReset = false;
            return requested;
        }
    }

    public long CoalescedControls { get { lock (_gate) { return _coalescedControls; } } }

    public void RequestControls(bool enabled, float multiplier, bool? flingEnabled = null, OpenVrPlayspaceMotionOptions? motionOptions = null)
    {
        if (!float.IsFinite(multiplier) || multiplier is < 1 or > 40)
        {
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        }
        lock (_gate)
        {
            if (_pendingControls is not null) { _coalescedControls++; }
            _pendingControls = new OpenVrPlayspaceControlRequest(enabled, multiplier,
                flingEnabled ?? _pendingControls?.FlingEnabled, motionOptions ?? _pendingControls?.MotionOptions);
        }
    }

    public void SetMotionSaveState(OpenVrMotionSaveState state)
    {
        lock (_gate) { _motionSaveState = state; }
    }

    public void SetMotion(bool enabled, OpenVrPlayspaceMotionOptions options)
    {
        lock (_gate) { _flingEnabled = enabled; _motionOptions = options; }
    }

    public OpenVrPlayspaceControlRequest? TakeControls()
    {
        lock (_gate)
        {
            OpenVrPlayspaceControlRequest? request = _pendingControls;
            _pendingControls = null;
            return request;
        }
    }

    public void SetPlayspaceMultiplier(float multiplier)
    {
        lock (_gate)
        {
            _multiplier = multiplier;
            _pendingControls = null;
        }
    }

    public IDisposable AcquirePhonePoller()
    {
        lock (_gate)
        {
            if (_phonePollerActive)
            {
                throw new InvalidOperationException(
                    "Only one SteamVR phone action-state poller may be active.");
            }

            _phonePollerActive = true;
            _inputSample = default;
            return new PhonePollerLease(this);
        }
    }

    public void SetPlayspaceEnabled(bool enabled)
    {
        lock (_gate)
        {
            _playspaceEnabled = enabled;
            _pendingControls = null;
        }
    }

    public void PublishPlayspaceInput(OpenVrPlayspaceInputSample inputSample)
    {
        lock (_gate)
        {
            if (!_phonePollerActive)
            {
                return;
            }

            // Retain raw input and the Dashboard state sampled for the same
            // UpdateActionState call. Consumers distinguish reuse from a release.
            if (!inputSample.IsValid || inputSample.DashboardVisible) { _keyResetAt = null; }
            else if (inputSample.ResetPressed && !_inputSample.ResetPressed) { _keyResetAt = Environment.TickCount64; }
            _inputSample = inputSample;
            _inputRevision++;
        }
    }

    public OpenVrSharedPlayspaceInput Read()
    {
        lock (_gate)
        {
            return new OpenVrSharedPlayspaceInput(
                _phonePollerActive,
                _playspaceEnabled,
                _playspaceEnabled && _inputSample.IsValid && !_inputSample.DashboardVisible && _inputSample.DragPressed,
                _inputSample.IsValid && !_inputSample.DashboardVisible && _inputSample.ResetPressed,
                _multiplier,
                _inputSample,
                _inputRevision, _flingEnabled, _motionOptions, _motionSaveState);
        }
    }

    private void ReleasePhonePoller()
    {
        lock (_gate)
        {
            _phonePollerActive = false;
            _keyResetAt = null;
            _pendingReset = false;
            _inputSample = default;
            _pendingControls = null;
        }
    }

    private sealed class PhonePollerLease(OpenVrActionUpdateCoordinator owner) : IDisposable
    {
        private OpenVrActionUpdateCoordinator? _owner = owner;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.ReleasePhonePoller();
    }
}
