using System.Runtime.InteropServices;
using Valve.VR;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

internal struct ControllerKeyGesture
{
    private bool _armed, _pressed, _longConsumed, _phoneEligible;

    internal readonly bool Armed => _armed;
    internal readonly bool EligibleSincePress => _phoneEligible;

    internal ControllerShortcut Update(ControllerKeyBinding binding, bool valid, bool down, bool held,
        bool phoneEligible, out bool dragging)
    {
        dragging = false;
        if (!valid) { this = default; return ControllerShortcut.None; }
        if (!_armed)
        {
            _armed = !down && !held;
            return ControllerShortcut.None;
        }
        if (down && !_pressed) { _phoneEligible = phoneEligible; }
        else { _phoneEligible &= phoneEligible; }
        bool released = _pressed && !down;
        ControllerShortcut action = ControllerShortcut.None;
        if (binding.IsDrag) { dragging = down; }
        else if (held && (down || released) && !_longConsumed)
        { _longConsumed = true; action = binding.Hold; }
        else if (released && !_longConsumed) { action = binding.Tap; }
        _pressed = down;
        if (!down) { _longConsumed = false; }
        return action is ControllerShortcut.Recall or ControllerShortcut.ResetSpace || _phoneEligible
            ? action : ControllerShortcut.None;
    }
}

internal readonly record struct ControllerKeyFrame(int PhoneActions, OpenVrControllerHand? DragHand,
    bool Reset, bool Recall, bool IsValid)
{
    internal bool Includes(ControllerShortcut shortcut) => (PhoneActions & (1 << (int)shortcut)) != 0;
}

// All native calls occur inside the existing action-state poller's API lock.
internal sealed class OpenVrControllerKeys
{
    private readonly ControllerKeyGesture[] _gestures = new ControllerKeyGesture[ControllerKeyMap.KeyCount];
    private readonly ulong[] _press = new ulong[3], _long = new ulong[3], _sources = new ulong[2];
    private sealed class DeviceProfile
    {
        public uint Device = OpenVR.k_unTrackedDeviceIndexInvalid;
        public long Revision, RetryAt;
        public string? Type;
        public bool Trackpad;
    }

    private readonly DeviceProfile[] _profiles = [new(), new()];
    private readonly record struct Signal(bool PressActive, bool Down, bool HoldActive, bool Held, EVRInputError PressError, EVRInputError HoldError);
    private readonly bool[] _observed = new bool[ControllerKeyMap.KeyCount];
    private readonly Signal[] _previous = new Signal[ControllerKeyMap.KeyCount];
    private readonly bool[] _previousEligibility = new bool[ControllerKeyMap.KeyCount];
    private static readonly string[] _keyNames = ["left-primary", "left-secondary", "left-stick", "right-primary", "right-secondary", "right-stick"];
    private ControllerKeyMap? _applied;
    private OpenVrControllerHand? _owner;
    private ulong _pressSet, _longSet;

    internal void Initialize(CVRInput input)
    {
        Check(input.GetActionSetHandle("/actions/keys", ref _pressSet));
        Check(input.GetActionSetHandle("/actions/holds", ref _longSet));
        string[] names = ["primary", "secondary", "stick"];
        for (int i = 0; i < names.Length; i++)
        {
            Check(input.GetActionHandle("/actions/keys/in/" + names[i], ref _press[i]));
            Check(input.GetActionHandle("/actions/holds/in/" + names[i], ref _long[i]));
        }
        Check(input.GetInputSourceHandle("/user/hand/left", ref _sources[0]));
        Check(input.GetInputSourceHandle("/user/hand/right", ref _sources[1]));
        Reset();
    }

    internal string? ObserveDevice(CVRSystem system, OpenVrControllerHand hand, uint device, long now)
    {
        int side = hand == OpenVrControllerHand.Left ? 0 : 1;
        DeviceProfile profile = _profiles[side];
        long revision = OpenVrRuntimeHost.Events.DeviceRevision(device);
        bool changed = device != profile.Device || revision != profile.Revision;
        if (!changed && (profile.Type is not null || device == OpenVR.k_unTrackedDeviceIndexInvalid || now < profile.RetryAt))
        { return profile.Type; }

        profile.Device = device;
        profile.Revision = revision;
        profile.RetryAt = now + 1000;
        profile.Type = device == OpenVR.k_unTrackedDeviceIndexInvalid ? null : OpenVrControllerDiscovery.ReadControllerType(system, device);
        bool trackpad = ControllerKeyMap.UsesTrackpadButtons(profile.Type);
        if (changed || trackpad != profile.Trackpad)
        {
            Array.Clear(_gestures, side * 3, 3);
            Array.Clear(_observed, side * 3, 3);
            if (_owner == hand) { _owner = null; }
        }
        profile.Trackpad = trackpad;
        return profile.Type;
    }

    internal void ConfigureSets(Span<VRActiveActionSet_t> sets, int leftPriority, int rightPriority)
    {
        for (int side = 0; side < 2; side++)
        {
            VRActiveActionSet_t entry = new()
            {
                ulActionSet = _pressSet,
                ulRestrictedToDevice = _sources[side],
                nPriority = side == 0 ? leftPriority : rightPriority
            };
            sets[side * 2] = entry;
            entry.ulActionSet = _longSet;
            sets[side * 2 + 1] = entry;
        }
    }

    internal ControllerKeyFrame Read(CVRInput input, ControllerKeyMap map, bool suspended, bool leftEligible, bool rightEligible,
        OpenVrInputEvidence? evidence = null, string leftGate = "unobserved", string rightGate = "unobserved")
    {
        if (_applied != map || suspended) { Reset(); _applied = map; }
        if (suspended) { return default; }
        bool leftDrag = false, rightDrag = false, valid = false;
        int actions = 0;
        for (int i = 0; i < _gestures.Length; i++)
        {
            int side = i / 3, slot = i % 3;
            bool pressedValid = Sample(input, _press[slot], _sources[side], out bool down, out EVRInputError pressError);
            bool longValid = Sample(input, _long[slot], _sources[side], out bool held, out EVRInputError holdError);
            // On PICO the native long action may first become active at the
            // threshold. The press action already reports genuine neutral/down/up.
            // A read error still invalidates the gesture rather than faking a tap.
            bool available = pressedValid && holdError == EVRInputError.None;
            valid |= available;
            bool wasArmed = _gestures[i].Armed;
            ControllerShortcut command = _gestures[i].Update(map.Get(i, _profiles[side].Trackpad), available, down, longValid && held,
                side == 0 ? leftEligible : rightEligible, out bool drag);
            if (evidence is not null)
            {
                Signal signal = new(pressedValid, down, longValid, held, pressError, holdError);
                bool eligible = _gestures[i].EligibleSincePress;
                if (!_observed[i] || signal != _previous[i] || wasArmed != _gestures[i].Armed ||
                    (down && eligible != _previousEligibility[i]) || command != ControllerShortcut.None)
                {
                    string outcome = command != ControllerShortcut.None ? command.ToString() :
                        !available ? "signal-unavailable" : !wasArmed ? "waiting-for-neutral" :
                        drag ? "drag" : !eligible ? "phone-ineligible" : "no-command";
                    evidence.Shortcut(new(Environment.TickCount64, _keyNames[i], pressedValid, down, longValid, held,
                        (int)pressError, (int)holdError, side == 0 ? leftGate : rightGate, _gestures[i].Armed, eligible, outcome));
                }
                _observed[i] = true;
                _previous[i] = signal;
                _previousEligibility[i] = eligible;
            }
            actions |= 1 << (int)command;
            if (side == 0) { leftDrag |= drag; } else { rightDrag |= drag; }
        }
        _owner = _owner switch
        {
            OpenVrControllerHand.Left when leftDrag => _owner,
            OpenVrControllerHand.Right when rightDrag => _owner,
            _ when leftDrag => OpenVrControllerHand.Left,
            _ when rightDrag => OpenVrControllerHand.Right,
            _ => null,
        };
        return new(actions, _owner, (actions & (1 << (int)ControllerShortcut.ResetSpace)) != 0,
            (actions & (1 << (int)ControllerShortcut.Recall)) != 0, valid);
    }

    internal void Reset() { Array.Clear(_gestures); Array.Clear(_observed); _owner = null; }

    private static bool Sample(CVRInput input, ulong action, ulong source, out bool value, out EVRInputError error)
    {
        InputDigitalActionData_t data = default;
        error = input.GetDigitalActionData(action, ref data, (uint)Marshal.SizeOf<InputDigitalActionData_t>(), source);
        value = data.bState;
        return error == EVRInputError.None && data.bActive;
    }
    private static void Check(EVRInputError error)
    {
        if (error != EVRInputError.None) { throw new InvalidOperationException($"SteamVR 手柄快捷键不可用：{error}"); }
    }
}
