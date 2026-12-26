using System.Drawing.Drawing2D;
using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.App.Views;
using VRPhoneScreenOverlay.Core;
using VRPhoneScreenOverlay.Diagnostics;
using VRPhoneScreenOverlay.Session;
using VRPhoneScreenOverlay.Settings;
using VRPhoneScreenOverlay.SteamVR;
using VRPhoneScreenOverlay.Update;

namespace VRPhoneScreenOverlay.App;

internal sealed partial class MainForm : ExitConfirmationForm
{
    internal void ConfigureSoftwareData(SoftwareDataCleanup cleanup, Action<SoftwareDataPreview> onCleanup)
    {
        _settingsView.ConfigureSoftwareData(cleanup, plan =>
        {
            if (ExitCommitted || _operationInProgress || _installingUpdate) { return false; }
            onCleanup(plan);
            ConfirmExit();
            return true;
        });
    }

    private readonly UiNotificationDispatcher _notifications;
    protected override void ShowExitConfirmation()
    {
        if (ExitCommitted) { _closeConfirmation.BringToFront(); return; }
        if (_installingUpdate) { _closeConfirmation.BringToFront(); return; }
        _closeConfirmation.ConfigureClose();
        _closeConfirmation.Visible = true;
        _closeConfirmation.BringToFront();
        _closeConfirmation.MinimizeButton.Focus();
    }

    private static readonly (DiagnosticIssueType Type, string Label)[] _diagnosticIssueTypes =
    [
        (DiagnosticIssueType.Video, "视频异常"),
        (DiagnosticIssueType.Audio, "音频异常"),
        (DiagnosticIssueType.Control, "控制异常"),
        (DiagnosticIssueType.DeviceConnection, "手机连接异常"),
        (DiagnosticIssueType.SteamVrBinding, "SteamVR / 手柄绑定异常"),
        (DiagnosticIssueType.PlayspaceDrag, "空间拖拽异常"),
        (DiagnosticIssueType.Update, "软件更新异常"),
        (DiagnosticIssueType.Other, "其他问题"),
    ];
    private readonly AppRuntime _runtime;
    private readonly PhonePlatformConnection _phone;
    private readonly IPhoneOverlayService _phoneOverlay;
    private readonly IPhoneAudioService _phoneAudio;
    private readonly IPhoneControlService _phoneControl;
    private readonly IPhoneMediaSessionCoordinator _mediaSession;
    private readonly IOpenVrPlayspaceDragService _playspaceDrag;
    private readonly IAppSettingsService _settings;
    private readonly SettingsApplicationService _settingsApplication;
    private readonly IUpdateService _updateService;
    private readonly IAnonymousDiagnosticsService _diagnosticsService;
    private readonly string? _connectionLogPath;
    private HomePageView _homePage = null!;
    private Label _phoneDetails = null!;
    private Label _videoStatus = null!;
    private Label _audioStatus = null!;
    private Label _controlStatus = null!;
    private Label _steamVrStatus = null!;
    private Label _operationStatus = null!;
    private Label _metricResolution = null!;
    private Label _metricBitrate = null!;
    private Label _metricFrameRate = null!;
    private Label _metricLatency = null!;
    private Label _playspaceStatus = null!;
    private Label _playspaceCoordinates = null!;
    private ListBox _deviceList = null!;
    private Button _refreshButton = null!;
    private ModernButton _phoneOverlayButton = null!;
    private Button _steamVrBindingsButton = null!;
    private Button _checkUpdateButton = null!;
    private Button _uploadDiagnosticsButton = null!;
    private Button _prepareDiagnosticsButton = null!;
    private Button _cancelDiagnosticReportButton = null!;
    private DiagnosticIssueSelectorControl _diagnosticIssueTypeComboBox = null!;
    private ModernDateTimeInput _diagnosticOccurredAtPicker = null!;
    private ModernMultilineInput _diagnosticDescriptionTextBox = null!;
    private AboutPageView _aboutPage = null!;
    private Label _aboutOperationStatus = null!;
    private CheckBox _keepAwakeWhileGrabbedToggle = null!;
    private CheckBox _vrUnlockKeypadToggle = null!;
    private SettingsPageView _settingsView = null!;
    private Label _videoOperationStatus = null!;
    private ControllerBindingsView _bindingGuideView = null!;
    private int _bindingGuideRevision;
    private CloseConfirmationView _closeConfirmation = null!;
    private readonly PhoneBindingSynchronizationService _bindingSynchronization;
    private OpenVrBindingResult? _startupSteamVrWarning;
    private OpenVrBindingResult? _lastStartupRegistration;
    private readonly SteamVrStartupService _startupService;
    private CheckBox _playspaceDragToggle = null!;
    private FixedChoiceDropDown<VideoResolutionProfile> _resolutionSelector = null!;
    private FixedChoiceDropDown<int> _bitrateSelector = null!;
    private FixedChoiceDropDown<int> _frameRateSelector = null!;
    private Button _applySettingsButton = null!;
    private Button _discardSettingsButton = null!;
    private Label _qualityStatus = null!;
    private SteamVrBindingNotice _steamVrBindingNotice = null!;
    private readonly CancellationTokenSource _formLifetime = new();
    private readonly UiOperationLifetime _uiOperations = new();
    private DateTimeOffset _nextPhoneControlStartAt;
    private bool _updatingDeviceList;
    private bool _operationInProgress;
    private bool _immediateSettingsInProgress;
    private bool _bindingRecoveryInProgress;
    private bool _updatingSettingsControls;
    private VideoPageView _videoView = null!;
    private VideoUploadModeSelectorControl _uploadModeSelector = null!;
    private AppSettings _pendingSettings;
    private bool _settingsDirty;
    private bool _aboutOperationInProgress;
    private readonly VrMenuService _vrMenu;
    private UpdateRelease? _availableUpdate;
    private Icon? _windowIcon;

    public MainForm(
        AppRuntime runtime,
        PhonePlatformConnection phone,
        IPhoneOverlayService phoneOverlay,
        IPhoneAudioService phoneAudio,
        IPhoneControlService phoneControl,
        IPhoneMediaSessionCoordinator mediaSession,
        IOpenVrPlayspaceDragService playspaceDrag,
        IAppSettingsService settings,
        IUpdateService updateService,
        IAnonymousDiagnosticsService diagnosticsService,
        string? connectionLogPath,
        VrMenuService vrMenu,
        SettingsApplicationService settingsApplication,
        PhoneBindingSynchronizationService bindingSynchronization,
        SteamVrStartupService startupService,
        DiagnosticCaptureService capture,
        Func<string>? picoStatus = null, OpenVrBindingResult? startupSteamVrWarning = null,
        string? updateRestartBlockedReason = null, Func<Task>? armExitDeadline = null)
        : base(armExitDeadline)
    {
        _notifications = new(this);
        _vrMenu = vrMenu;
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _startupService = startupService;
        _captureService = capture;
        _updateRestartBlockedReason = updateRestartBlockedReason is UpdateInstallAvailability.SharedAdbInUse or UpdateInstallAvailability.OwnerUnavailable or UpdateReasonCodes.RecoveryUnavailable or UpdateReasonCodes.HistoryCapacityExceeded or UpdateReasonCodes.InstallFailed
            ? updateRestartBlockedReason : null;
        _phone = phone ?? throw new ArgumentNullException(nameof(phone));
        _phoneOverlay = phoneOverlay ?? throw new ArgumentNullException(nameof(phoneOverlay));
        _phoneAudio = phoneAudio ?? throw new ArgumentNullException(nameof(phoneAudio));
        _phoneControl = phoneControl ?? throw new ArgumentNullException(nameof(phoneControl));
        _mediaSession = mediaSession ?? throw new ArgumentNullException(nameof(mediaSession));
        _playspaceDrag = playspaceDrag ?? throw new ArgumentNullException(nameof(playspaceDrag));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _settingsApplication = settingsApplication;
        _bindingSynchronization = bindingSynchronization;
        _startupSteamVrWarning = startupSteamVrWarning is { Succeeded: false } ? startupSteamVrWarning : null;
        _lastStartupRegistration = startupService.Snapshot.Registration;
        _bindingSynchronization.Changed += OnBindingSynchronizationChanged;
        _connectionManagement = new(phone, phone, mediaSession, () => BuildVideoOptions(_settings.Snapshot.Value),
            () => _vrMenu.OpenRequested && _settingsApplication.AutomaticVideoAllowed);
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _diagnosticsService = diagnosticsService ?? throw new ArgumentNullException(nameof(diagnosticsService));
        _connectionLogPath = connectionLogPath;
        _pendingSettings = _settings.Snapshot.Value;
        _motionWriter = new MotionSettingsWriter(_settings);
        _motionWriter.Saved += OnMotionSaved;
        _motionRuntime = MotionPreferences.From(_pendingSettings);
        _lastPersistedSettings = _pendingSettings;

        InitializeVisualTree(connectionLogPath is not null);
        _bindingGuideView.KeyEditor.LoadMap(_settings.Snapshot.Value.ControllerKeys);
        _bindingGuideView.SaveKeysButton.Click += OnSaveControllerKeys;
        InitializeCapture();
        InitializeMemoryConsent();
        _settingsView.PicoStatusProvider = picoStatus;
        _settingsView.StartupStatusProvider = () => SteamVrStartupPresentation.Read(_startupService.Snapshot);
        ApplyMotionRuntime(_motionRuntime);

        _phone.StateChanged += OnPhoneStateChanged;
        _phoneOverlay.StateChanged += OnPhoneOverlayStateChanged;
        _phoneAudio.StateChanged += OnPhoneAudioStateChanged;
        _phoneControl.StateChanged += OnPhoneControlStateChanged;
        _mediaSession.StateChanged += OnPhoneMediaSessionStateChanged;
        _playspaceDrag.StateChanged += OnPlayspaceDragStateChanged;
        _vrMenu.StateChanged += OnVrMenuStateChanged;
        _settings.Changed += OnSettingsChanged;
        _startupService.StateChanged += OnSteamVrStartupStateChanged;
        _settingsApplication.VideoRecoveryChanged += OnVideoRecoveryChanged;
        _deviceList.MouseClick += OnDeviceSelected;
        _deviceList.KeyDown += OnDeviceListKeyDown;
        _historyDeviceList.MouseClick += OnDeviceSelected;
        _historyDeviceList.KeyDown += OnDeviceListKeyDown;
        _refreshButton.Click += OnRefreshClicked;
        _phoneOverlayButton.Click += OnPhoneOverlayClicked;
        _steamVrBindingsButton.Click += OnSteamVrBindingsClicked;
        _checkUpdateButton.Click += OnCheckUpdateClicked;
        _prepareDiagnosticsButton.Click += OnPrepareDiagnosticsClicked;
        _aboutPage.OpenDiagnosticLogsButton.Click += OnOpenDiagnosticLogsClicked;
        _uploadDiagnosticsButton.Click += OnUploadDiagnosticsClicked;
        _cancelDiagnosticReportButton.Click += OnCancelDiagnosticReportClicked;
        _diagnosticIssueTypeComboBox.SelectedValueChanged += OnDiagnosticIssueTypeChanged;
        _keepAwakeWhileGrabbedToggle.CheckedChanged += OnImmediateLockScreenSettingChanged;
        _vrUnlockKeypadToggle.CheckedChanged += OnImmediateLockScreenSettingChanged;
        _settingsView.AutoOpenToggle.CheckedChanged += OnAutomationSettingChanged;
        _settingsView.ScreenOffToggle.CheckedChanged += OnAutomationSettingChanged;
        _settingsView.MinimizeToggle.CheckedChanged += OnAutomationSettingChanged;
        _settingsView.PicoToggle.CheckedChanged += OnAutomationSettingChanged;
        _settingsView.SteamVrToggle.CheckedChanged += OnAutomationSettingChanged;
        _steamVrBindingNotice.ReloadRequested += OnReloadLocalBindingRequested;
        _playspaceDragToggle.CheckedChanged += OnPlayspaceDragChanged;
        _resolutionSelector.SelectionCommitted += OnSettingChoiceChanged;
        _bitrateSelector.SelectionCommitted += OnSettingChoiceChanged;
        _frameRateSelector.SelectionCommitted += OnSettingChoiceChanged;
        _videoView.Backend.SelectedValueChanged += OnSettingChoiceChanged;
        _videoView.ShellSelector.SelectedValueChanged += OnSettingChoiceChanged;
        _uploadModeSelector.SelectedValueChanged += OnSettingChoiceChanged;
        _applySettingsButton.Click += OnApplySettingsClicked;
        _discardSettingsButton.Click += OnDiscardSettingsClicked;
        FormClosed += OnFormClosed;
        Shown += OnStartupUpdateShown;
        Shown += OnSteamVrStartupWarningShown;
        Shown += OnControllerDiscoveryShown;
        Shown += OnVideoRecoveryChanged;
        VisibleChanged += (_, _) => PresentPendingUpdate();
        _closeConfirmation.VisibleChanged += (_, _) =>
        {
            if (!_closeConfirmation.Visible && _pendingUpdatePrompt && IsHandleCreated && !IsDisposed)
            { BeginInvoke(PresentPendingUpdate); }
        };
        _phoneOverlay.ConfigureLockScreenFeatures(
            _pendingSettings.KeepAwakeWhileGrabbed,
            _pendingSettings.VrUnlockKeypadEnabled);
        RefreshSettingsControls();
        ConfigurePhoneAutomation();
        UpdatePhoneView(_phone.Snapshot);
        UpdateSteamVrBindingNotice(_phoneOverlay.Snapshot);
        UpdateDashboardSnapshots();
    }

    private async void OnCheckUpdateClicked(object? sender, EventArgs eventArgs)
    {
        _startupUpdateGate.Skip();
        await RunAboutOperationAsync(token => CheckForUpdatesAsync(false, token)).ConfigureAwait(true);
    }

    private async void OnUploadDiagnosticsClicked(object? sender, EventArgs eventArgs) =>
        await UploadDiagnosticsAsync();

    private async Task UploadDiagnosticsAsync()
    {
        if (_aboutOperationInProgress || _operationInProgress) { return; }
        if (!TryCreateDiagnosticUserReport(out DiagnosticUserReport userReport))
        {
            return;
        }

        bool? includeMemory = await ConfirmMemoryUploadAsync();
        if (includeMemory is null || _formLifetime.IsCancellationRequested) { return; }
        _aboutPage.HideDiagnosticReport();
        await RunAboutOperationAsync(async cancellationToken =>
        {
            DateTimeOffset windowEnd = DateTimeOffset.UtcNow;
            if (includeMemory == true) { SetControlText(_aboutPage.DiagnosticsStatus, "正在准备已同意的内存现场…"); }
            ConsentedMemoryAttachment? attachment = includeMemory == true
                ? await _captureService.PrepareConsentedUploadAsync(cancellationToken, windowEnd) : null;
            DiagnosticUploadContext context = CreateDiagnosticContext(userReport) with { MemoryAttachment = attachment, CollectionEnd = attachment?.WindowEnd ?? windowEnd };
            Progress<DiagnosticProgress> progress = new(value =>
            {
                string text = value.TotalBytes > 0 && value.CompletedBytes > 0
                    ? $"{value.Phase} {value.CompletedBytes * 100 / value.TotalBytes}%"
                    : value.Phase;
                SetControlText(_aboutPage.DiagnosticsStatus, text);
            });
            DiagnosticUploadResult result = await _diagnosticsService.BuildAndUploadAsync(
                context,
                progress,
                cancellationToken);
            SetControlText(_aboutPage.DiagnosticsStatus, result.Succeeded
                ? result.CoverageIncomplete ? "已上传，但部分日志可能缺失" : "诊断包已上传"
                : result.RetainedBundlePath is not null
                    ? result.ReasonCode == DiagnosticsReasonCodes.BundleSizeInvalid
                        ? "诊断包过大，无法上传；已保存在本机"
                        : "上传失败；诊断包已保存在本机，可打开软件日志查看"
                    : UserFacingErrorMessages.FromReason(result.ReasonCode, result.Message));
            if (result.Succeeded && includeMemory == true)
            {
                _aboutPage.DiagnosticsStatus.Text += attachment is null ? "（最近6小时暂无可用内存现场）" : "（已附带本次同意的内存现场）";
            }
            SetControlForeColor(
                _aboutPage.DiagnosticsStatus,
                result.Succeeded ? result.CoverageIncomplete ? UiPalette.Warning : UiPalette.Success : UiPalette.Danger);
        }, _aboutPage.DiagnosticsStatus).ConfigureAwait(true);
    }

    private DiagnosticUploadContext CreateDiagnosticContext(DiagnosticUserReport userReport)
    {
        AppSettings settings = _settings.Snapshot.Value;
        AndroidConnectionSnapshot android = _phone.Snapshot;
        PhoneMediaSessionSnapshot media = _mediaSession.Snapshot;
        PhoneOverlaySnapshot video = _phoneOverlay.Snapshot;
        PhoneOverlaySnapshot videoDiagnostics = _phoneOverlay.DiagnosticSnapshot;
        PhoneAudioSnapshot audio = _phoneAudio.Snapshot;
        PhoneAudioSnapshot audioDiagnostics = _phoneAudio.DiagnosticSnapshot;
        PhoneControlSnapshot control = _phoneControl.Snapshot;
        PhoneControlSnapshot controlDiagnostics = _phoneControl.DiagnosticSnapshot;
        OpenVrPlayspaceDragSnapshot playspace = _playspaceDrag.Snapshot;
        OpenVrBindingPreparationSnapshot bindingPreparation =
            OpenVrBindingRecovery.DiagnosticSnapshot;
        return DiagnosticContextBuilder.Build(new(
            Application.ProductVersion, _runtime.Snapshot, settings, android, media, video, videoDiagnostics,
            audio, audioDiagnostics, control, controlDiagnostics, playspace, bindingPreparation,
            new(_lastUpdateCheckAt, _lastUpdateReason, _lastUpdateFailureKind, _lastUpdateHttpStatus),
            userReport, _connectionLogPath, _settingsApplication.VideoTrials,
            _settingsApplication.AutomaticVideoAllowed, _settingsApplication.VideoRecovery,
            _bindingSynchronization.SnapshotRetention, _startupService.Snapshot, _phoneControl.FailureHistory, _mediaSession.StartupDiagnostic, _detectedController));
    }

    private async void OnOpenDiagnosticLogsClicked(object? sender, EventArgs eventArgs)
    {
        await RunAboutOperationAsync(async token =>
        {
            DiagnosticUploadContext context = CreateDiagnosticContext(new(DiagnosticIssueType.Other, DateTimeOffset.Now, null));
            await _diagnosticsService.OpenLocalDirectoriesAsync(token);
            SetControlText(_aboutPage.DiagnosticsStatus, "正在生成诊断包…");
            DiagnosticLocalBundleResult result = await _diagnosticsService.CreateLocalReportAsync(context, null, token);
            string? warning = result.CoverageWarning;
            SetControlText(_aboutPage.DiagnosticsStatus, warning is null ? "诊断包已保存" : "诊断包已保存，但部分日志可能缺失");
            SetControlForeColor(_aboutPage.DiagnosticsStatus, warning is null ? UiPalette.Success : UiPalette.Warning);
        }, _aboutPage.DiagnosticsStatus).ConfigureAwait(true);
    }

    private void OnPrepareDiagnosticsClicked(object? sender, EventArgs eventArgs)
    {
        if (_aboutOperationInProgress)
        {
            return;
        }

        _aboutPage.ShowDiagnosticReport();
        UpdateDiagnosticUploadButton();
        _diagnosticIssueTypeComboBox.Focus();
    }

    private void OnCancelDiagnosticReportClicked(object? sender, EventArgs eventArgs)
    {
        _aboutPage.HideDiagnosticReport();
        SetControlText(_aboutPage.DiagnosticsStatus, "已取消上传诊断包");
        SetControlForeColor(_aboutPage.DiagnosticsStatus, UiPalette.TextSecondary);
    }

    private void OnDiagnosticIssueTypeChanged(object? sender, EventArgs eventArgs) =>
        UpdateDiagnosticUploadButton();

    private void UpdateDiagnosticUploadButton()
    {
        _uploadDiagnosticsButton.Enabled = !_aboutOperationInProgress &&
            _diagnosticIssueTypeComboBox.SelectedIndex >= 0;
    }

    private bool TryCreateDiagnosticUserReport(out DiagnosticUserReport report)
    {
        int selectedIndex = _diagnosticIssueTypeComboBox.SelectedIndex;
        if (selectedIndex < 0 || selectedIndex >= _diagnosticIssueTypes.Length)
        {
            SetControlText(_aboutPage.DiagnosticsStatus, "请先选择问题类型");
            SetControlForeColor(_aboutPage.DiagnosticsStatus, UiPalette.Warning);
            report = null!;
            return false;
        }

        DateTime localTime = DateTime.SpecifyKind(
            _diagnosticOccurredAtPicker.Value,
            DateTimeKind.Unspecified);
        DateTimeOffset occurredAt = new(localTime, TimeZoneInfo.Local.GetUtcOffset(localTime));
        if (!UiInputPolicy.TryNormalizeDescription(
                _diagnosticDescriptionTextBox.Text,
                out string? description))
        {
            SetControlText(_aboutPage.DiagnosticsStatus, "现象描述不能超过 300 字");
            SetControlForeColor(_aboutPage.DiagnosticsStatus, UiPalette.Warning);
            report = null!;
            return false;
        }

        report = new DiagnosticUserReport(
            _diagnosticIssueTypes[selectedIndex].Type,
            occurredAt,
            description);
        return true;
    }

    private async Task RunAboutOperationAsync(Func<CancellationToken, Task> operation, Label? statusTarget = null)
    {
        if (_aboutOperationInProgress)
        {
            return;
        }

        _aboutOperationInProgress = true;
        _checkUpdateButton.Enabled = false;
        _prepareDiagnosticsButton.Enabled = false;
        _aboutPage.OpenDiagnosticLogsButton.Enabled = false;
        _uploadDiagnosticsButton.Enabled = false;
        try
        {
            string? error = await AboutOperationRunner.RunAsync(operation, _formLifetime.Token);
            if (error is not null && !IsDisposed && !Disposing)
            {
                SetControlText(statusTarget ?? _aboutOperationStatus, error);
                if (_closeConfirmation.IsUpdate) { _closeConfirmation.Description.Text = error; }
                SetControlForeColor(statusTarget ?? _aboutOperationStatus, UiPalette.Danger);
            }
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                _aboutOperationInProgress = false;
                _checkUpdateButton.Enabled = true;
                _prepareDiagnosticsButton.Enabled = true;
                _aboutPage.OpenDiagnosticLogsButton.Enabled = true;
                UpdateDiagnosticUploadButton();
            }
        }
    }

    private void OnPhoneStateChanged(object? sender, AndroidConnectionChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnPhoneStateChanged), () => OnPhoneStateChanged(sender, eventArgs))) { return; }

        UpdatePhoneView(eventArgs.Snapshot);
        ConfigurePhoneAutomation();
    }

    private void UpdatePhoneView(AndroidConnectionSnapshot snapshot)
    {
        _wirelessView.UpdateHarmonyDevices(snapshot);
        RefreshAudioChoices();
        _bitrateSelector.Enabled = _frameRateSelector.Enabled = !_operationInProgress && AndroidControlsAvailable;
        _keepAwakeWhileGrabbedToggle.Enabled = _vrUnlockKeypadToggle.Enabled = _settingsView.ScreenOffToggle.Enabled =
            CanUseImmediateSettings && AndroidControlsAvailable;
        string? phoneName = snapshot.Devices.FirstOrDefault(device => device.IsSelected)?.DisplayName
            ?? snapshot.SelectedDevice?.Model;
        AndroidDeviceDetails? details = snapshot.SelectedDevice;
        _homePage.ShowConnection(snapshot.State, phoneName, _phone.Preferences.Enabled, details?.Transport);
        if (snapshot.IsReady)
        {
            SetControlText(_phoneDetails, details is null ? "设备已就绪"
                : _phone.Preferences.Enabled ? details.Model : $"ID {details.Model}  ·  Android {details.AndroidVersion}  ·  {FormatDisplaySize(details)}");
        }

        _updatingDeviceList = true;
        try
        {
            ConnectionManagementSnapshot management = _phone.ManagementSnapshot;
            if (!_changingConnectionMethod)
            {
                _updatingConnectionMethod = true;
                try { _wirelessView.SelectMethod((WirelessPairingMethod)(int)management.Method); }
                finally { _updatingConnectionMethod = false; }
            }
            _wirelessView.SetDevices(management.Devices);
            if (_wirelessView.DeviceManagerHost.Visible && management.Devices.FirstOrDefault(device => device.DeviceKey == _wirelessView.DeviceManager.DeviceKey) is { } managed)
            { _wirelessView.DeviceManager.SetDevice(managed, management.Method != PhoneConnectionMethod.Usb, !managed.IsAvailable); }
            UpdatePhoneOverlayButton();
            RefreshResolutionSelector();
            UpdateQualityStatus();
        }
        finally
        {
            _updatingDeviceList = false;
        }
    }

    private async void OnRefreshClicked(object? sender, EventArgs eventArgs)
    {
        if (_wirelessOperation is not null && !_qrWaiting) { return; }
        await RunUiOperationAsync(
            "正在重新扫描手机…",
            cancellationToken => _phone.RefreshAsync(cancellationToken).AsTask()).ConfigureAwait(true);
        TryStartAutomaticQr();
    }

    private void OnDeviceListKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.KeyCode != Keys.Enter) { return; }
        args.SuppressKeyPress = true;
        OnDeviceSelected(sender, EventArgs.Empty);
    }

    private async void OnDeviceSelected(object? sender, EventArgs eventArgs)
    {
        if (eventArgs is MouseEventArgs mouse && (mouse.Button != MouseButtons.Left || sender is not ConnectionDeviceList hitList || !Views.WirelessConnectionView.ShouldOpenDevice(hitList, mouse.Location))) { return; }
        if (_updatingDeviceList || _wirelessView.UpdatingDevices || !CanSelectPhoneDevice || _openingDeviceManager ||
            _wirelessView.DeviceManagerHost.Visible || sender is not ListBox list || list.SelectedItem is not ConnectionDeviceListEntry item)
        {
            return;
        }
        _openingDeviceManager = true;
        try
        {
            if (_qrWaiting && _wirelessOperation is not null)
            {
                _qrPausedForDevice = true;
                await _wirelessOperation.CancelAsync();
                if (_wirelessCompletion is { } completion) { await completion.Task; }
            }
            if (IsDisposed || Disposing || !_wirelessView.Visible || !CanSelectPhoneDevice) { return; }
            ManagedAndroidDevice current = _phone.ManagementSnapshot.Devices
                .FirstOrDefault(device => device.DeviceKey == item.Device.DeviceKey) ?? item.Device;
            _wirelessView.ShowDeviceManager(current, ReferenceEquals(list, _historyDeviceList));
        }
        catch (Exception) { if (!IsDisposed && !Disposing) { _operationStatus.Text = "设备名称未保存，请重试"; } }
        finally { _openingDeviceManager = false; if (!_wirelessView.DeviceManagerHost.Visible) { _qrPausedForDevice = false; TryStartAutomaticQr(); } }
    }

    private async void OnPhoneOverlayClicked(object? sender, EventArgs eventArgs)
    {
        bool open = !_vrMenu.OpenRequested;
        await RunUiOperationAsync(open ? "正在打开 VR 浮窗…" : "正在关闭 VR 浮窗…", async token =>
        {
            if (!open)
            {
                await _vrMenu.SetOpenAsync(false, token, VrMenuRequestSource.MainWindow);
                ConfigurePhoneAutomation();
                return;
            }
            if (!await _displaySelection.SelectVrAsync(_vrMenu, CloseDesktopPhoneAsync, ConfigurePhoneAutomation, token)) { return; }
            _mediaSession.RequestAutomaticStart();
            if (_phone.Snapshot.IsReady && !_settingsApplication.AutomaticVideoAllowed)
            {
                // Explicit user opening retains the existing parameter-recovery
                // acknowledgement; background phone connections never bypass it.
                await StartPhoneOverlayAsync(_phone.Snapshot.SelectedDevice?.DeviceKey, token);
            }
            if (_settings.Snapshot.Value.MinimizeAfterOverlayOpened && !_closeConfirmation.Visible)
            { MinimizeToTray(); }
        });
    }

    private async void OnSteamVrBindingsClicked(object? sender, EventArgs eventArgs)
    {
        await RunUiOperationAsync("即将在桌面打开 SteamVR 硬件绑定设置。", async token =>
        {
            OpenVrBindingResult result = await _phoneOverlay.OpenBindingUiAsync(token).ConfigureAwait(true);
            _operationStatus.Text = result.Succeeded
                ? "已请求打开本软件的 SteamVR 手柄绑定选择页面。"
                : UserFacingErrorMessages.FromReason(result.ReasonCode, result.Message);
            _operationStatus.ForeColor = result.Succeeded ? UiPalette.Success : UiPalette.Danger;
        }, resultTarget: _settingsView.HardwareBindingsStatus).ConfigureAwait(true);
    }

    private async void OnSaveControllerKeys(object? sender, EventArgs args)
    {
        if (_operationInProgress) { return; }
        await RunUiOperationAsync("正在保存按键…", async token =>
        {
            await _settings.SaveControllerKeysAsync(_bindingGuideView.KeyEditor.Draft, token);
            _operationStatus.Text = "按键已保存";
            _operationStatus.ForeColor = UiPalette.Success;
        }, resultTarget: _bindingGuideView.OperationStatus).ConfigureAwait(true);
    }

    private async void OnRestoreFunctionBindingsClicked(object? sender, EventArgs eventArgs)
    {
        if (_operationInProgress) { return; }
        await RunUiOperationAsync("正在恢复默认按键…", async token =>
        {
            await _settings.SaveControllerKeysAsync(VRPhoneScreenOverlay.Contracts.ControllerKeyMap.Default, token);
            _bindingGuideView.KeyEditor.LoadMap(_settings.Snapshot.Value.ControllerKeys);
            _operationStatus.Text = "默认按键已恢复";
            _operationStatus.ForeColor = UiPalette.Success;
        }, resultTarget: _bindingGuideView.OperationStatus).ConfigureAwait(true);
    }

    private async void OnRestoreHardwareBindingsClicked(object? sender, EventArgs eventArgs)
    {
        if (_operationInProgress) { return; }
        await RunUiOperationAsync("正在恢复默认硬件绑定…", async token =>
        {
            _bindingGuideView.ControllerSelector.TryGetSelectedValue(out string selected);
            await _bindingSynchronization.RestoreDefaultsAsync(_detectedController, selected, token);
            bool pending = _bindingSynchronization.Snapshot.ReasonCode == "BINDING_DEFAULTS_PENDING";
            _operationStatus.Text = pending ? "等待 SteamVR 就绪后恢复默认硬件绑定" : "默认硬件绑定已恢复";
            _operationStatus.ForeColor = pending ? UiPalette.TextSecondary : UiPalette.Success;
        }, resultTarget: _settingsView.HardwareBindingsStatus).ConfigureAwait(true);
    }

    private void OnSettingChoiceChanged(object? sender, EventArgs eventArgs)
    {
        if (_updatingSettingsControls ||
            !_resolutionSelector.TryGetSelectedValue(out VideoResolutionProfile resolution) ||
            !_bitrateSelector.TryGetSelectedValue(out int bitrate) ||
            !_frameRateSelector.TryGetSelectedValue(out int frameRate))
        {
            return;
        }

        _pendingSettings = _pendingSettings with
        {
            VideoResolutionPercent = resolution.Percent,
            VideoBitrateMbps = bitrate,
            VideoMaximumFramesPerSecond = frameRate,
            ClassicPhoneShell = _videoView.ShellSelector.TryGetSelectedValue(out bool classic) && classic,
            UseDx12 = _videoView.Backend.TryGetSelectedValue(out int backend) && backend == 1,
            VideoUploadMode = _uploadModeSelector.SelectedIndex switch { 1 => "staging", 2 => "direct", _ => "auto" },
        };
        _settingsDirty = HasPendingApplyChanges(
            _pendingSettings,
            _settings.Snapshot.Value);
        UpdateQualityStatus();
        UpdateSettingsActionButtons();
    }

    private async void OnImmediateLockScreenSettingChanged(
        object? sender,
        EventArgs eventArgs)
    {
        if (_updatingSettingsControls || _immediateSettingsInProgress)
        {
            return;
        }

        bool keepAwakeWhileGrabbed = _keepAwakeWhileGrabbedToggle.Checked;
        bool vrUnlockKeypadEnabled = _vrUnlockKeypadToggle.Checked;
        await RunUiOperationAsync(
            "正在保存即时设置…",
            async cancellationToken =>
            {
                AppSettings previous = _settings.Snapshot.Value;
                AppSettings candidate = previous with
                {
                    KeepAwakeWhileGrabbed = keepAwakeWhileGrabbed,
                    VrUnlockKeypadEnabled = vrUnlockKeypadEnabled,
                };
                _phoneOverlay.ConfigureLockScreenFeatures(
                    keepAwakeWhileGrabbed,
                    vrUnlockKeypadEnabled);
                try
                {
                    if (candidate != previous)
                    {
                        await _settings.SaveNonMotionAsync(candidate, cancellationToken);
                    }

                    _operationStatus.Text = string.Empty;
                    _operationStatus.ForeColor = UiPalette.Success;
                }
                catch
                {
                    _phoneOverlay.ConfigureLockScreenFeatures(
                        previous.KeepAwakeWhileGrabbed,
                        previous.VrUnlockKeypadEnabled);
                    _pendingSettings = _pendingSettings with
                    {
                        KeepAwakeWhileGrabbed = previous.KeepAwakeWhileGrabbed,
                        VrUnlockKeypadEnabled = previous.VrUnlockKeypadEnabled,
                    };
                    RefreshSettingsControls();
                    throw;
                }
            },
            immediateControlsOnly: true, resultTarget: _settingsView.Status).ConfigureAwait(true);
    }

    private async void OnBindingGuideRequested(object? sender, EventArgs eventArgs)
    {
        int revision = ++_bindingGuideRevision;
        try
        {
            if (!_bindingGuideView.ControllerSelector.TryGetSelectedValue(out string controller)) { return; }
            _bindingSynchronization.RequestRetry();
            _bindingGuideView.BeginGuideRead();
            ControllerBindingGuide guide = await ControllerBindingGuideService.ReadAsync(controller, _formLifetime.Token);
            if (!IsDisposed && !Disposing && revision == _bindingGuideRevision)
            {
                _bindingGuideView.SetGuide(DescribeSelectedGuide(guide, controller));
            }
        }
        catch (OperationCanceledException) when (_formLifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing && revision == _bindingGuideRevision)
            {
                _bindingGuideView.FailGuideRead();
            }
        }
    }

    private void OnVrMenuStateChanged(object? sender, EventArgs args)
    {
        if (_notifications.Dispatch(nameof(OnVrMenuStateChanged), () => OnVrMenuStateChanged(sender, args))) { return; }
        if (IsDisposed || Disposing) { return; }
        ConfigurePhoneAutomation();
        if (_vrMenu.OpenRequested && _vrMenu.RuntimeReady) { _mediaSession.RequestAutomaticStart(); }
        UpdatePhoneOverlayButton();
    }

    private void ConfigurePhoneAutomation()
    {
        AppSettings settings = _settings.Snapshot.Value;
        _vrMenu.ConfigureAutoOpen(!_displaySelection.DesktopOverride && settings.AutoOpenPhoneOverlay);
        _mediaSession.ConfigureAutoStart(!_displaySelection.DesktopOverride && _vrMenu.OpenRequested && _settingsApplication.AutomaticVideoAllowed, BuildVideoOptions(settings));
    }

    private async void OnAutomationSettingChanged(object? sender, EventArgs eventArgs)
    {
        if (_updatingSettingsControls || _immediateSettingsInProgress || _operationInProgress) { return; }
        AppSettings previous = _settings.Snapshot.Value;
        AppSettings candidate = previous with
        {
            AutoOpenPhoneOverlay = _settingsView.AutoOpenToggle.Checked,
            AutoTurnOffPhoneScreen = _settingsView.ScreenOffToggle.Checked,
            LaunchWithSteamVr = _settingsView.SteamVrToggle.Checked,
            MinimizeAfterOverlayOpened = _settingsView.MinimizeToggle.Checked,
            PicoMicrophoneKeeperEnabled = _settingsView.PicoToggle.Checked,
        };
        await RunUiOperationAsync("正在保存设置…", async cancellationToken =>
        {
            try
            {
                await _settings.SaveNonMotionAsync(candidate, cancellationToken);
                if (candidate.LaunchWithSteamVr != previous.LaunchWithSteamVr)
                { await _startupService.RefreshAsync(cancellationToken); }
                SteamVrStartupStatus startup = _startupService.Snapshot;
                _operationStatus.Text = SteamVrStartupPresentation.Read(startup).Text;
                _operationStatus.ForeColor = startup.Pending || !startup.PreferenceKnown ? UiPalette.Warning : UiPalette.Success;
            }
            catch
            {
                _pendingSettings = _pendingSettings with
                {
                    AutoOpenPhoneOverlay = previous.AutoOpenPhoneOverlay,
                    AutoTurnOffPhoneScreen = previous.AutoTurnOffPhoneScreen,
                    LaunchWithSteamVr = previous.LaunchWithSteamVr,
                    MinimizeAfterOverlayOpened = previous.MinimizeAfterOverlayOpened,
                    PicoMicrophoneKeeperEnabled = previous.PicoMicrophoneKeeperEnabled,
                };
                RefreshSettingsControls();
                _settingsView.Status.Text = "设置未能保存，请稍后重试";
                _settingsView.Status.ForeColor = UiPalette.Danger;
                throw;
            }
        }, immediateControlsOnly: true, resultTarget: _settingsView.Status).ConfigureAwait(true);
    }

    private async void OnApplySettingsClicked(object? sender, EventArgs eventArgs)
    {
        await RunUiOperationAsync(
            "正在应用设置…",
            ApplyPendingSettingsAsync, resultTarget: _videoOperationStatus).ConfigureAwait(true);
    }

    private void OnDiscardSettingsClicked(object? sender, EventArgs eventArgs)
    {
        _pendingSettings = _settings.Snapshot.Value;
        _settingsDirty = false;
        RefreshSettingsControls();
        _operationStatus.Text = "已取消本次修改";
        _operationStatus.ForeColor = UiPalette.TextSecondary;
        _videoOperationStatus.Text = _operationStatus.Text;
        _videoOperationStatus.ForeColor = UiPalette.TextSecondary;
    }

    private Task ApplyPendingSettingsAsync(CancellationToken cancellationToken) =>
        ApplySettingsAsync(AppSettingsPolicy.Normalize(_pendingSettings), cancellationToken);

    private async Task ApplySettingsAsync(AppSettings candidate, CancellationToken cancellationToken)
    {
        AppSettings previous = _settings.Snapshot.Value;
        if (candidate == previous)
        {
            _settingsDirty = false;
            UpdateSettingsActionButtons();
            return;
        }

        SettingsApplicationResult result = await _settingsApplication.ApplyAsync(candidate, cancellationToken);
        _operationStatus.Text = result.ScreenRestarted
            ? "画面设置已应用"
            : result.VideoChanged ? "画面设置已保存"
            : "设置已应用";
        _pendingSettings = _settings.Snapshot.Value;
        _settingsDirty = false;
        _operationStatus.ForeColor = UiPalette.Success;
    }

    private void OnPlayspaceDragChanged(object? sender, EventArgs eventArgs)
    {
        if (_updatingSettingsControls)
        {
            return;
        }

        bool enabled = _playspaceDragToggle.Checked;
        try
        {
            _playspaceDrag.SetEnabled(enabled);
            _operationStatus.Text = enabled
                ? "空间拖拽已立即开启（本次运行有效）"
                : "空间拖拽已立即关闭并恢复空间（本次运行有效）";
            _operationStatus.ForeColor = UiPalette.Success;
        }
        catch (InvalidOperationException)
        {
            _operationStatus.Text = "空间拖拽开关切换失败，请重启程序后重试";
            _operationStatus.ForeColor = UiPalette.Danger;
        }
    }

    private async void OnReloadLocalBindingRequested(object? sender, EventArgs eventArgs)
    {
        string? deviceKey = _phone.Snapshot.SelectedDevice?.DeviceKey;
        _bindingRecoveryInProgress = true;
        try
        {
            await RunUiOperationAsync(
                "正在重新加载手柄绑定…",
                async cancellationToken =>
                {
                    await _mediaSession.RestartScreenAsync(
                        deviceKey,
                        BuildVideoOptions(_settings.Snapshot.Value),
                        _ => ReloadLocalBindingAsync(),
                        cancellationToken);
                    _operationStatus.Text = "绑定已重新加载，浮窗已重新打开";
                    _operationStatus.ForeColor = UiPalette.Success;
                }, resultTarget: _bindingGuideView.OperationStatus).ConfigureAwait(true);
        }
        finally
        {
            _bindingRecoveryInProgress = false;
            if (!IsDisposed && !Disposing)
            {
                UpdateSteamVrBindingNotice(_phoneOverlay.Snapshot);
            }
        }
    }

    private async Task StartPhoneOverlayAsync(
        string? deviceKey,
        CancellationToken cancellationToken)
    {
        if (!_mediaSession.CanStart(deviceKey))
        {
            UpdatePhoneOverlayButton();
            throw new PhoneOverlayServiceException(PhoneReasonCodes.MediaStartNotReady,
                "请等待 ADB、已授权手机和 SteamVR 全部就绪后再打开浮窗");
        }
        if (_phoneOverlay.HasSavedBindingChanged() &&
            !await _bindingSynchronization.SynchronizeNowAsync(cancellationToken).ConfigureAwait(true))
        {
            await ReloadLocalBindingAsync();
        }

        await _settingsApplication.PrepareManualVideoStartAsync(cancellationToken);
        await _mediaSession.StartAsync(
            deviceKey,
            BuildVideoOptions(_settings.Snapshot.Value),
            cancellationToken);
    }

    private ValueTask ReloadLocalBindingAsync()
        => _bindingSynchronization.PrepareClosedSessionAsync(ReloadLocalBindingCoreAsync, _formLifetime.Token);

    private ValueTask ReloadLocalBindingCoreAsync()
    {
        _playspaceDrag.StopService();
        OpenVrBindingResult result;
        try
        {
            result = _phoneOverlay.ReloadLocalBinding();
        }
        finally
        {
            _playspaceDrag.Start();
        }

        if (!result.Succeeded)
        {
            throw new SettingsApplyException(result.ReasonCode, result.Message);
        }

        return ValueTask.CompletedTask;
    }

    private void OnPhoneAudioStateChanged(object? sender, PhoneAudioChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnPhoneAudioStateChanged), () => OnPhoneAudioStateChanged(sender, eventArgs))) { return; }

        RenderAudioStatus(_desktopWindow?.Audio ?? eventArgs.Snapshot);
    }

    private void RenderAudioStatus(PhoneAudioSnapshot audio)
    {
        SetControlText(_audioStatus, audio.ReasonCode == "AUDIO_PHONE_PLAYBACK" ? "手机播放" : AudioStateName(audio.State));
        SetControlForeColor(
            _audioStatus,
            audio.State == PhoneAudioState.Playing
                ? UiPalette.Success
                : audio.State == PhoneAudioState.Faulted
                    ? UiPalette.Danger
                : audio.State == PhoneAudioState.Degraded
                    ? UiPalette.Warning
                    : UiPalette.TextSecondary);
    }

    private void OnPhoneControlStateChanged(
        object? sender,
        PhoneControlChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnPhoneControlStateChanged), () => OnPhoneControlStateChanged(sender, eventArgs))) { return; }

        if (eventArgs.Snapshot.ReasonCode == "SCREEN_GUARD_SAVE_FAILED")
        {
            _operationStatus.Text = UserFacingErrorMessages.FromReason(eventArgs.Snapshot.ReasonCode, eventArgs.Snapshot.Message);
            _operationStatus.ForeColor = UiPalette.Danger;
        }

        bool permissionRefused = eventArgs.Snapshot.InputPermissionDenied;
        if (_desktopWindow != null) { UpdateDesktopDashboard(); return; }
        _controlStatus.Cursor = permissionRefused ? Cursors.Hand : Cursors.Default;
        if (!permissionRefused) { Controls.OfType<MainShellView>().FirstOrDefault()?.HideContextHelp(_controlStatus); }
        SetControlText(_controlStatus, permissionRefused ? "权限受限 ?" : ControlStateName(eventArgs.Snapshot.State));
        SetControlForeColor(
            _controlStatus,
            permissionRefused ? UiPalette.Warning : eventArgs.Snapshot.State == PhoneControlState.Ready
                ? UiPalette.Success
                : eventArgs.Snapshot.State == PhoneControlState.Faulted
                    ? UiPalette.Danger
                    : UiPalette.TextSecondary);
    }

    private bool ShowPlaybackWarning(PhoneMediaSessionSnapshot media)
    {
        if (media.ReasonCode is not (PhoneReasonCodes.MediaResumeAudioUnavailable or PhoneReasonCodes.MediaDeferredResumeFailed)) { return false; }
        SetControlText(_operationStatus, media.Message);
        SetControlForeColor(_operationStatus, UiPalette.Warning);
        return true;
    }

    private void OnPhoneMediaSessionStateChanged(
        object? sender,
        PhoneMediaSessionChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnPhoneMediaSessionStateChanged), () => OnPhoneMediaSessionStateChanged(sender, eventArgs))) { return; }

        if (ShowPlaybackWarning(eventArgs.Snapshot)) { return; }

        if (eventArgs.Snapshot.State is PhoneMediaSessionState.Starting or PhoneMediaSessionState.WaitingForDevice or
            PhoneMediaSessionState.PausingForScreenRestart or
            PhoneMediaSessionState.ScreenRestartPaused or
            PhoneMediaSessionState.ResumingAfterScreenRestart)
        {
            SetControlText(_operationStatus, UserFacingErrorMessages.FromReason(eventArgs.Snapshot.ReasonCode, eventArgs.Snapshot.Message));
            SetControlForeColor(_operationStatus, UiPalette.Info);
            if (_bindingRecoveryInProgress)
            {
                _steamVrBindingNotice.UpdateNotice(
                    OpenVrBindingHealthState.Loading,
                    true,
                    eventArgs.Snapshot.Message);
            }
        }
    }

    private void OnPlayspaceDragStateChanged(
        object? sender,
        OpenVrPlayspaceDragChangedEventArgs eventArgs)
    {
        if (_notifications.Dispatch(nameof(OnPlayspaceDragStateChanged), () => OnPlayspaceDragStateChanged(sender, eventArgs))) { return; }
        try
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            OpenVrPlayspaceDragSnapshot current = _playspaceDrag.Snapshot;
            if (current.State == OpenVrPlayspaceDragState.Ready && _startupSteamVrWarning is not null)
            {
                _startupSteamVrWarning = null;
                UpdateSteamVrBindingNotice(_phoneOverlay.Snapshot);
            }
            bool previousUpdateState = _updatingSettingsControls;
            _updatingSettingsControls = true;
            _playspaceDragToggle.Checked = current.Enabled;

            SetControlText(
                _playspaceDragToggle,
                current.Enabled ? "开启" : "关闭");
            _playspaceDragToggle.BackColor = current.Enabled
                ? UiPalette.ToggleOn
                : UiPalette.ToggleOff;
            SetControlText(
                _playspaceStatus,
                current.Enabled
                    ? current.State == OpenVrPlayspaceDragState.Ready
                        ? current.FlingEnabled ? "弹射模式" : "普通拖拽"
                        : "启用中"
                    : "已关闭");
            SetControlForeColor(
                _playspaceStatus,
                current.Enabled ? UiPalette.Success : UiPalette.TextSecondary);
            _inertiaToggle.Checked = current.FlingEnabled;
            _inertiaToggle.Text = current.FlingEnabled ? "开启" : "关闭";
            UpdatePlayspaceCoordinates(current);
            _updatingSettingsControls = previousUpdateState;
            SyncMotionRuntime(current);
            UpdateOverlayDashboard(_phoneOverlay.Snapshot);
            UpdatePhoneOverlayButton();
            UpdateQualityStatus();
            if (current.Enabled && current.State == OpenVrPlayspaceDragState.Faulted)
            {
                SetControlText(
                    _playspaceStatus,
                    "暂不可用");
                SetControlForeColor(_playspaceStatus, UiPalette.Danger);
            }
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing) { _motionView.Status.Text = "移动设置未能保存，请重试"; }
        }
    }

    private async void OnPhoneOverlayStateChanged(object? sender, PhoneOverlayChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnPhoneOverlayStateChanged), () => OnPhoneOverlayStateChanged(sender, eventArgs))) { return; }

        UpdatePhoneOverlayButton();
        UpdateSteamVrBindingNotice(eventArgs.Snapshot);
        UpdateOverlayDashboard(eventArgs.Snapshot);
        if (eventArgs.Snapshot.Width > 0 && eventArgs.Snapshot.Height > 0 &&
            _resolutionSelector.TryGetSelectedValue(
                out VideoResolutionProfile selectedResolution) &&
            (selectedResolution.ExpectedWidth > selectedResolution.ExpectedHeight) !=
                (eventArgs.Snapshot.Width > eventArgs.Snapshot.Height))
        {
            RefreshResolutionSelector();
        }

        UpdateQualityStatus();
        if (eventArgs.Snapshot.State is PhoneOverlayState.Running or PhoneOverlayState.Faulted &&
            !(eventArgs.Snapshot.State == PhoneOverlayState.Running && ShowPlaybackWarning(_mediaSession.Snapshot)))
        {
            SetControlText(_operationStatus, FormatPhoneOverlayStatus(eventArgs.Snapshot));
            SetControlForeColor(
                _operationStatus,
                eventArgs.Snapshot.State == PhoneOverlayState.Running
                    ? UiPalette.Success
                    : UiPalette.Danger);
        }

        // Android VR control is owned by the media session, including retry and teardown.
        if (_phone.Snapshot.SelectedDevice?.IsHarmony != true) { return; }
        if (eventArgs.Snapshot.State == PhoneOverlayState.Running)
        {
            if ((_phoneControl.Snapshot.State is PhoneControlState.Stopped or PhoneControlState.Faulted) &&
                DateTimeOffset.UtcNow >= _nextPhoneControlStartAt)
            {
                _nextPhoneControlStartAt = DateTimeOffset.UtcNow.AddSeconds(3);
                await StartPhoneControlAsync().ConfigureAwait(true);
            }
        }
        else if ((eventArgs.Snapshot.State is PhoneOverlayState.Stopped or PhoneOverlayState.Faulted) &&
            _phoneControl.Snapshot.State is PhoneControlState.Starting or PhoneControlState.Ready)
        {
            try
            {
                await _phoneControl.StopAsync(_formLifetime.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (_formLifetime.IsCancellationRequested)
            {
            }

            _nextPhoneControlStartAt = DateTimeOffset.MinValue;
        }
    }

    private async Task StartPhoneControlAsync()
    {
        try
        {
            await _phoneControl.StartAsync(
                _phone.Snapshot.SelectedDevice?.DeviceKey,
                _formLifetime.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_formLifetime.IsCancellationRequested)
        {
        }
        catch (PhoneControlServiceException exception)
        {
            _operationStatus.Text = UserFacingErrorMessages.FromReason(exception.ReasonCode, exception.Message);
            _operationStatus.ForeColor = UiPalette.Danger;
        }
    }

    private AndroidVideoOptions BuildVideoOptions(AppSettings settings) =>
        PhoneVideoOptionsFactory.Create(settings, _phone.Snapshot.SelectedDevice, _phoneOverlay.Snapshot);

    private (int Width, int Height) GetNativeDisplayDimensions() =>
        PhoneVideoOptionsFactory.GetNativeDisplayDimensions(_phone.Snapshot.SelectedDevice, _phoneOverlay.Snapshot);

    private void OnSettingsChanged(object? sender, AppSettingsChangedEventArgs eventArgs)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (_notifications.Dispatch(nameof(OnSettingsChanged), () => OnSettingsChanged(sender, eventArgs))) { return; }

        AppSettings persisted = eventArgs.Snapshot.Value;
        AppSettings previous = _lastPersistedSettings;
        MotionPreferences motion = MotionPreferences.From(persisted);
        _lastPersistedSettings = persisted;
        if (!_motionWriter.HasPending && motion != _motionRuntime) { ApplyMotionRuntime(motion); }
        if (motion.Apply(previous) == persisted)
        {
            _pendingSettings = motion.Apply(_pendingSettings);
            RefreshMotionSettings();
            return;
        }
        _pendingSettings = _settingsDirty ? SettingsDraftMerge.Merge(_pendingSettings, previous, persisted) : persisted;
        _settingsDirty = HasPendingApplyChanges(_pendingSettings, persisted);
        _phoneOverlay.ConfigureLockScreenFeatures(
            persisted.KeepAwakeWhileGrabbed,
            persisted.VrUnlockKeypadEnabled);
        ConfigurePhoneAutomation();
        RefreshSettingsControls();
    }

    private void RefreshSettingsControls()
    {
        bool previousUpdateState = _updatingSettingsControls;
        _updatingSettingsControls = true;
        try
        {
            RefreshMotionSettings();
            AppSettings settings = _pendingSettings;
            _settingsView.AutoOpenToggle.Checked = settings.AutoOpenPhoneOverlay;
            _settingsView.ScreenOffToggle.Checked = settings.AutoTurnOffPhoneScreen;
            _settingsView.SteamVrToggle.Checked = settings.LaunchWithSteamVr;
            _settingsView.MinimizeToggle.Checked = settings.MinimizeAfterOverlayOpened;
            _settingsView.PicoToggle.Checked = settings.PicoMicrophoneKeeperEnabled;
            foreach (ModernToggle toggle in new[] { _settingsView.AutoOpenToggle, _settingsView.ScreenOffToggle, _settingsView.SteamVrToggle, _settingsView.MinimizeToggle, _settingsView.PicoToggle })
            {
                toggle.Text = toggle.Checked ? "开启" : "关闭";
            }
            _ = _bitrateSelector.SelectValue(settings.VideoBitrateMbps);
            _ = _frameRateSelector.SelectValue(settings.VideoMaximumFramesPerSecond);
            _ = _videoView.ShellSelector.SelectValue(settings.ClassicPhoneShell);
            _ = _videoView.Backend.SelectValue(settings.UseDx12 ? 1 : 0);
            RefreshAudioChoices();
            _uploadModeSelector.SelectedIndex = settings.VideoUploadMode switch { "staging" => 1, "direct" => 2, _ => 0 };
            _keepAwakeWhileGrabbedToggle.Checked = settings.KeepAwakeWhileGrabbed;
            _keepAwakeWhileGrabbedToggle.Text = settings.KeepAwakeWhileGrabbed
                ? "开启"
                : "关闭";
            _vrUnlockKeypadToggle.Checked = settings.VrUnlockKeypadEnabled;
            _vrUnlockKeypadToggle.Text = settings.VrUnlockKeypadEnabled
                ? "开启"
                : "关闭";
            _playspaceDragToggle.Checked = _playspaceDrag.Snapshot.Enabled;
            _playspaceDragToggle.Text = _playspaceDragToggle.Checked ? "开启" : "关闭";
            _playspaceDragToggle.BackColor = _playspaceDragToggle.Checked
                ? UiPalette.ToggleOn
                : UiPalette.ToggleOff;
            RefreshResolutionSelector();
            UpdateQualityStatus();
            UpdateSettingsActionButtons();
        }
        finally
        {
            _updatingSettingsControls = previousUpdateState;
        }
    }

    private void RefreshResolutionSelector()
    {
        bool previousUpdateState = _updatingSettingsControls;
        _updatingSettingsControls = true;
        try
        {
            (int width, int height) = GetNativeDisplayDimensions();
            bool android = AndroidControlsAvailable;
            _videoView.SetResolutionChoices(android, width, height, _pendingSettings.VideoResolutionPercent);
            _resolutionSelector.Enabled = android && SettingsControlPolicy.CanUseResolutionSelector(_operationInProgress, width, height);
        }
        finally
        {
            _updatingSettingsControls = previousUpdateState;
        }
    }

    private void UpdateQualityStatus()
    {
        PhoneOverlaySnapshot overlay = _phoneOverlay.Snapshot;
        AppSettings saved = _settings.Snapshot.Value;
        bool restart = _pendingSettings.VideoResolutionPercent != saved.VideoResolutionPercent ||
            _pendingSettings.VideoBitrateMbps != saved.VideoBitrateMbps ||
            _pendingSettings.VideoMaximumFramesPerSecond != saved.VideoMaximumFramesPerSecond ||
            _pendingSettings.ClassicPhoneShell != saved.ClassicPhoneShell ||
            _pendingSettings.VideoUploadMode != saved.VideoUploadMode || _pendingSettings.UseDx12 != saved.UseDx12;
        SetControlText(_applySettingsButton, restart && overlay.State is PhoneOverlayState.Running or PhoneOverlayState.Starting
            ? "应用并重启画面" : "应用");
        SetControlText(_qualityStatus, _settingsDirty ? "有未应用的更改" :
            overlay is { State: PhoneOverlayState.Running, SubmissionBackend: { } backend }
                ? overlay.BackendFallbackReason is null ? $"当前视频输出：{backend}" : "DX12 不可用，当前使用 DX11" : string.Empty);
    }

    private void UpdateSettingsActionButtons()
    {
        bool enabled = SettingsControlPolicy.CanUsePendingSettingsActions(
            _operationInProgress,
            _immediateSettingsInProgress,
            _settingsDirty);
        _applySettingsButton.Enabled = enabled;
        _discardSettingsButton.Enabled = enabled;
    }

    private static bool HasPendingApplyChanges(AppSettings pending, AppSettings persisted) =>
        pending.ControllerHand != persisted.ControllerHand ||
        pending.VideoResolutionPercent != persisted.VideoResolutionPercent ||
        pending.VideoBitrateMbps != persisted.VideoBitrateMbps ||
        pending.VideoMaximumFramesPerSecond != persisted.VideoMaximumFramesPerSecond ||
        pending.ClassicPhoneShell != persisted.ClassicPhoneShell ||
        pending.UseDx12 != persisted.UseDx12 ||
        pending.VideoUploadMode != persisted.VideoUploadMode ||
        pending.UpdateChannel != persisted.UpdateChannel;

    private static void SetControlText(Control control, string text)
    {
        if (!string.Equals(control.Text, text, StringComparison.Ordinal))
        {
            control.Text = text;
        }
    }

    private static void SetControlForeColor(Control control, Color color)
    {
        if (control.ForeColor != color)
        {
            control.ForeColor = color;
        }
    }

    private async Task RunUiOperationAsync(
        string progressMessage,
        Func<CancellationToken, Task> operation,
        bool immediateControlsOnly = false,
        Label? resultTarget = null)
    {
        if (_uiOperations.IsClosing || IsDisposed || Disposing) { return; }
        using UiOperationLifetime.Lease? lease = _uiOperations.TryEnter(_formLifetime.Token);
        if (lease is null) { return; }
        if (immediateControlsOnly)
        {
            SetImmediateSettingControls(enabled: false);
        }
        else
        {
            SetOperationControls(enabled: false);
        }

        _operationStatus.Text = progressMessage;
        _operationStatus.ForeColor = UiPalette.Info;
        if (resultTarget is not null)
        {
            resultTarget.Text = progressMessage;
            resultTarget.ForeColor = UiPalette.Info;
        }
        try
        {
            await operation(lease.Token);
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (_operationStatus.Text == progressMessage)
            {
                _operationStatus.Text = "操作完成";
                _operationStatus.ForeColor = UiPalette.Success;
            }
        }
        catch (OperationCanceledException)
        {
            if (_formLifetime.IsCancellationRequested && (IsDisposed || Disposing)) { return; }
            _operationStatus.Text = "操作已取消";
        }
        catch (Exception exception)
        {
            _operationStatus.Text = UserFacingErrorMessages.FromMainFormOperation(exception);
            _operationStatus.ForeColor = UiPalette.Danger;
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                if (resultTarget is not null)
                {
                    resultTarget.Text = _operationStatus.Text;
                    resultTarget.ForeColor = _operationStatus.ForeColor;
                }
                if (immediateControlsOnly)
                {
                    SetImmediateSettingControls(enabled: true);
                }
                else
                {
                    SetOperationControls(enabled: true);
                }

                UpdateQualityStatus();
            }
        }
    }

    private void SetOperationControls(bool enabled)
    {
        _operationInProgress = !enabled;
        _bindingGuideView.RestoreBindingsButton.Enabled = enabled;
        _settingsView.RestoreHardwareBindingsButton.Enabled = enabled;
        _bindingGuideView.SaveKeysButton.Enabled = enabled;
        _bindingGuideView.KeyEditor.Enabled = enabled;
        _bindingGuideView.RefreshButton.Enabled = enabled;
        _bindingGuideView.ControllerSelector.Enabled = enabled;
        _wirelessView.SetManagementBusy(!enabled);
        _refreshButton.Enabled = enabled && (_wirelessOperation is null || _qrWaiting);
        UpdatePhoneOverlayButton();
        _steamVrBindingNotice.Enabled = enabled;
        (int width, int height) = GetNativeDisplayDimensions();
        _resolutionSelector.Enabled = AndroidControlsAvailable && SettingsControlPolicy.CanUseResolutionSelector(
            _operationInProgress,
            width,
            height);
        _bitrateSelector.Enabled = enabled && AndroidControlsAvailable;
        _frameRateSelector.Enabled = enabled && AndroidControlsAvailable;
        _videoView.Backend.Enabled = enabled;
        _videoView.ShellSelector.Enabled = enabled;
        _uploadModeSelector.Enabled = enabled;
        UpdateDiagnosticUploadButton();
        UpdateImmediateSettingControls();
    }

    private bool CanUseImmediateSettings => SettingsControlPolicy.CanUseImmediateSettings(_operationInProgress, _immediateSettingsInProgress);

    private bool AndroidControlsAvailable => !_phone.Preferences.Enabled;

    private void SetImmediateSettingControls(bool enabled)
    {
        _immediateSettingsInProgress = !enabled;
        UpdateImmediateSettingControls();
    }

    private void UpdateImmediateSettingControls()
    {
        bool enabled = CanUseImmediateSettings;
        RefreshAudioChoices();
        _motionView.Strength.Enabled = enabled;
        _motionView.Gravity.Enabled = enabled;
        _motionView.Friction.Enabled = enabled;
        _motionView.ResetMode.Enabled = enabled;
        _settingsView.ButtonResetDisabledToggle.Enabled = enabled;
        _settingsView.AutoOpenToggle.Enabled = enabled;
        _settingsView.ScreenOffToggle.Enabled = enabled && AndroidControlsAvailable;
        _settingsView.MinimizeToggle.Enabled = enabled;
        _settingsView.PicoToggle.Enabled = enabled;
        _settingsView.SteamVrToggle.Enabled = enabled;
        _keepAwakeWhileGrabbedToggle.Enabled = enabled && AndroidControlsAvailable;
        _vrUnlockKeypadToggle.Enabled = enabled && AndroidControlsAvailable;
        UpdateSettingsActionButtons();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (WindowsWindowChrome.TryApply(Handle))
        {
            Region? previousDwmRegion = Region;
            Region = null;
            previousDwmRegion?.Dispose();
            return;
        }

        Rectangle bounds = new(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using GraphicsPath path = SurfacePanel.CreateRoundedRectangle(bounds, 14);
        Region? previousRegion = Region;
        Region = new Region(path);
        previousRegion?.Dispose();
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs eventArgs)
    {
        _formLifetime.Cancel();
        _bindingSynchronization.Changed -= OnBindingSynchronizationChanged;
        _phone.StateChanged -= OnPhoneStateChanged;
        _phoneOverlay.StateChanged -= OnPhoneOverlayStateChanged;
        _phoneAudio.StateChanged -= OnPhoneAudioStateChanged;
        _phoneControl.StateChanged -= OnPhoneControlStateChanged;
        _mediaSession.StateChanged -= OnPhoneMediaSessionStateChanged;
        _inertiaToggle.CheckedChanged -= OnMotionParametersChanged;
        _motionView.ParametersChanged -= OnMotionParametersChanged;
        _motionWriter.Saved -= OnMotionSaved;
        _playspaceDrag.StateChanged -= OnPlayspaceDragStateChanged;
        _vrMenu.StateChanged -= OnVrMenuStateChanged;
        _settings.Changed -= OnSettingsChanged;
        _startupService.StateChanged -= OnSteamVrStartupStateChanged;
        _settingsApplication.VideoRecoveryChanged -= OnVideoRecoveryChanged;
        Shown -= OnVideoRecoveryChanged;
        _deviceList.MouseClick -= OnDeviceSelected;
        _deviceList.KeyDown -= OnDeviceListKeyDown;
        _historyDeviceList.MouseClick -= OnDeviceSelected;
        _historyDeviceList.KeyDown -= OnDeviceListKeyDown;
        _refreshButton.Click -= OnRefreshClicked;
        _phoneOverlayButton.Click -= OnPhoneOverlayClicked;
        _steamVrBindingsButton.Click -= OnSteamVrBindingsClicked;
        _settingsView.RestoreHardwareBindingsButton.Click -= OnRestoreHardwareBindingsClicked;
        _checkUpdateButton.Click -= OnCheckUpdateClicked;
        _prepareDiagnosticsButton.Click -= OnPrepareDiagnosticsClicked;
        _aboutPage.OpenDiagnosticLogsButton.Click -= OnOpenDiagnosticLogsClicked;
        _uploadDiagnosticsButton.Click -= OnUploadDiagnosticsClicked;
        _cancelDiagnosticReportButton.Click -= OnCancelDiagnosticReportClicked;
        _diagnosticIssueTypeComboBox.SelectedValueChanged -= OnDiagnosticIssueTypeChanged;
        _keepAwakeWhileGrabbedToggle.CheckedChanged -= OnImmediateLockScreenSettingChanged;
        _vrUnlockKeypadToggle.CheckedChanged -= OnImmediateLockScreenSettingChanged;
        _steamVrBindingNotice.ReloadRequested -= OnReloadLocalBindingRequested;
        _playspaceDragToggle.CheckedChanged -= OnPlayspaceDragChanged;
        _settingsView.ButtonResetDisabledToggle.CheckedChanged -= OnMotionParametersChanged;
        _resolutionSelector.SelectionCommitted -= OnSettingChoiceChanged;
        _bitrateSelector.SelectionCommitted -= OnSettingChoiceChanged;
        _frameRateSelector.SelectionCommitted -= OnSettingChoiceChanged;
        _videoView.Backend.SelectedValueChanged -= OnSettingChoiceChanged;
        _videoView.ShellSelector.SelectedValueChanged -= OnSettingChoiceChanged;
        if (_audioRouting is not null) { _audioRouting.Changed -= OnAudioChoicesChanged; }
        _videoView.Audio.SelectionCommitted -= OnAudioChoice;
        _uploadModeSelector.SelectedValueChanged -= OnSettingChoiceChanged;
        _applySettingsButton.Click -= OnApplySettingsClicked;
        _discardSettingsButton.Click -= OnDiscardSettingsClicked;
        foreach (Control dragSurface in _windowDragSurfaces)
        {
            dragSurface.MouseDown -= OnTitleBarMouseDown;
            dragSurface.MouseMove -= OnTitleBarMouseMove;
            dragSurface.MouseUp -= OnTitleBarMouseUp;
        }

        if (_activeDragSurface is not null)
        {
            _activeDragSurface.Capture = false;
            _activeDragSurface = null;
        }

        _windowDragSurfaces.Clear();
        Icon? windowIcon = _windowIcon;
        _windowIcon = null;
        Icon = null;
        windowIcon?.Dispose();
        FormClosed -= OnFormClosed;
        Shown -= OnControllerDiscoveryShown;
        Shown -= OnSteamVrStartupWarningShown;
        _formLifetime.Dispose();
    }

    private void UpdatePhoneOverlayButton()
    {
        AndroidConnectionSnapshot phone = _phone.Snapshot;
        bool desktopReady = phone.IsReady && _createDesktopSession != null;
        bool vrReady = _vrMenu.RuntimeReady;
        PhoneOverlayButtonPolicy.ApplyDesktop(_desktopButton, desktopReady, vrReady, _operationInProgress || _wirelessView.PlatformChanging);
        _steamVrBindingsButton.Enabled = !_operationInProgress;
        _playspaceDragToggle.Enabled = !_operationInProgress;
        bool canSelect = CanSelectPhoneDevice;
        _deviceList.Enabled = canSelect && _deviceList.Items.Count > 0;
        _historyDeviceList.Enabled = canSelect && _historyDeviceList.Items.Count > 0;
        PhoneOverlayButtonPolicy.ApplyVrMenu(_phoneOverlayButton, _vrMenu.OpenRequested, vrReady, _operationInProgress, phone.IsReady);
    }

    private void UpdateDashboardSnapshots()
    {
        RenderAudioStatus(_desktopWindow?.Audio ?? _phoneAudio.Snapshot);

        PhoneControlSnapshot control = _phoneControl.Snapshot;
        SetControlText(_controlStatus, ControlStateName(control.State));
        SetControlForeColor(
            _controlStatus,
            control.State == PhoneControlState.Ready
                ? UiPalette.Success
                : control.State == PhoneControlState.Faulted
                    ? UiPalette.Danger
                    : UiPalette.TextSecondary);

        OpenVrPlayspaceDragSnapshot playspace = _playspaceDrag.Snapshot;
        SetControlText(_playspaceStatus, playspace.Enabled ? "已启用" : "已关闭");
        SetControlForeColor(
            _playspaceStatus,
            playspace.Enabled ? UiPalette.Success : UiPalette.TextSecondary);
        UpdatePlayspaceCoordinates(playspace);
        UpdateOverlayDashboard(_phoneOverlay.Snapshot);
    }

    private void UpdatePlayspaceCoordinates(OpenVrPlayspaceDragSnapshot snapshot)
    {
        if (snapshot.ReasonCode == OpenVrReasonCodes.PlayspaceHeightResetUnavailable)
        {
            SetControlText(_playspaceStatus, "复位失败");
            SetControlForeColor(_playspaceStatus, UiPalette.Warning);
            SetControlText(_playspaceCoordinates, "地面坐标不可用，请重试");
            return;
        }
        if (snapshot.State is OpenVrPlayspaceDragState.Stopped or
            OpenVrPlayspaceDragState.Faulted)
        {
            SetControlText(_playspaceCoordinates, "X --   Y --   Z --");
            return;
        }

        SetControlText(
            _playspaceCoordinates,
            $"X {snapshot.OffsetX:0.00}  Y {snapshot.OffsetY:0.00}  " +
            $"Z {snapshot.OffsetZ:0.00} m");
    }

    internal static string FrameRateText(double rate, long lastFrameAt)
    {
        long age = Environment.TickCount64 - lastFrameAt;
        if (lastFrameAt > 0 && age >= 3000)
        { return age >= 60000 ? $"{age / 60000} 分前" : $"{age / 1000} 秒前"; }
        return rate > 0 ? $"{rate:F1} FPS" : "--";
    }

    private void UpdateOverlayDashboard(PhoneOverlaySnapshot snapshot)
    {
        string steamVrState = SteamVrStatusPresentation.Text(snapshot, _playspaceDrag.Snapshot.State, _startupSteamVrWarning,
            _startupService.Snapshot is { Attempts: 0, Pending: true });
        SetControlText(_steamVrStatus, steamVrState);
        SetControlForeColor(_steamVrStatus, steamVrState is "已就绪" or "已连接"
            ? UiPalette.Success : steamVrState is "连接异常" or "连接超时" or "组件异常" or "登记异常" ? UiPalette.Danger : UiPalette.TextSecondary);

        if (_desktopWindow is not null) { UpdateDesktopDashboard(); return; }
        if (snapshot.State != PhoneOverlayState.Running) { _homePage.ClearTrends(); }
        string videoState = snapshot.State switch
        {
            PhoneOverlayState.Running => "已就绪",
            PhoneOverlayState.Starting => "连接中",
            PhoneOverlayState.Stopping => "关闭中",
            PhoneOverlayState.Faulted => "异常",
            _ => "未运行",
        };
        SetControlText(_videoStatus, videoState);
        SetControlForeColor(
            _videoStatus,
            snapshot.State == PhoneOverlayState.Running
                ? UiPalette.Success
                : snapshot.State == PhoneOverlayState.Faulted
                    ? UiPalette.Danger
                    : UiPalette.TextSecondary);

        SetControlText(
            _metricResolution,
            snapshot.Width > 0 && snapshot.Height > 0
                ? $"{snapshot.Width}×{snapshot.Height}"
                : "--");
        SetControlText(
            _metricBitrate,
            snapshot.AverageBitrateMbps > 0
                ? $"{snapshot.AverageBitrateMbps:F2} Mbps"
                : "--");
        SetControlText(
            _metricFrameRate,
            FrameRateText(snapshot.FramesPerSecond, snapshot.LastSubmissionTick));
        SetControlText(
            _metricLatency,
            snapshot.HasLatencySamples
                ? $"{snapshot.AverageLatencyMilliseconds:F0} ms"
                : "--");
    }

    private static string AudioStateName(PhoneAudioState state) => state switch
    {
        PhoneAudioState.Playing => "已就绪",
        PhoneAudioState.Starting => "连接中",
        PhoneAudioState.Degraded => "已降级",
        PhoneAudioState.Faulted => "异常",
        PhoneAudioState.Stopping => "关闭中",
        _ => "未运行",
    };

    private static string ControlStateName(PhoneControlState state) => state switch
    {
        PhoneControlState.Ready => "已就绪",
        PhoneControlState.Starting => "连接中",
        PhoneControlState.Stopping => "关闭中",
        PhoneControlState.Faulted => "异常",
        _ => "未运行",
    };

    private static string FormatDisplaySize(AndroidDeviceDetails details) =>
        details.NativeDisplayWidth > 0 && details.NativeDisplayHeight > 0
            ? $"{details.NativeDisplayWidth} × {details.NativeDisplayHeight}"
            : "分辨率未知";

    private static string FormatPhoneOverlayStatus(PhoneOverlaySnapshot snapshot)
    {
        if (snapshot.State != PhoneOverlayState.Running)
        {
            return UserFacingErrorMessages.FromReason(snapshot.ReasonCode, snapshot.Message);
        }

        return !snapshot.WorldAnchored ? "画面已打开，等待头显定位"
            : !snapshot.SteamVrInputReady ? "画面已打开，手柄尚未就绪"
            : snapshot.OverlayGrabbed ? "正在移动手机浮窗" : "画面已打开";
    }

    private void UpdateSteamVrBindingNotice(PhoneOverlaySnapshot snapshot)
    {
        if (_bindingRecoveryInProgress)
        {
            return;
        }

        if (snapshot.BindingState == OpenVrBindingHealthState.Ready) { _startupSteamVrWarning = null; }
        if (_startupSteamVrWarning is { } warning)
        {
            _bindingGuideView.BindingNotice.UpdateConnectionNotice(
                UserFacingErrorMessages.FromReason(warning.ReasonCode, warning.Message), warning.ReasonCode);
            return;
        }
        _bindingGuideView.BindingNotice.UpdateNotice(
            snapshot.BindingState,
            snapshot.ShowBindingNotice,
            UserFacingErrorMessages.FromReason(snapshot.BindingReasonCode, snapshot.BindingMessage));
    }
}
