using System.Runtime.InteropServices;
using System.Text;
using Valve.VR;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

public readonly record struct OpenVrPhoneInputCommand(
    PhoneInputCommandKind Kind,
    float NormalizedX = 0,
    float NormalizedY = 0,
    float ScrollDelta = 0,
    int UnlockDigit = -1)
{
    public long PointerId { get; init; } = PhoneTouchPointer.Right;
    public int ScreenWidth { get; init; }
    public int ScreenHeight { get; init; }
    public long? GeometryRevision { get; init; }
}

public delegate void OpenVrPhoneInputSink(OpenVrPhoneInputCommand command);

public sealed record OpenVrPhoneInteractionSnapshot(
    bool InputReady,
    bool WorldAnchored,
    bool Hovered,
    bool Grabbed,
    string ReasonCode,
    string Message,
    bool ControllerPoseValid = false,
    bool UnlockKeypadExpanded = false,
    string? DiagnosticExceptionType = null,
    string? DiagnosticExceptionMessage = null,
    string? HeadsetModel = null,
    string? ControllerType = null,
    bool PointerPoseBound = false,
    bool PointerPoseActive = false,
    bool TouchBound = false,
    bool TouchActive = false,
    bool GrabBound = false,
    bool GrabActive = false,
    bool ScaleBound = false,
    bool ScaleActive = false)
{
    public PhoneInputPathDiagnostic? InputPath { get; init; }
    public static OpenVrPhoneInteractionSnapshot Stopped { get; } = new(
        false,
        false,
        false,
        false,
        OpenVrReasonCodes.InputStopped,
        "SteamVR 手柄输入未运行");
}

public sealed record OpenVrBindingResult(
    bool Succeeded,
    string ReasonCode,
    string Message)
{
    public SteamVrStartupDiagnostic? StartupDiagnostic { get; init; }
}

internal sealed partial class OpenVrPhoneInteraction : IDisposable
{
    private readonly Func<OpenVrPhonePlaceholderState>? _phoneState;
    private const string _phoneGrabPath = "/actions/phonecontact/in/grab";
    private const string _phoneScalePath = "/actions/phonecontact/in/scale";
    private const string _phoneTouchPath = "/actions/phonecontact/in/touch";
    private const string _phonePointerPosePath = "/actions/pointer/in/PhonePointerPose";
    private const string _menuDismissPath = "/actions/pointer/in/MenuDismiss";
    private const string _phoneButtonStatePath =
        "/actions/phonebuttonstate/in/AnyPhoneInputPressed";
    private const int _pollIntervalMilliseconds = 8;
    // Fixed scratch buffer: includes geometry cancellation before ordinary input.
    private const int _maximumCommandsPerPoll = 32;
    private readonly object _openVrGate;
    private readonly HandPointer _left, _right;
    private HandPointer? _grabOwner, _menuOwner;
    private ControllerKeyMap? _appliedKeys;
    private ulong _captureSet, _contactSet;
    private bool _inputSuspended;
    private readonly object _stateGate = new();
    private readonly OpenVrBindingHealthMonitor _bindingHealth = new();
    private readonly OpenVrGrabAwakePolicy _grabAwakePolicy = new();
    private readonly OpenVrPhoneRim _rim;
    private readonly OpenVrPhoneMenuState _menu = new();
    private readonly OpenVrSurfaceUploads _uploads = new();
    private readonly OpenVrPhoneMenuView _menuView;
    private bool _presentationStopped;
    private volatile bool _phonePresented;
    private int _appliedInputRevision = -1;
    private readonly OpenVrPlacementStore _placementStore;
    private readonly OpenVrInputEvidence _inputEvidence = new();
    private int _latestFrameWidth, _latestFrameHeight;
    private long _appliedControlGeometryRevision;
    private readonly OpenVrGeometryRevisionGate _geometryRevision = new();
    public void NotifyControlGeometryRevision(long revision) => _geometryRevision.Notify(revision);
    private readonly CVRSystem _system;
    private readonly CVROverlay _overlay;
    private readonly ulong _overlayHandle;
    private readonly float _initialDistanceMeters;
    private readonly Action<bool> _setVideoVisible;
    private readonly ManualResetEventSlim _stopSignal = new(false);
    private readonly Thread _worker;
    private readonly VRActiveActionSet_t[] _activeActionSets = new VRActiveActionSet_t[12];
    private bool _inputOverridesAvailable;
    private readonly TrackedDevicePose_t[] _trackedPoses =
        new TrackedDevicePose_t[OpenVR.k_unMaxTrackedDeviceCount];
    private HmdMatrix34_t _overlayTransform;
    private HmdMatrix34_t _presentedPose;
    private bool _facingDiscontinuity;
    private HmdMatrix34_t _grabRelativeTransform;
    private readonly OpenVrManualPhoneRoll _manualRoll = new();
    private OpenVrPhoneSurface _grabSurface;
    private ulong _actionSet;
    private ulong _pointerActionSet;
    private ulong _phoneButtonStateActionSet;
    private readonly OpenVrControllerKeys _keys = new();
    private ulong _phoneGrabAction;
    private ulong _phoneScaleAction;
    private ulong _phoneTouchAction;
    private ulong _phonePointerPoseAction;
    private ulong _menuDismissAction;
    private volatile int _phoneLockState;
    private ulong _phoneButtonStateAction;
    private IDisposable? _actionUpdateLease;
    private long _bindingRevision = -1;
    private bool _grabbed;
    private bool _worldAnchored;
    private bool _bindingHealthStarted;
    private float _baseWidthMeters = 0.65f;
    private float _appliedWidthMeters = float.NaN;
    private float _frameAspectRatio = 1f;
    private float _scaleFactor = 1f;
    private float _grabUvX = 0.5f;
    private float _grabUvY = 0.5f;
    private long _lastGrabTimestamp;
    private volatile bool _keepAwakeWhileGrabbed;
    private volatile bool _unlockKeypadEnabled;
    private volatile int _screenGuardState;

    public void SetScreenGuard(bool enabled, bool faulted)
    {
        _screenGuardState = (enabled ? 1 : 0) | (faulted ? 2 : 0);
    }
    private volatile bool _frameReady;
    private bool _standaloneMenu;

    // Called under ApiGate, like video submission. The menu has useful geometry
    // before a video frame arrives; video readiness only authorizes phone input.
    public void EnableStandaloneMenu()
    {
        _standaloneMenu = true;
        _presentationStopped = false;
    }

    public void DisconnectVideo()
    {
        ResetHandInput();
        _frameReady = false;
        _phonePresented = false;
        _phoneLockState = 0;
        _screenGuardState = 0;
        _menu.ResetInput();
    }
    private string? _headsetModel;
    private string? _controllerType;
    private bool _pointerPoseBound;
    private bool _pointerPoseActive;
    private bool _touchBound;
    private bool _touchActive;
    private bool _grabBound;
    private bool _grabActive;
    private bool _scaleBound;
    private bool _scaleActive;
    private volatile bool _stopping;
    private bool _disposed;

    public OpenVrPhoneInteraction(
        object openVrGate,
        CVRSystem system,
        CVROverlay overlay,
        ulong overlayHandle,
        float initialDistanceMeters,
        Action<bool> setVideoVisible, OpenVrVideoSettingsChannel? videoSettings = null, OpenVrTranslationChannel? translation = null,
        OpenVrClipboardChannel? clipboard = null, Func<OpenVrPhonePlaceholderState>? phoneState = null)
    {
        _phoneState = phoneState;
        _menu.VideoSettings = videoSettings;
        _menu.Translation = translation;
        _menu.Clipboard = clipboard;
        _openVrGate = openVrGate;
        _system = system;
        _overlay = overlay;
        _overlayHandle = overlayHandle;
        _initialDistanceMeters = initialDistanceMeters;
        _setVideoVisible = setVideoVisible;
        _left = new(OpenVrControllerHand.Left, overlay);
        _right = new(OpenVrControllerHand.Right, overlay);
        _rim = new OpenVrPhoneRim(overlay, uploads: _uploads);
        _menuView = new OpenVrPhoneMenuView(overlay, uploads: _uploads);
        using (CancellationTokenSource placementLoad = new(TimeSpan.FromSeconds(2)))
        {
            OpenVrSavedPlacement? saved = OpenVrPlacementStore.LoadAsync(OpenVrPlacementStore.DefaultPath, placementLoad.Token)
                .GetAwaiter().GetResult();
            _scaleFactor = saved?.Scale ?? 1f;
        }
        Snapshot = new OpenVrPhoneInteractionSnapshot(
            false,
            false,
            false,
            false,
            OpenVrReasonCodes.InputStarting,
            "正在准备 SteamVR 手柄输入");

        SetInitialTransform();
        _placementStore = new OpenVrPlacementStore(OpenVrPlacementStore.DefaultPath);
        _worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "VRPhoneScreen SteamVR input",
        };
        _worker.Start();
    }

    public OpenVrPhoneInteractionSnapshot Snapshot { get; private set; }

    public OpenVrBindingHealthSnapshot BindingHealth => _bindingHealth.Snapshot;
    public bool PhonePresented => _phonePresented;

    public event OpenVrPhoneInputSink? PhoneInputReceived;
    internal PhoneInputPathDiagnostic CaptureInputEvidence() => _inputEvidence.Snapshot(Environment.TickCount64, true);

    // Both physical hands are active throughout a session.
    public ValueTask SwitchControllerHandAsync(OpenVrControllerHand hand, CancellationToken cancellationToken) =>
        _disposed ? ValueTask.FromException(new ObjectDisposedException(nameof(OpenVrPhoneInteraction))) :
            cancellationToken.IsCancellationRequested ? ValueTask.FromCanceled(cancellationToken) : ValueTask.CompletedTask;

    public void ConfigureLockScreenFeatures(
        bool keepAwakeWhileGrabbed,
        bool unlockKeypadEnabled)
    {
        _keepAwakeWhileGrabbed = keepAwakeWhileGrabbed;
        _unlockKeypadEnabled = unlockKeypadEnabled;
    }

    public OpenVrBindingResult OpenBindingUi()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        OpenVrPhoneInteractionSnapshot snapshot = GetSnapshot();
        if (!snapshot.InputReady || _actionSet == OpenVR.k_ulInvalidActionSetHandle)
        {
            return new OpenVrBindingResult(false, snapshot.ReasonCode, snapshot.Message);
        }

        lock (_openVrGate)
        {
            return OpenVrInputManifest.OpenBindingUi(_actionSet);
        }
    }

    public void SetPhoneLocked(bool? locked) => _phoneLockState = locked switch { true => 2, false => 1, _ => 0 };

    public void UpdateFrameGeometry(float baseWidthMeters, int frameWidth, int frameHeight, bool classicShell)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(baseWidthMeters, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameHeight, 1);
        _baseWidthMeters = baseWidthMeters;
        _frameAspectRatio = frameWidth / (float)frameHeight;
        _latestFrameWidth = frameWidth; _latestFrameHeight = frameHeight;
        _menu.FrameClassicShell = classicShell;
        _frameReady = true;
        ApplyOverlayWidth();
    }

    public void ConfirmFrameGeometry() => _geometryRevision.FramePresented();

    // Both callers hold ApiGate. Visibility has one owner even though video and
    // input are independently scheduled. Video never unconditionally shows it.
    public void RefreshTrackedPresentation()
    {
        // Video submission and the input retry interval can both refresh a visible group.
        RefreshTracking();
        RenderPresentation(OpenVrRuntimeHost.ActionUpdates.Read());
        if (!_menu.ControlsVisible) { HidePointers(); }
    }

    public void StopPresentation()
    {
        _presentationStopped = true;
        _menu.SetEnvironment(false, _menu.DashboardVisible, _unlockKeypadEnabled);
        try
        {
            _setVideoVisible(false);
            _phonePresented = false;
        }
        finally
        {
            _menuView.Hide();
            _rim.Update(false, _overlayTransform, CurrentWidthMeters, _frameAspectRatio);
            HidePointers();
        }
    }

    private void UpdatePresentationEnvironment()
    {
        _menu.DisconnectedPlaceholder = _standaloneMenu && !_frameReady;
        if (_menu.DisconnectedPlaceholder) { _menu.PlaceholderState = _phoneState?.Invoke() ?? OpenVrPhonePlaceholderState.Disconnected; }
        bool headValid = _trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].bPoseIsValid;
        _menu.SetEnvironment((_standaloneMenu || _frameReady) && _worldAnchored && headValid && !_presentationStopped,
            _overlay.IsDashboardVisible(), _unlockKeypadEnabled && _frameReady);
        _menu.SetLocked(_phoneLockState switch { 2 => true, 1 => false, _ => null });
    }

    private void SynchronizePhoneVisibility()
    {
        bool videoVisible = _frameReady && _menu.PhoneVisible;
        if (_phonePresented == videoVisible) { return; }
        _setVideoVisible(videoVisible);
        _phonePresented = videoVisible;
    }

    private void RenderPresentation(OpenVrSharedPlayspaceInput playspace, bool recall = false)
    {
        UpdatePresentationEnvironment();
        _menu.SynchronizeSettings(playspace);
        HmdMatrix34_t head = _trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].mDeviceToAbsoluteTracking;
        if (_menu.PhoneVisible)
        {
            HmdMatrix34_t position = recall || (!_standaloneMenu && !_phonePresented)
                ? OpenVrPhonePlacement.InFrontOf(head, _initialDistanceMeters) : _overlayTransform;
            HmdMatrix34_t facing = _manualRoll.FaceViewer(position, head);
            // Input polling and video presentation can publish the same sample.
            if (!OpenVrPhonePlacement.SamePose(_presentedPose, facing))
            {
                Check(_overlay.SetOverlayTransformAbsolute(_overlayHandle,
                    ETrackingUniverseOrigin.TrackingUniverseStanding, ref facing), "更新手机浮窗朝向");
                // A frame submission can observe a crossing between two input polls.
                _facingDiscontinuity |= OpenVrPhonePlacement.TurnedOver(_presentedPose, facing);
                _presentedPose = facing;
            }
            _overlayTransform = facing;
        }
        _menuView.Render(_menu, _overlayTransform, CurrentWidthMeters, _frameAspectRatio, playspace);
        SynchronizePhoneVisibility();
        _rim.Update(_menu.PhoneVisible && (_phonePresented || _menu.DisconnectedPlaceholder), _overlayTransform, CurrentWidthMeters, _frameAspectRatio, _menu.ClassicShell);
    }

    internal void RequestStop()
    {
        _stopping = true;
        _stopSignal.Set();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        RequestStop();
        // The outer retirement operation owns these objects until both workers
        // finish. Its caller has a deadline independent of this cleanup thread.
        _worker.Join();
        _uploads.Dispose();

        lock (_openVrGate)
        {
            ResetHandInput();
            _left.Dispose();
            _right.Dispose();
            _rim.Dispose();
            _menuView.Dispose();
            QueuePlacement();
        }
        _placementStore.Dispose();

        Publish(OpenVrPhoneInteractionSnapshot.Stopped with { InputPath = CaptureInputEvidence() });
        _stopSignal.Dispose();
    }

    private void Run()
    {
        while (!_stopping)
        {
            bool inputInitialized = false;
            try
            {
                if (!Monitor.TryEnter(OpenVrRuntimeHost.InputHandoff, TimeSpan.FromMilliseconds(100)))
                { throw new InvalidOperationException("SteamVR standalone input is busy"); }
                try { InitializeInput(); }
                finally { Monitor.Exit(OpenVrRuntimeHost.InputHandoff); }
                inputInitialized = true;
                while (!_stopping)
                {
                    if (!PollInput())
                    {
                        break;
                    }

                    if (_stopSignal.Wait(_pollIntervalMilliseconds))
                    {
                        break;
                    }
                }
            }
            catch (Exception exception)
            {
                ReleaseActionUpdateLease();
                long now = Environment.TickCount64;
                _bindingHealth.Advance(now);
                if (!inputInitialized)
                {
                    _bindingHealth.RecordInitializationFailure(now);
                }

                lock (_openVrGate)
                {
                    ResetHandInput();
                    _menu.ResetInput();
                }

                Publish(new OpenVrPhoneInteractionSnapshot(
                    false,
                    _worldAnchored,
                    false,
                    false,
                    OpenVrReasonCodes.InputReconnecting,
                    "SteamVR 手柄输入暂时不可用，正在重试",
                    DiagnosticExceptionType: exception.GetType().FullName,
                    DiagnosticExceptionMessage: exception.Message)
                { InputPath = CaptureInputEvidence() });
                // Update presentation even without video frames or working action bindings.
                long retryAt = Environment.TickCount64 + 1000;
                try
                {
                    while (Environment.TickCount64 < retryAt && !_stopSignal.Wait(_pollIntervalMilliseconds))
                    {
                        lock (_openVrGate) { RefreshTrackedPresentation(); }
                    }
                }
                catch (Exception)
                {
                    // The overlay runtime itself is unavailable. Retain the original retry budget.
                    _stopSignal.Wait((int)Math.Clamp(retryAt - Environment.TickCount64, 0, 1000));
                }
            }
        }

        ReleaseActionUpdateLease();
    }

    private void ReleaseActionUpdateLease()
    {
        Interlocked.Exchange(ref _actionUpdateLease, null)?.Dispose();
    }

    private void InitializeInput()
    {
        lock (_openVrGate)
        {
            if (!_bindingHealthStarted)
            {
                _bindingHealth.Begin(Environment.TickCount64);
                _bindingHealthStarted = true;
            }

            EVRInputError manifestError = OpenVrRuntimeHost.EnsureActionManifestSubmitted();
            if (manifestError != EVRInputError.IPCError)
            {
                Check(manifestError, "动作清单");
            }

            _actionSet = OpenVrInputManifest.GetActionSet();
            _pointerActionSet = OpenVrInputManifest.GetPointerActionSet();
            _phoneButtonStateActionSet = OpenVrInputManifest.GetPhoneButtonStateActionSet();
            Check(OpenVR.Input.GetActionSetHandle("/actions/phonecontact", ref _contactSet), "手机触控动作集");
            _keys.Initialize(OpenVR.Input);
            Check(OpenVR.Input.GetActionHandle(_phoneGrabPath, ref _phoneGrabAction), "抓取浮窗");
            Check(OpenVR.Input.GetActionHandle(_phoneScalePath, ref _phoneScaleAction), "调整远近");
            Check(OpenVR.Input.GetActionHandle(_phoneTouchPath, ref _phoneTouchAction), "触控手机");
            Check(OpenVR.Input.GetActionHandle(
                _phonePointerPosePath,
                ref _phonePointerPoseAction), "手机指针姿态");
            Check(OpenVR.Input.GetActionHandle(_menuDismissPath, ref _menuDismissAction), "菜单外点击");
            Check(OpenVR.Input.GetActionHandle(
                _phoneButtonStatePath,
                ref _phoneButtonStateAction), "手机输入原始状态");
            Check(OpenVR.Input.GetInputSourceHandle("/user/hand/left", ref _left.Source), "左手输入源");
            Check(OpenVR.Input.GetInputSourceHandle("/user/hand/right", ref _right.Source), "右手输入源");
            Check(OpenVR.Input.GetActionSetHandle(OpenVrInputCaptureBindings.ActionSet, ref _captureSet), "手机输入捕获");
            EVRSettingsError settingsError = EVRSettingsError.None;
            OpenVR.Settings.SetBool(
                OpenVR.k_pch_SteamVR_Section,
                OpenVR.k_pch_SteamVR_AllowGlobalActionSetPriority,
                true,
                ref settingsError);
            _inputOverridesAvailable = settingsError == EVRSettingsError.None &&
                OpenVR.Settings.GetBool(OpenVR.k_pch_SteamVR_Section,
                    OpenVR.k_pch_SteamVR_AllowGlobalActionSetPriority, ref settingsError) &&
                settingsError == EVRSettingsError.None;

            _actionUpdateLease ??= OpenVrRuntimeHost.ActionUpdates.AcquirePhonePoller();
        }

        Publish(new OpenVrPhoneInteractionSnapshot(
            true,
            _worldAnchored,
            false,
            false,
            OpenVrReasonCodes.InputReady,
            "SteamVR 手柄输入已就绪")
        { InputPath = _inputEvidence.Snapshot(Environment.TickCount64) });
    }

    internal static int ShortcutPriority(bool suspended, int active, int observe, int capture) =>
        suspended ? 0 : Math.Max(2, Math.Max(observe, Math.Max(active, capture)));

    internal static int CapturePriority(bool available, bool validController, bool visibleTarget, bool grabbed) =>
        available && validController && (visibleTarget || grabbed) ? OpenVR.k_nActionSetOverlayGlobalPriorityMin : 0;

    private bool DrainBindingEvents()
    {
        OpenVrRuntimeHost.Events.Poll(_system);
        return OpenVrRuntimeHost.Events.TakeBindingFailure();
    }

    private static bool HasBinding(ulong action)
    {
        InputBindingInfo_t binding = default;
        uint bindingCount = 0;
        EVRInputError error = OpenVR.Input.GetActionBindingInfo(
            action,
            ref binding,
            (uint)Marshal.SizeOf<InputBindingInfo_t>(),
            1,
            ref bindingCount);
        return error == EVRInputError.None && bindingCount > 0;
    }

    private void UpdateGrab(
        HmdMatrix34_t controllerPose,
        bool validControllerPose,
        bool hovered,
        VROverlayIntersectionResults_t hit,
        bool grab,
        InputAnalogActionData_t scale,
        OpenVrPhoneSurface surface)
    {
        bool started = false;
        if (hovered && validControllerPose && grab && !_grabbed)
        {
            _grabSurface = surface;
            _grabRelativeTransform = OpenVrTransformMath.Multiply(
                OpenVrTransformMath.InverseRigid(controllerPose),
                _overlayTransform);
            _grabUvX = Math.Clamp(hit.vUVs.v0, 0, 1);
            _grabUvY = Math.Clamp(hit.vUVs.v1, 0, 1);
            _grabbed = true;
            started = true;
            _lastGrabTimestamp = Environment.TickCount64;
        }
        if (!_grabbed)
        {
            return;
        }

        long now = Environment.TickCount64;
        float elapsedSeconds = Math.Clamp((now - _lastGrabTimestamp) / 1000f, 0.001f, 0.05f);
        _lastGrabTimestamp = now;
        if (started) { _manualRoll.BeginGrab(controllerPose); }
        else { _manualRoll.UpdateGrab(controllerPose, _overlayTransform, elapsedSeconds); }
        if (scale.bActive && MathF.Abs(scale.y) > 0.2f)
        {
            float previousWidth = CurrentWidthMeters;
            float scaleMultiplier = MathF.Exp(scale.y * elapsedSeconds * 1.25f);
            _scaleFactor = OpenVrPhoneScaleRange.Clamp(_scaleFactor * scaleMultiplier);
            float currentWidth = CurrentWidthMeters;
            if (MathF.Abs(previousWidth - currentWidth) > 0.0001f)
            {
                _overlayTransform = OpenVrPhoneGroupLayout.AnchorScale(_grabSurface, _overlayTransform,
                    previousWidth, currentWidth, _frameAspectRatio, _grabUvX, _grabUvY, _menu.ClassicShell);
                ApplyOverlayWidth();
                _grabRelativeTransform = OpenVrTransformMath.Multiply(
                    OpenVrTransformMath.InverseRigid(controllerPose),
                    _overlayTransform);
            }
        }

        HmdMatrix34_t target = OpenVrTransformMath.Multiply(
            controllerPose,
            _grabRelativeTransform);
        _overlayTransform = OpenVrTransformMath.SmoothPosition(_overlayTransform, target, elapsedSeconds);
    }

    private float CurrentWidthMeters => _baseWidthMeters * _scaleFactor;

    private void ApplyOverlayWidth()
    {
        float widthMeters = CurrentWidthMeters;
        if (float.IsFinite(_appliedWidthMeters) &&
            MathF.Abs(widthMeters - _appliedWidthMeters) <= 0.0001f)
        {
            return;
        }

        Check(
            _overlay.SetOverlayWidthInMeters(_overlayHandle, widthMeters),
            "调整手机浮窗尺寸");
        _appliedWidthMeters = widthMeters;
    }

    private static void AppendShortcutCommands(ControllerKeyFrame frame, Span<OpenVrPhoneInputCommand> commands, ref int count)
    {
        if (frame.Includes(ControllerShortcut.Back)) { commands[count++] = new(PhoneInputCommandKind.Back); }
        if (frame.Includes(ControllerShortcut.Home)) { commands[count++] = new(PhoneInputCommandKind.Home); }
        if (frame.Includes(ControllerShortcut.Recents)) { commands[count++] = new(PhoneInputCommandKind.RecentApps); }
        if (frame.Includes(ControllerShortcut.ControlPanel)) { commands[count++] = new(PhoneInputCommandKind.OpenControlPanel); }
        if (frame.Includes(ControllerShortcut.Screenshot)) { commands[count++] = new(PhoneInputCommandKind.Screenshot); }
    }

    private bool TryIntersect(HmdMatrix34_t pointer, out VROverlayIntersectionResults_t hit)
    {
        if (!_worldAnchored)
        {
            hit = default;
            return false;
        }

        bool intersects = OpenVrPhoneRaycaster.TryIntersect(
            pointer,
            _overlayTransform,
            CurrentWidthMeters,
            _frameAspectRatio,
            out hit);
        return intersects && OpenVrPhoneShellGeometry.ContainsScreenPoint(hit.vUVs.v0, hit.vUVs.v1, _frameAspectRatio, _menu.ClassicShell);
    }

    private void SetInitialTransform()
    {
        HmdMatrix34_t relative = OpenVrTransformMath.Identity();
        relative.m11 = -_initialDistanceMeters;
        lock (_openVrGate)
        {
            _system.GetDeviceToAbsoluteTrackingPose(
                ETrackingUniverseOrigin.TrackingUniverseStanding,
                0,
                _trackedPoses);
            if (_trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].bPoseIsValid)
            {
                _overlayTransform = OpenVrTransformMath.Multiply(
                    _trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].mDeviceToAbsoluteTracking,
                    relative);
                Check(
                    _overlay.SetOverlayTransformAbsolute(
                        _overlayHandle,
                        ETrackingUniverseOrigin.TrackingUniverseStanding,
                        ref _overlayTransform),
                    "固定手机浮窗");
                _worldAnchored = true;
            }
            else
            {
                _overlayTransform = relative;
                Check(
                    _overlay.SetOverlayTransformTrackedDeviceRelative(
                        _overlayHandle,
                        OpenVR.k_unTrackedDeviceIndex_Hmd,
                        ref relative),
                    "设置手机浮窗初始位置");
            }
        }
    }

    private void RefreshTracking()
    {
        _system.GetDeviceToAbsoluteTrackingPose(
            ETrackingUniverseOrigin.TrackingUniverseStanding,
            0,
            _trackedPoses);
        if (_worldAnchored || !_trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].bPoseIsValid)
        {
            return;
        }

        _overlayTransform = OpenVrTransformMath.Multiply(
            _trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd].mDeviceToAbsoluteTracking,
            _overlayTransform);
        Check(
            _overlay.SetOverlayTransformAbsolute(
                _overlayHandle,
                ETrackingUniverseOrigin.TrackingUniverseStanding,
                ref _overlayTransform),
            "固定手机浮窗");
        _worldAnchored = true;
    }

    private void QueuePlacement()
    {
        if (_frameReady)
        {
            _placementStore.Queue(new OpenVrSavedPlacement(_scaleFactor));
        }
    }

    private string? ReadTrackedDeviceProperty(
        uint deviceIndex,
        ETrackedDeviceProperty property)
    {
        ETrackedPropertyError error = ETrackedPropertyError.TrackedProp_Success;
        StringBuilder lengthProbe = new(1);
        uint length = _system.GetStringTrackedDeviceProperty(
            deviceIndex,
            property,
            lengthProbe,
            0,
            ref error);
        if (length <= 1 || error is not (
                ETrackedPropertyError.TrackedProp_Success or
                ETrackedPropertyError.TrackedProp_BufferTooSmall))
        {
            return null;
        }

        StringBuilder value = new((int)length);
        error = ETrackedPropertyError.TrackedProp_Success;
        _ = _system.GetStringTrackedDeviceProperty(
            deviceIndex,
            property,
            value,
            length,
            ref error);
        return error == ETrackedPropertyError.TrackedProp_Success && value.Length > 0
            ? value.ToString()
            : null;
    }

    private void GetViewerPosition(out float x, out float y, out float z)
    {
        TrackedDevicePose_t hmd = _trackedPoses[OpenVR.k_unTrackedDeviceIndex_Hmd];
        if (hmd.bPoseIsValid)
        {
            x = hmd.mDeviceToAbsoluteTracking.m3;
            y = hmd.mDeviceToAbsoluteTracking.m7;
            z = hmd.mDeviceToAbsoluteTracking.m11;
            return;
        }

        x = _overlayTransform.m3 + _overlayTransform.m2;
        y = _overlayTransform.m7 + _overlayTransform.m6;
        z = _overlayTransform.m11 + _overlayTransform.m10;
    }

    private OpenVrPhoneInteractionSnapshot GetSnapshot()
    {
        lock (_stateGate)
        {
            return Snapshot;
        }
    }

    private void Publish(OpenVrPhoneInteractionSnapshot snapshot)
    {
        lock (_stateGate)
        {
            Snapshot = snapshot;
        }
    }

    private void EmitPhoneInput(OpenVrPhoneInputCommand command)
    {
        if (!_frameReady) { return; }
        if (command.ScreenWidth < 1 || command.ScreenHeight < 1)
        { command = command with { ScreenWidth = _latestFrameWidth, ScreenHeight = _latestFrameHeight }; }
        command = command with { GeometryRevision = command.GeometryRevision ?? _appliedControlGeometryRevision };
        _inputEvidence.Emitted(command.Kind);
        try { PhoneInputReceived?.Invoke(command); }
        catch { _inputEvidence.SinkFailed(); throw; }
    }

    private static void Check(EVRInputError error, string operation)
    {
        if (error != EVRInputError.None)
        {
            throw new InvalidOperationException($"{operation}失败：{error}");
        }
    }

    private static void Check(EVROverlayError error, string operation)
    {
        if (error != EVROverlayError.None)
        {
            throw new InvalidOperationException($"{operation}失败：{error}");
        }
    }
}
