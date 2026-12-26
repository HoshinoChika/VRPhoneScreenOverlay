using System.Runtime.InteropServices;
using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrRuntimeEventState(long OriginRevision, bool RoomSetupActive, long BindingRevision, bool BindingChanging);

// Event consumption is handed off between pollers. The state lock only
// protects managed revisions; PollNextEvent and motion writes run outside it.
internal sealed class OpenVrRuntimeEvents
{
    private readonly object _gate = new();
    private bool _bindingFailurePending;
    private readonly long[] _deviceRevisions = new long[OpenVR.k_unMaxTrackedDeviceCount];
    private OpenVrRuntimeEventState _state;
    private int _bindingChanges;

    public OpenVrRuntimeEventState Snapshot { get { lock (_gate) { return _state; } } }
    public long OriginRevision => Snapshot.OriginRevision;
    public bool RoomSetupActive => Snapshot.RoomSetupActive;
    public long BindingRevision => Snapshot.BindingRevision;
    public bool BindingChanging => Snapshot.BindingChanging;
    public long DeviceRevision(uint device)
    {
        lock (_gate) { return device < _deviceRevisions.Length ? _deviceRevisions[device] : 0; }
    }
    public void BeginBindingChange() { lock (_gate) { _bindingChanges++; UpdateBinding(); } }
    public void EndBindingChange() { lock (_gate) { _bindingChanges = Math.Max(0, _bindingChanges - 1); UpdateBinding(); } }
    private void UpdateBinding() =>
        _state = _state with { BindingRevision = _state.BindingRevision + 1, BindingChanging = _bindingChanges > 0 };

    public void Poll(CVRSystem system)
    {
        VREvent_t value = default;
        uint size = (uint)Marshal.SizeOf<VREvent_t>();
        for (int index = 0; index < 32 && system.PollNextEvent(ref value, size); index++)
        {
            Observe((EVREventType)value.eventType, value.trackedDeviceIndex);
        }
    }

    internal void Observe(EVREventType type, uint device = OpenVR.k_unTrackedDeviceIndexInvalid)
    {
        lock (_gate)
        {
            switch (type)
            {
                case EVREventType.VREvent_TrackedDeviceActivated:
                case EVREventType.VREvent_TrackedDeviceDeactivated:
                case EVREventType.VREvent_TrackedDeviceRoleChanged:
                    if (device < _deviceRevisions.Length) { _deviceRevisions[device]++; }
                    break;
                case EVREventType.VREvent_Input_BindingLoadFailed:
                    _bindingFailurePending = true;
                    break;
                case EVREventType.VREvent_StandingZeroPoseReset:
                case EVREventType.VREvent_SeatedZeroPoseReset:
                    _state = _state with { OriginRevision = _state.OriginRevision + 1 };
                    break;
                case EVREventType.VREvent_ChaperoneRoomSetupStarting:
                    _state = _state with { RoomSetupActive = true, OriginRevision = _state.OriginRevision + 1 };
                    break;
                case EVREventType.VREvent_ChaperoneRoomSetupFinished:
                    _state = _state with { RoomSetupActive = false, OriginRevision = _state.OriginRevision + 1 };
                    break;
            }
        }
    }

    public bool TakeBindingFailure()
    {
        lock (_gate)
        {
            bool pending = _bindingFailurePending;
            _bindingFailurePending = false;
            return pending;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _bindingChanges = 0;
            _bindingFailurePending = false;
            _state = new(_state.OriginRevision + 1, false, _state.BindingRevision + 1, false);
        }
    }
}
