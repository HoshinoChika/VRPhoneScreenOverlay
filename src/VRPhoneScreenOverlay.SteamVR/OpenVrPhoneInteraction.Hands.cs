using System.Runtime.InteropServices;
using Valve.VR;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

internal sealed partial class OpenVrPhoneInteraction
{
    private sealed class HandPointer(OpenVrControllerHand hand, CVROverlay overlay) : IDisposable
    {
        internal readonly OpenVrControllerHand Side = hand;
        internal readonly long PointerId = hand == OpenVrControllerHand.Left ? PhoneTouchPointer.Left : PhoneTouchPointer.Right;
        internal readonly OpenVrPhoneTouchState Touch = new(hand == OpenVrControllerHand.Left ? PhoneTouchPointer.Left : PhoneTouchPointer.Right);
        internal readonly OpenVrPointerOverlayRenderer Renderer = new(overlay, hand);
        internal readonly OpenVrPhoneActionSetGate Gate = new();
        internal readonly OpenVrPointerSmoother Smoother = new();
        internal OpenVrPointerPoseResolver Resolver = new();
        internal readonly SmoothScrollGesture Scroll = new();
        internal ulong Source;
        internal uint Device = OpenVR.k_unTrackedDeviceIndexInvalid;
        internal bool Enabled, ValidPose, ValidRay, PhoneHit, MenuHit, Visible, RawActive, RawPressed, MenuPressed, LastMenuPressed;
        internal bool Grab, LastGrab, GripPrimed, TriggerActive, Trigger, PoseActive, GrabActive, AnyIntersection;
        internal EVRInputError TouchError;
        internal HmdMatrix34_t Pose;
        internal VROverlayIntersectionResults_t Hit;
        internal OpenVrPhoneMenuHit Menu;
        internal InputAnalogActionData_t Axis;
        public void Dispose() => Renderer.Dispose();
        internal OpenVrGrabInput GrabInput => new(Enabled, GripPrimed, Hovered, ValidPose, Grab, LastGrab);
        internal bool Hovered => PhoneHit || MenuHit;
    }

    private void HidePointers() { _left.Renderer.Hide(); _right.Renderer.Hide(); }

    private void ResetHandInput()
    {
        Span<OpenVrPhoneInputCommand> commands = stackalloc OpenVrPhoneInputCommand[4];
        int count = 0;
        ResetPointer(_left, commands, ref count);
        ResetPointer(_right, commands, ref count);
        for (int i = 0; i < count; i++) { EmitPhoneInput(commands[i]); }
        EndGrab();
        _menuOwner = null;
        _keys.Reset();
    }

    private static void ResetPointer(HandPointer hand, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        if (hand.Touch.RequireGeometryRelease(out OpenVrPhoneInputCommand cancel)) { commands[count++] = cancel; }
        Span<SmoothScrollCommand> scroll = stackalloc SmoothScrollCommand[1];
        if (hand.Scroll.Cancel(scroll) != 0) { commands[count++] = new(scroll[0].Kind, scroll[0].NormalizedX, scroll[0].NormalizedY) { PointerId = hand.PointerId }; }
        hand.Gate.Reset();
        hand.Smoother.Reset();
        hand.Enabled = hand.PhoneHit = hand.MenuHit = hand.GripPrimed = false;
        hand.LastGrab = hand.LastMenuPressed = true;
        hand.Renderer.Hide();
    }

    private void EndGrab()
    {
        _manualRoll.EndGrab();
        if (_grabbed) { QueuePlacement(); }
        _grabOwner = null;
        _grabbed = false;
    }

    private bool PollInput()
    {
        Span<OpenVrPhoneInputCommand> commands = stackalloc OpenVrPhoneInputCommand[_maximumCommandsPerPoll];
        int count = 0;
        lock (_openVrGate)
        {
            long now = Environment.TickCount64;
            bool bindingFailed = DrainBindingEvents();
            if (bindingFailed) { _bindingHealth.ObserveBindingLoadFailed(now); }
            _bindingHealth.Advance(now);
            RefreshTracking();
            OpenVrSharedPlayspaceInput shared = OpenVrRuntimeHost.ActionUpdates.Read();
            RenderPresentation(shared);
            ControllerKeyMap map = OpenVrRuntimeHost.ActionUpdates.KeyMap;
            long bindingRevision = OpenVrRuntimeHost.Events.BindingRevision;
            bool geometryChanged = _geometryRevision.Apply(out long revision);
            bool suspended = _menu.DashboardVisible || OpenVrRuntimeHost.Events.BindingChanging;
            if (suspended != _inputSuspended || geometryChanged || _bindingRevision != bindingRevision || _appliedKeys != map ||
                _appliedInputRevision != _menu.InputRevision || (_grabbed && !_menu.IsSurfaceVisible(_grabSurface)))
            {
                string reset = suspended != _inputSuspended ? "suspension-change" : geometryChanged ? "geometry-change" :
                    _bindingRevision != bindingRevision ? "binding-change" : _appliedKeys != map ? "key-map-change" :
                    _appliedInputRevision != _menu.InputRevision ? "menu-revision" : "grab-surface-hidden";
                _inputEvidence.Shortcut(new(now, "all", false, false, false, false, 0, 0, "reset", false, false, reset));
                ResetPointer(_left, commands, ref count);
                ResetPointer(_right, commands, ref count);
                // The old contacts must terminate using their original geometry.
                for (int i = 0; i < count; i++) { commands[i] = commands[i] with { GeometryRevision = _appliedControlGeometryRevision }; }
                EndGrab();
                _menu.ResetInput();
                _menuOwner = null;
                _keys.Reset();
                _inputSuspended = suspended;
                _bindingRevision = bindingRevision;
                _appliedInputRevision = _menu.InputRevision;
                _appliedKeys = map;
            }
            if (geometryChanged) { _appliedControlGeometryRevision = revision; }
            if (_facingDiscontinuity)
            {
                _facingDiscontinuity = false;
                ResetPointer(_left, commands, ref count);
                ResetPointer(_right, commands, ref count);
                _menuOwner = null;
                _menu.ResetInput();
            }
            int leftPriority = ConfigureHand(_left, 0, suspended);
            int rightPriority = ConfigureHand(_right, 4, suspended);
            _keys.ConfigureSets(_activeActionSets.AsSpan(8), leftPriority, rightPriority);
            Check(OpenVR.Input.UpdateActionState(_activeActionSets, (uint)Marshal.SizeOf<VRActiveActionSet_t>()), "更新双手输入");
            ReadHand(_left, now, commands, ref count);
            ReadHand(_right, now, commands, ref count);
            if ((!_left.ValidRay && _left.Touch.IsDown) || (!_right.ValidRay && _right.Touch.IsDown))
            {
                ResetPointer(_left, commands, ref count);
                ResetPointer(_right, commands, ref count);
            }
            string leftGate = ShortcutGate(_left), rightGate = ShortcutGate(_right);
            ControllerKeyFrame keys = _keys.Read(OpenVR.Input, map, suspended,
                leftGate == "ready", rightGate == "ready", _inputEvidence, leftGate, rightGate);
            OpenVrRuntimeHost.ActionUpdates.PublishPlayspaceInput(OpenVrPlayspaceInputSample.From(keys, suspended || _overlay.IsDashboardVisible()));
            bool recalled = _menu.ProcessRecall(keys.Recall);
            _inputEvidence.Recall(keys.Recall, recalled, recalled ? "recentered" : suspended ? "dashboard" : "release-required");
            bool dispatched = false;
            if (recalled)
            {
                ResetPointer(_left, commands, ref count);
                ResetPointer(_right, commands, ref count);
                EndGrab();
                _menuOwner = null;
                RenderPresentation(shared, recall: true);
            }
            else if (!suspended && _menu.ControlsVisible)
            {
                UpdateGrabOwner(shared, now, commands, ref count);
                ProcessMenu(shared, now, commands, ref count);
                bool allowed = _frameReady && !_grabbed && !_menu.SuppressPhoneTouch;
                ProcessTouch(_left, allowed, now, commands, ref count);
                ProcessTouch(_right, allowed, now, commands, ref count);
                if (allowed)
                {
                    int before = count;
                    AppendShortcutCommands(keys, commands, ref count);
                    dispatched = count > before;
                }
            }
            if (keys.Includes(ControllerShortcut.Back) || keys.Includes(ControllerShortcut.Home) ||
                keys.Includes(ControllerShortcut.Recents) || keys.Includes(ControllerShortcut.ControlPanel) || keys.Includes(ControllerShortcut.Screenshot))
            {
                _inputEvidence.ShortcutDispatch(dispatched ? "queued-for-dispatch" : recalled ? "recall" :
                    !_menu.ControlsVisible ? "controls-hidden" : _grabbed ? "grabbed" : !_frameReady ? "no-frame" : "menu-consumed");
            }
            FinishHand(_left, suspended || recalled);
            FinishHand(_right, suspended || recalled);
            PublishHands(now, suspended);
        }
        for (int i = 0; i < count; i++) { EmitPhoneInput(commands[i]); }
        return true;
    }

    private string ShortcutGate(HandPointer hand) =>
        ShortcutGate(_frameReady, _grabbed, _menu.SuppressPhoneTouch, hand.Enabled, hand.PhoneHit);

    internal static string ShortcutGate(bool frameReady, bool grabbed, bool suppressed, bool enabled, bool phoneHit) =>
        !frameReady ? "no-frame" : grabbed ? "grabbed" : suppressed ? "menu-suppressed" :
        !enabled ? "hand-disabled" : !phoneHit ? "ray-miss" : "ready";

    private int ConfigureHand(HandPointer hand, int offset, bool suspended)
    {
        bool capture = !suspended && _inputOverridesAvailable && _menu.ControlsVisible;
        int active = capture && (hand.Enabled || _grabOwner == hand) ? OpenVR.k_nActionSetOverlayGlobalPriorityMin + 2 : 0;
        int observe = capture && !hand.Enabled && hand.Hovered ? OpenVR.k_nActionSetOverlayGlobalPriorityMin + 1 : 1;
        int suppress = CapturePriority(capture, hand.ValidPose, hand.Hovered, _grabOwner == hand);
        Set(0, _contactSet, active);
        Set(1, _pointerActionSet, 1);
        Set(2, _phoneButtonStateActionSet, hand.Enabled ? 0 : observe);
        Set(3, _captureSet, suppress);
        return ShortcutPriority(suspended, active, observe, suppress);

        void Set(int index, ulong set, int priority) =>
            _activeActionSets[offset + index] = new() { ulActionSet = set, ulRestrictedToDevice = hand.Source, nPriority = priority };
    }

    private void ReadHand(HandPointer hand, long now, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        if (hand.Touch.TrySetGeometry(_latestFrameWidth, _latestFrameHeight, out OpenVrPhoneInputCommand cancel)) { commands[count++] = cancel; }
        uint index = _system.GetTrackedDeviceIndexForControllerRole(OpenVrControllerHandRouting.TrackedRole(hand.Side));
        hand.ValidPose = index < _trackedPoses.Length && _trackedPoses[index].bDeviceIsConnected && _trackedPoses[index].bPoseIsValid;
        hand.Pose = hand.ValidPose ? _trackedPoses[index].mDeviceToAbsoluteTracking : default;
        uint trackedDevice = hand.ValidPose ? index : OpenVR.k_unTrackedDeviceIndexInvalid;
        if (trackedDevice != hand.Device)
        {
            hand.Device = trackedDevice;
            hand.Resolver = new();
            hand.Smoother.Reset();
        }
        if (_keys.ObserveDevice(_system, hand.Side, index, now) is { } type) { _controllerType = type; }
        _headsetModel ??= ReadTrackedDeviceProperty(OpenVR.k_unTrackedDeviceIndex_Hmd, ETrackedDeviceProperty.Prop_ModelNumber_String);
        CVRInput input = OpenVR.Input;
        InputPoseActionData_t pose = default;
        _ = input.GetPoseActionDataForNextFrame(_phonePointerPoseAction, ETrackingUniverseOrigin.TrackingUniverseStanding,
            ref pose, (uint)Marshal.SizeOf<InputPoseActionData_t>(), hand.Source);
        hand.PoseActive = pose.bActive && pose.pose.bDeviceIsConnected && pose.pose.bPoseIsValid;
        hand.ValidRay = hand.Resolver.TryResolve(hand.PoseActive, pose.pose.mDeviceToAbsoluteTracking, hand.ValidPose, hand.Pose, out HmdMatrix34_t ray);
        hand.Axis = default;
        _ = input.GetAnalogActionData(_phoneScaleAction, ref hand.Axis, (uint)Marshal.SizeOf<InputAnalogActionData_t>(), hand.Source);
        hand.TouchError = Digital(_phoneTouchAction, out hand.TriggerActive, out hand.Trigger);
        _ = Digital(_phoneGrabAction, out hand.GrabActive, out hand.Grab);
        _ = Digital(_phoneButtonStateAction, out hand.RawActive, out hand.RawPressed);
        _ = Digital(_menuDismissAction, out _, out bool dismiss);
        bool physicalTrigger = hand.TriggerActive && hand.Trigger;
        hand.Menu = default;
        hand.Hit = default;
        bool menu = hand.ValidRay && !_grabbed && _menu.ControlsVisible &&
            _menuView.TryPick(ray, _menu.KeypadEnabled, out hand.Menu, _menuOwner == hand ? _menu.CapturedTarget : OpenVrMenuTarget.None);
        hand.AnyIntersection = hand.ValidRay && _menu.PhoneVisible && TryIntersect(ray, out hand.Hit);
        bool phone = !menu && !_grabbed && hand.AnyIntersection;
        if (phone) { hand.Hit = hand.Smoother.Update(hand.Hit, now); } else { hand.Smoother.Reset(); }
        if (menu) { hand.Hit = hand.Menu.Intersection; }
        hand.Visible = false;
        if (menu || phone)
        {
            GetViewerPosition(out float x, out float y, out float z);
            hand.Visible = hand.Renderer.TryUpdate(ray, hand.Hit, x, y, z);
        }
        else { hand.Renderer.Hide(); }
        hand.PhoneHit = phone && hand.Visible;
        hand.MenuHit = menu && hand.Visible;
        hand.MenuPressed = (hand.Enabled && physicalTrigger) || (!menu && dismiss);
        hand.Touch.ObserveGeometryRelease(_geometryRevision.HasFreshFrame && (hand.TriggerActive || hand.RawActive),
            physicalTrigger || (hand.RawActive && hand.RawPressed));
        if (hand.ValidPose && hand.GrabActive && !hand.Grab) { hand.GripPrimed = true; }
        EVRInputError Digital(ulong action, out bool active, out bool pressed)
        {
            InputDigitalActionData_t data = default;
            EVRInputError error = input.GetDigitalActionData(action, ref data, (uint)Marshal.SizeOf<InputDigitalActionData_t>(), hand.Source);
            active = error == EVRInputError.None && data.bActive;
            pressed = active && data.bState;
            return error;
        }
    }

    private void UpdateGrabOwner(OpenVrSharedPlayspaceInput shared, long now, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        if (_grabOwner is { } previous && previous.GrabInput.ShouldRelease) { EndGrab(); }
        bool start = _grabOwner is null;
        _grabOwner ??= OpenVrGrabInput.ChooseNewOwner(_left.GrabInput, _right.GrabInput, _menu.SuppressPhoneTouch) switch
        {
            OpenVrControllerHand.Left => _left,
            OpenVrControllerHand.Right => _right,
            _ => null,
        };
        if (_grabOwner is { } hand)
        {
            if (start)
            {
                if (_left.Touch.IsDown || _right.Touch.IsDown || _left.Scroll.Active || _right.Scroll.Active)
                {
                    ResetPointer(_left, commands, ref count);
                    ResetPointer(_right, commands, ref count);
                }
                _menu.ResetInput();
                _menuOwner = null;
            }
            UpdateGrab(hand.Pose, hand.ValidPose, start, hand.Hit, hand.Grab, hand.Axis,
                hand.MenuHit ? hand.Menu.Surface : OpenVrPhoneSurface.Phone);
            RenderPresentation(shared);
            HidePointers();
        }
        OpenVrGrabAwakeAction awake = _grabAwakePolicy.NextAction(_grabbed && _menu.PhoneVisible, _keepAwakeWhileGrabbed, now);
        if (awake != OpenVrGrabAwakeAction.None)
        { commands[count++] = new(awake == OpenVrGrabAwakeAction.Wake ? PhoneInputCommandKind.WakeScreen : PhoneInputCommandKind.UserActivity); }
    }

    private void ProcessMenu(OpenVrSharedPlayspaceInput shared, long now, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        if (_grabbed) { return; }
        HandPointer hand = _menuOwner ?? PickMenuHand();
        bool pressed = hand.MenuPressed && (_menuOwner == hand || !hand.LastMenuPressed);
        if (pressed && !hand.LastMenuPressed) { _menuOwner = hand; }
        int guard = _screenGuardState;
        _menu.SetScreenGuard((guard & 1) != 0, (guard & 2) != 0);
        _menu.PointAt(hand.MenuHit ? hand.Menu : default, pressed);
        OpenVrMenuChange change = _menu.ProcessInput(hand.ValidRay, hand.MenuHit,
            hand.MenuHit ? hand.Menu.Target : OpenVrMenuTarget.None, hand.Menu.SliderFraction, pressed, shared, now,
            hand.Menu.TranslationHit, hand.Menu.ClipboardHit, (1 - hand.Menu.Intersection.vUVs.v1) * OpenVrTranslationChannel.Height);
        _menu.ProcessPanelStick(hand.MenuHit && !pressed && !hand.Grab && hand.Axis.bActive, hand.Menu.Target, hand.Axis.y, now);
        if (!pressed || !hand.ValidRay) { _menuOwner = null; }
        if (change.Playspace is { } request)
        { OpenVrRuntimeHost.ActionUpdates.RequestControls(request.Enabled, request.Multiplier, request.FlingEnabled, request.MotionOptions); }
        if (change.PlayspaceResetRequested) { OpenVrRuntimeHost.ActionUpdates.RequestReset(); }
        if (change.PhoneCommand is { } command) { commands[count++] = command; }
        if (change.OpacityChanged) { Check(_overlay.SetOverlayAlpha(_overlayHandle, _menu.OpacityPercent / 100f), "调整手机浮窗透明度"); }
        if (change.RefreshPresentation) { RenderPresentation(shared); }
    }

    private HandPointer PickMenuHand()
    {
        if (_left.MenuHit && _left.MenuPressed && !_left.LastMenuPressed) { return _left; }
        if (_right.MenuHit && _right.MenuPressed && !_right.LastMenuPressed) { return _right; }
        if (_left.ValidRay && _left.MenuPressed && !_left.LastMenuPressed) { return _left; }
        if (_right.ValidRay && _right.MenuPressed && !_right.LastMenuPressed) { return _right; }
        if (_left.MenuHit && (!_right.MenuHit || Math.Abs(_left.Axis.y) > Math.Abs(_right.Axis.y))) { return _left; }
        if (_right.MenuHit) { return _right; }
        return _right.ValidRay ? _right : _left;
    }

    private void ProcessTouch(HandPointer hand, bool allowed, long now, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        bool hit = allowed && hand.PhoneHit && hand.Enabled && !hand.Touch.GeometryAwaitingRelease;
        bool touch = hit && hand.Trigger;
        float x = Math.Clamp(hand.Hit.vUVs.v0, 0, 1), y = Math.Clamp(1 - hand.Hit.vUVs.v1, 0, 1);
        bool hadContact = hand.Touch.IsDown;
        // End the old synthetic scroll before a trigger DOWN, and end a trigger contact
        // before a new scroll DOWN. Both use this hand's single physical contact ID.
        Span<SmoothScrollCommand> scroll = stackalloc SmoothScrollCommand[2];
        int scrollCount = hand.Scroll.Update(hand.Axis.bActive ? hand.Axis.y : 0, hit && !touch && !hand.Grab && !hadContact, x, y, now, scroll);
        for (int i = 0; i < scrollCount; i++)
        { commands[count++] = new(scroll[i].Kind, scroll[i].NormalizedX, scroll[i].NormalizedY) { PointerId = hand.PointerId }; }
        OpenVrPhoneInputCommand command;
        bool emit = hit ? hand.Touch.TryUpdate(touch, x, y, now, out command) : hand.Touch.TryRelease(out command);
        if (emit) { commands[count++] = command; }
        hand.Touch.RecordTouchState(hand.Trigger);
        _inputEvidence.Observe(new(hand.Enabled, hand.TriggerActive, hand.Trigger, (int)hand.TouchError, hand.AnyIntersection, hand.Visible,
            OpenVrInputEvidence.BlockFor(_menu.DashboardVisible, _menu.PhoneVisible, hand.ValidRay, _grabbed, hand.MenuHit,
                _menu.SuppressPhoneTouch, hand.AnyIntersection, hand.Visible, hand.Enabled, hand.TriggerActive, (int)hand.TouchError),
            hand.RawActive, hand.RawPressed, !_geometryRevision.HasFreshFrame), hand.Side);
    }

    private void FinishHand(HandPointer hand, bool suspended)
    {
        hand.LastGrab = hand.Grab;
        hand.LastMenuPressed = hand.MenuPressed;
        if (suspended || !hand.ValidPose || !hand.Hovered && _grabOwner != hand && _menuOwner != hand)
        { hand.Enabled = false; hand.Gate.Reset(); }
        else if (!hand.Enabled)
        { hand.Enabled = hand.Gate.ShouldEnable(hand.Hovered, hand.RawActive, hand.RawPressed); }
    }

    private void PublishHands(long now, bool suspended)
    {
        bool valid = _left.ValidPose || _right.ValidPose;
        if (_bindingHealth.ShouldProbe(now) && !suspended)
        {
            _pointerPoseActive = _left.PoseActive || _right.PoseActive;
            _pointerPoseBound = _pointerPoseActive || HasBinding(_phonePointerPoseAction);
            _touchActive = _left.TriggerActive || _right.TriggerActive;
            _touchBound = _touchActive || HasBinding(_phoneTouchAction);
            _grabActive = _left.GrabActive || _right.GrabActive;
            _grabBound = _grabActive || HasBinding(_phoneGrabAction);
            _scaleActive = _left.Axis.bActive || _right.Axis.bActive;
            _scaleBound = _scaleActive || HasBinding(_phoneScaleAction);
            _bindingHealth.RecordProbe(now, valid, _pointerPoseBound && _pointerPoseActive && _touchBound && _grabBound);
        }
        OpenVrBindingHealthSnapshot health = _bindingHealth.Snapshot;
        string reason = suspended ? "OPENVR_DASHBOARD_SUSPENDED" : !_inputOverridesAvailable ? "OPENVR_INPUT_OVERRIDE_UNAVAILABLE" :
            !_worldAnchored ? OpenVrReasonCodes.WaitingForHmdPose : health.State == OpenVrBindingHealthState.Failed ? health.ReasonCode :
            !_left.ValidRay && !_right.ValidRay ? OpenVrReasonCodes.PointerPoseWaiting : OpenVrReasonCodes.InputReady;
        string message = suspended ? "SteamVR 输入已暂停" : !_inputOverridesAvailable ? "SteamVR 未允许覆盖游戏输入" :
            !_worldAnchored ? "正在等待头显定位" : health.State == OpenVrBindingHealthState.Failed ? health.Message :
            !valid ? "正在等待手柄" : _grabbed ? "正在拖动手机浮窗" : "SteamVR 双手输入已就绪";
        Publish(new(true, _worldAnchored, _left.Hovered || _right.Hovered, _grabbed, reason, message, valid, _menu.KeypadVisible,
            HeadsetModel: _headsetModel, ControllerType: _controllerType, PointerPoseBound: _pointerPoseBound,
            PointerPoseActive: _pointerPoseActive, TouchBound: _touchBound, TouchActive: _touchActive, GrabBound: _grabBound,
            GrabActive: _grabActive, ScaleBound: _scaleBound, ScaleActive: _scaleActive)
        { InputPath = _inputEvidence.Snapshot(Environment.TickCount64) });
    }
}
