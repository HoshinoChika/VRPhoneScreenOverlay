using System.Runtime.ExceptionServices;
using VRPhoneScreenOverlay.Android;

namespace VRPhoneScreenOverlay.Session;

public enum PhoneMediaSessionState
{
    Stopped,
    Starting,
    Running,
    WaitingForDevice,
    PausingForScreenRestart,
    ScreenRestartPaused,
    ResumingAfterScreenRestart,
    Stopping,
    Faulted,
}

public sealed record PhoneMediaSessionSnapshot(
    PhoneMediaSessionState State,
    string ReasonCode,
    string Message);

public sealed record PhoneStartupDiagnostic(bool DeviceReady, bool SteamVrReady, bool CanStart,
    bool AutoOpenEnabled, bool AutoStartSuppressed, int AutoStartAttempts, bool AutomaticVideoAllowed,
    PhoneMediaSessionState MediaState, string MediaReason);

public sealed class PhoneMediaSessionChangedEventArgs(PhoneMediaSessionSnapshot snapshot) : EventArgs
{
    public PhoneMediaSessionSnapshot Snapshot { get; } = snapshot;
}

public interface IPhoneMediaSessionCoordinator : IAsyncDisposable
{
    public bool CanStart(string? deviceKey);
    public PhoneMediaSessionSnapshot Snapshot { get; }
    public PhoneStartupDiagnostic? StartupDiagnostic => null;

    public event EventHandler<PhoneMediaSessionChangedEventArgs>? StateChanged;

    public void ConfigureAutoStart(bool enabled, AndroidVideoOptions videoOptions);

    public void RequestAutomaticStart() { }

    public ValueTask StartAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        CancellationToken cancellationToken);

    public ValueTask RestartScreenAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        Func<CancellationToken, ValueTask>? whilePaused,
        CancellationToken cancellationToken);

    public ValueTask StopAsync(CancellationToken cancellationToken);

    public ValueTask<bool> TryRestartScreenAsync(string deviceKey, AndroidVideoOptions options,
        Func<bool> stillCurrent, CancellationToken cancellationToken, AndroidVideoOptions? failureOptions = null) => ValueTask.FromResult(false);

    public ValueTask StopForConnectionChangeAsync(CancellationToken cancellationToken) => StopAsync(cancellationToken);

    public ValueTask SwitchDeviceAsync(string deviceKey, Func<AndroidVideoOptions> videoOptions,
        CancellationToken cancellationToken);
}

public sealed class PhoneMediaSessionCoordinator : IPhoneMediaSessionCoordinator
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly object _stateGate = new();
    private readonly object _reconnectGate = new();
    private readonly CancellationTokenSource _disposeLifetime = new();
    private readonly IPhoneOverlayService _phoneOverlay;
    private readonly IPhoneAudioService _phoneAudio;
    private readonly IPhoneControlService _phoneControl;
    private VrChannelOperation? _controlConnection;
    private VrChannelOperation? _audioStartup;
    private VrChannelOperation? _playbackResume;
    private readonly IAndroidMediaPlaybackControl _androidMediaPlayback;
    private readonly IAndroidConnectionService? _phoneConnection;
    private AndroidConnectionSnapshot? _lastConnectionSnapshot;
    private PhoneMediaSessionSnapshot _snapshot = new(
        PhoneMediaSessionState.Stopped,
        PhoneReasonCodes.MediaStopped,
        "手机媒体会话未运行");
    private AndroidMediaPauseLease? _pendingPhonePlaybackPause;
    private string? _activeDeviceKey;
    private string? _desiredDeviceKey;
    private AndroidVideoOptions? _desiredVideoOptions;
    private CancellationTokenSource? _reconnectLifetime;
    private Task _reconnectTask = Task.CompletedTask;
    private bool _desiredRunning;
    private bool _sessionActive;
    private bool _disposed;
    private readonly PhoneAutoStartPolicy _autoStart = new();
    private readonly Func<bool> _runtimeReady;
    private readonly Task _autoStartTask;
    private bool _autoStartEnabled;
    private AndroidVideoOptions _autoStartOptions = new();
    private readonly Func<string?, bool> _startReady;
    private readonly Func<AndroidVideoOptions, bool> _automaticVideoAllowed;
    private CancellationTokenSource? _autoStartAttempt;

    public PhoneMediaSessionCoordinator(
        IPhoneOverlayService phoneOverlay,
        IPhoneAudioService phoneAudio,
        IPhoneControlService phoneControl,
        IAndroidMediaPlaybackControl androidMediaPlayback,
        IAndroidConnectionService? phoneConnection = null,
        Func<bool>? runtimeReady = null,
        Func<string?, bool>? startReady = null, Func<AndroidVideoOptions, bool>? automaticVideoAllowed = null)
    {
        _phoneOverlay = phoneOverlay ?? throw new ArgumentNullException(nameof(phoneOverlay));
        _phoneAudio = phoneAudio ?? throw new ArgumentNullException(nameof(phoneAudio));
        _phoneControl = phoneControl ?? throw new ArgumentNullException(nameof(phoneControl));
        _androidMediaPlayback = androidMediaPlayback ??
            throw new ArgumentNullException(nameof(androidMediaPlayback));
        _phoneConnection = phoneConnection;
        _runtimeReady = runtimeReady ?? (() => false);
        _automaticVideoAllowed = automaticVideoAllowed ?? (_ => true);
        _startReady = startReady ?? (deviceKey => PhoneStartReadiness.CanStart(
            _phoneConnection?.Snapshot, _runtimeReady(), deviceKey));
        if (_phoneConnection is not null)
        {
            _lastConnectionSnapshot = _phoneConnection.Snapshot;
            _phoneConnection.StateChanged += OnPhoneConnectionStateChanged;
        }
        _phoneOverlay.StateChanged += ObserveVideoEnd;
        _autoStartTask = phoneConnection is null ? Task.CompletedTask : AutoStartAsync(_disposeLifetime.Token);
    }

    public PhoneMediaSessionSnapshot Snapshot
    {
        get
        {
            lock (_stateGate)
            {
                return _snapshot;
            }
        }
    }

    public event EventHandler<PhoneMediaSessionChangedEventArgs>? StateChanged;

    private void ObserveVideoEnd(object? sender, PhoneOverlayChangedEventArgs args)
    {
        if (args.Snapshot.State is not (PhoneOverlayState.Stopped or PhoneOverlayState.Faulted)) { return; }
        PhoneMediaSessionSnapshot ended = VideoEnded();
        VrChannelOperation? resume;
        lock (_stateGate)
        {
            if (_snapshot.State != PhoneMediaSessionState.Running ||
                _phoneOverlay.Snapshot.State is not (PhoneOverlayState.Stopped or PhoneOverlayState.Faulted)) { return; }
            _snapshot = ended;
            resume = Volatile.Read(ref _playbackResume);
        }
        resume?.RequestStop();
        StateChanged?.Invoke(this, new PhoneMediaSessionChangedEventArgs(ended));
    }

    private static PhoneMediaSessionSnapshot VideoEnded() => new(PhoneMediaSessionState.Faulted,
        PhoneReasonCodes.MediaVideoEnded, "手机画面已中断，可以重新打开");

    public bool CanStart(string? deviceKey) => !_disposed && !_disposeLifetime.IsCancellationRequested && _startReady(deviceKey);

    public PhoneStartupDiagnostic StartupDiagnostic
    {
        get
        {
            AndroidConnectionSnapshot? connection = _phoneConnection?.Snapshot;
            lock (_stateGate)
            {
                return new(connection?.IsReady == true, _runtimeReady(), CanStart(connection?.SelectedDevice?.DeviceKey),
                    _autoStartEnabled, _autoStart.Suppressed, _autoStart.Attempts, _automaticVideoAllowed(_autoStartOptions),
                    _snapshot.State, _snapshot.ReasonCode);
            }
        }
    }

    private void EnsureCanStart(string? deviceKey)
    {
        if (!CanStart(deviceKey))
        {
            throw new PhoneOverlayServiceException(PhoneReasonCodes.MediaStartNotReady,
                "请等待 ADB、已授权手机和 SteamVR 全部就绪后再打开浮窗");
        }
    }

    public void ConfigureAutoStart(bool enabled, AndroidVideoOptions videoOptions)
    {
        CancellationTokenSource? cancel;
        lock (_stateGate)
        {
            _autoStartEnabled = enabled;
            _autoStartOptions = videoOptions;
            cancel = enabled ? null : _autoStartAttempt;
        }
        try { cancel?.Cancel(); }
        catch (ObjectDisposedException) { } // The owning attempt may have just completed.
    }

    public void RequestAutomaticStart()
    {
        // Explicit method selection ends a manual-close hold. Scans and saves do not.
        lock (_stateGate)
        {
            if (_snapshot.State is not (PhoneMediaSessionState.Running or PhoneMediaSessionState.Starting))
            { _autoStart.Reset(); }
        }
    }

    private async Task AutoStartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromSeconds(3));
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
                CancellationTokenSource? attempt = null;
                bool preserveAudio = false;
                try
                {
                    AndroidConnectionSnapshot? connection = _phoneConnection?.Snapshot;
                    AndroidVideoOptions options;
                    lock (_stateGate)
                    {
                        if (!_autoStartEnabled || _snapshot.State is not (PhoneMediaSessionState.Stopped or PhoneMediaSessionState.Faulted)) { continue; }
                        if (!_automaticVideoAllowed(_autoStartOptions)) { continue; }
                        if (!_autoStart.TryBegin(_autoStartEnabled, connection?.IsReady == true,
                            CanStart(connection?.SelectedDevice?.DeviceKey), true))
                        {
                            continue;
                        }
                        options = _autoStartOptions;
                        attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        _autoStartAttempt = attempt;
                    }

                    string? deviceKey = connection?.SelectedDevice?.DeviceKey;
                    preserveAudio = IsRepairingVideoWithAudio(deviceKey);
                    await PrepareDeviceAsync(deviceKey).ConfigureAwait(false);
                    await StartOwnedAsync(deviceKey, options, attempt.Token).ConfigureAwait(false);
                    bool playbackOk = await ResumePendingPhoneMediaAsync(deviceKey, attempt.Token).ConfigureAwait(false);
                    EnsureCanStart(deviceKey);
                    lock (_stateGate)
                    {
                        attempt.Token.ThrowIfCancellationRequested();
                        if (!_autoStartEnabled) { throw new OperationCanceledException(); }
                        // Only a successfully opened session owns reconnect intent.
                        _desiredRunning = true;
                        _desiredDeviceKey = deviceKey;
                        _desiredVideoOptions = options;
                        _autoStart.Suppress();
                    }
                    _activeDeviceKey = deviceKey;
                    _sessionActive = true;
                    PublishRunning(playbackOk);
                }
                catch (Exception exception)
                {
                    bool cancelled = exception is OperationCanceledException &&
                        (cancellationToken.IsCancellationRequested || attempt?.IsCancellationRequested == true);
                    ClearDesiredRunning();
                    try
                    {
                        await CleanUpStartFailureAsync(preserveAudio).ConfigureAwait(false);
                        Publish(new PhoneMediaSessionSnapshot(cancelled ? PhoneMediaSessionState.Stopped : PhoneMediaSessionState.Faulted,
                            cancelled ? PhoneReasonCodes.MediaStopped : PhoneReasonCodes.MediaAutoStartFailed,
                            cancelled ? "自动打开已取消" : "自动打开浮窗失败；最多尝试三次，也可手动打开"));
                    }
                    catch (Exception)
                    {
                        lock (_stateGate) { _autoStart.Suppress(); }
                        Publish(new PhoneMediaSessionSnapshot(PhoneMediaSessionState.Faulted,
                            PhoneReasonCodes.MediaAutoStartCleanupFailed, "自动打开失败且清理未完成，请重启软件后重试"));
                    }
                }
                finally
                {
                    lock (_stateGate) { if (ReferenceEquals(_autoStartAttempt, attempt)) { _autoStartAttempt = null; } }
                    attempt?.Dispose();
                    _lifecycle.Release();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    public async ValueTask StartAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(videoOptions);
        EnsureCanStart(deviceKey);
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        bool preserveAudio = IsRepairingVideoWithAudio(deviceKey);
        try
        {
            lock (_stateGate) { _autoStart.Suppress(); }
            if (_sessionActive && _activeDeviceKey == deviceKey && Snapshot.State == PhoneMediaSessionState.Running &&
                _phoneOverlay.Snapshot.State == PhoneOverlayState.Running) { return; }
            SetDesiredRunning(deviceKey, videoOptions);
            await PrepareDeviceAsync(deviceKey).ConfigureAwait(false);
            await StartOwnedAsync(deviceKey, videoOptions, cancellationToken).ConfigureAwait(false);
            bool playbackOk = await ResumePendingPhoneMediaAsync(deviceKey, cancellationToken).ConfigureAwait(false);
            _activeDeviceKey = deviceKey;
            _sessionActive = true;
            PublishRunning(playbackOk);
        }
        catch (Exception)
        {
            try
            {
                await CleanUpStartFailureAsync(preserveAudio).ConfigureAwait(false);
            }
            finally
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    ClearDesiredRunning();
                }

                Publish(new PhoneMediaSessionSnapshot(
                    PhoneMediaSessionState.Faulted,
                    PhoneReasonCodes.MediaStartFailed,
                    "手机媒体会话启动失败"));
            }

            throw;
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask RestartScreenAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        Func<CancellationToken, ValueTask>? whilePaused,
        CancellationToken cancellationToken)
    {
        await RestartScreenCoreAsync(deviceKey, videoOptions, whilePaused, null, null, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<bool> TryRestartScreenAsync(string deviceKey, AndroidVideoOptions options,
        Func<bool> stillCurrent, CancellationToken cancellationToken, AndroidVideoOptions? failureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(stillCurrent);
        return RestartScreenCoreAsync(deviceKey, options, null, stillCurrent, failureOptions, cancellationToken);
    }

    private async ValueTask<bool> RestartScreenCoreAsync(string? deviceKey, AndroidVideoOptions videoOptions,
        Func<CancellationToken, ValueTask>? whilePaused, Func<bool>? stillCurrent, AndroidVideoOptions? failureOptions,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(videoOptions);
        EnsureCanStart(deviceKey);
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        bool restartedScreen = false;
        bool startingAudio = false;
        bool changingDevice = false;
        try
        {
            if (stillCurrent is not null && !stillCurrent()) { return false; }
            SetDesiredRunning(deviceKey, videoOptions);
            changingDevice = _activeDeviceKey is not null &&
                !string.Equals(_activeDeviceKey, deviceKey, StringComparison.Ordinal);
            await PrepareDeviceAsync(deviceKey).ConfigureAwait(false);
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.PausingForScreenRestart,
                PhoneReasonCodes.MediaPausingForScreenRestart,
                "正在暂停手机媒体并准备重启手机屏幕"));
            await StopPendingResumeAsync().ConfigureAwait(false);
            _ = await EnsurePhonePlaybackPausedAsync(
                deviceKey,
                cancellationToken).ConfigureAwait(false);
            await StopControlWorkerAsync().ConfigureAwait(false);
            await _phoneOverlay.StopAsync(cancellationToken).ConfigureAwait(false);
            await _phoneControl.StopAsync(cancellationToken).ConfigureAwait(false);
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.ScreenRestartPaused,
                PhoneReasonCodes.MediaScreenRestartPaused,
                "手机媒体已暂停，正在重启手机屏幕"));

            if (whilePaused is not null)
            {
                await whilePaused(cancellationToken).ConfigureAwait(false);
                await WaitForStartReadyAsync(deviceKey, cancellationToken).ConfigureAwait(false);
            }

            EnsureCanStart(deviceKey);
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.ResumingAfterScreenRestart,
                PhoneReasonCodes.MediaResumingAfterScreenRestart,
                "手机屏幕已重启，正在恢复手机媒体"));
            await _phoneOverlay.StartAsync(deviceKey, videoOptions, cancellationToken)
                .ConfigureAwait(false);
            restartedScreen = true;
            PhoneAudioSnapshot audio = _phoneAudio.Snapshot;
            bool needAudio = changingDevice || audio.StartupEnded ||
                (_audioStartup is null && audio.State == PhoneAudioState.Stopped);
            startingAudio = needAudio && PhoneAudioAvailable;
            await StartAuxiliaryChannelsAsync(deviceKey, needAudio, cancellationToken).ConfigureAwait(false);

            bool playbackOk = await ResumePendingPhoneMediaAsync(deviceKey, cancellationToken).ConfigureAwait(false);
            _activeDeviceKey = deviceKey;
            _sessionActive = true;
            PublishRunning(playbackOk);
            return true;
        }
        catch (Exception)
        {
            try
            {
                if (startingAudio || (changingDevice && PhoneAudioAvailable))
                {
                    await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false);
                }
                else if (restartedScreen)
                {
                    try
                    {
                        await _phoneOverlay.StopAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    finally
                    {
                        try { await StopControlWorkerAsync().ConfigureAwait(false); }
                        finally { await _phoneControl.StopAsync(CancellationToken.None).ConfigureAwait(false); }
                    }
                }
            }
            finally
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    ClearDesiredRunning();
                }

                // A failed temporary override must not become the target of a later automatic reconnect.
                if (failureOptions is not null && !cancellationToken.IsCancellationRequested)
                { SetDesiredRunning(deviceKey, failureOptions); }
                Publish(new PhoneMediaSessionSnapshot(
                    PhoneMediaSessionState.Faulted,
                    PhoneReasonCodes.MediaScreenRestartFailed,
                    "手机屏幕重启失败，媒体播放保持暂停"));
            }

            throw;
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask SwitchDeviceAsync(string deviceKey, Func<AndroidVideoOptions> videoOptions,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
        ArgumentNullException.ThrowIfNull(videoOptions);
        if (_phoneConnection is null) { throw new InvalidOperationException("Device discovery is unavailable."); }
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (deviceKey == _phoneConnection.Snapshot.SelectedDevice?.DeviceKey) { return; }
            if (!_phoneConnection.Snapshot.Devices.Any(device => device.DeviceKey == deviceKey &&
                device.Status == AndroidDeviceStatus.Ready))
            {
                throw new PhoneOverlayServiceException(PhoneReasonCodes.MediaSwitchDeviceNotReady,
                    "所选 ADB 连接未就绪，请刷新后重新选择");
            }
            bool reopen = _sessionActive || IsDesiredRunning();
            ClearDesiredRunning();
            if (reopen) { lock (_stateGate) { _autoStart.Suppress(); } }
            CancelAuxiliaryOperations();
            Publish(new(PhoneMediaSessionState.Stopping, "MEDIA_DEVICE_SWITCH_STOPPING", "正在安全关闭旧连接"));
            try
            {
                if (_sessionActive)
                {
                    try { _ = await EnsurePhonePlaybackPausedAsync(_activeDeviceKey, cancellationToken).ConfigureAwait(false); }
                    finally { await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false); }
                }
                else { await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false); }
                await _phoneConnection.SelectDeviceAsync(deviceKey, cancellationToken).ConfigureAwait(false);
                if (!_phoneConnection.Snapshot.IsReady || _phoneConnection.Snapshot.SelectedDevice?.DeviceKey != deviceKey)
                {
                    throw new PhoneOverlayServiceException(PhoneReasonCodes.MediaSwitchDeviceUnavailable,
                        "所选 ADB 连接已不可用；旧浮窗已安全关闭，请重新选择连接");
                }
                DiscardOtherDevicePause(deviceKey);
                if (reopen)
                {
                    await WaitForStartReadyAsync(deviceKey, cancellationToken).ConfigureAwait(false);
                    AndroidVideoOptions options = videoOptions();
                    await StartOwnedAsync(deviceKey, options, cancellationToken).ConfigureAwait(false);
                    EnsureCanStart(deviceKey);
                    bool playbackOk = await ResumePendingPhoneMediaAsync(deviceKey, cancellationToken).ConfigureAwait(false);
                    _activeDeviceKey = deviceKey;
                    _sessionActive = true;
                    SetDesiredRunning(deviceKey, options);
                    PublishRunning(playbackOk);
                }
                else { Publish(new(PhoneMediaSessionState.Stopped, PhoneReasonCodes.MediaDeviceSelected, "已选择新的 ADB 连接")); }
            }
            catch
            {
                try { await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false); }
                finally
                {
                    ClearDesiredRunning();
                    Publish(new(PhoneMediaSessionState.Faulted, "MEDIA_DEVICE_SWITCH_FAILED",
                        "切换 ADB 连接失败，浮窗已关闭，请刷新并重新打开"));
                }
                throw;
            }
        }
        finally { _lifecycle.Release(); }
    }

    public ValueTask StopAsync(CancellationToken cancellationToken) => StopCoreAsync(suppressAutoStart: true, cancellationToken);

    public ValueTask StopForConnectionChangeAsync(CancellationToken cancellationToken) => StopCoreAsync(suppressAutoStart: false, cancellationToken);

    private async ValueTask StopCoreAsync(bool suppressAutoStart, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (suppressAutoStart) { lock (_stateGate) { _autoStart.Suppress(); } }
        CancellationTokenSource? automaticAttempt;
        lock (_stateGate) { automaticAttempt = _autoStartAttempt; }
        try { if (automaticAttempt is not null) { await automaticAttempt.CancelAsync().ConfigureAwait(false); } }
        catch (ObjectDisposedException) { }
        ClearDesiredRunning();
        Volatile.Read(ref _playbackResume)?.RequestStop();
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ClearDesiredRunning();
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.Stopping,
                PhoneReasonCodes.MediaStopping,
                "正在停止手机媒体会话"));
            CancelAuxiliaryOperations();
            Exception? phonePauseFailure = null;
            if (_sessionActive)
            {
                try
                {
                    _ = await EnsurePhonePlaybackPausedAsync(
                        _activeDeviceKey,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    phonePauseFailure = exception;
                }
            }

            // Once stop owns the lifecycle, cancellation must not abandon
            // already-running channels or their phone/device ownership.
            await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false);
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.Stopped,
                PhoneReasonCodes.MediaStopped,
                phonePauseFailure is null
                    ? "手机媒体会话已停止，手机播放保持暂停"
                    : "手机媒体会话已停止，但暂停手机播放失败"));
            if (phonePauseFailure is not null)
            {
                ExceptionDispatchInfo.Capture(phonePauseFailure).Throw();
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        if (_phoneConnection is not null)
        {
            _phoneConnection.StateChanged -= OnPhoneConnectionStateChanged;
        }

        Volatile.Read(ref _playbackResume)?.RequestStop();
        _phoneOverlay.StateChanged -= ObserveVideoEnd;
        await _disposeLifetime.CancelAsync().ConfigureAwait(false);
        Task pendingReconnect = CancelReconnect();
        try
        {
            try
            {
                await Task.WhenAll(_autoStartTask, pendingReconnect).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A faulted background task must never skip channel shutdown.
            }

            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (AndroidConnectionException)
        {
            // Shutdown has already released the owned audio, video, input and OpenVR resources.
            // A disconnected phone cannot be paused here and must not block the remaining cleanup.
        }
        finally
        {
            _disposed = true;
            await _disposeLifetime.CancelAsync().ConfigureAwait(false);
            _disposeLifetime.Dispose();
            _lifecycle.Dispose();
        }
    }

    private bool IsReopeningVideo(string? key) => _sessionActive && _activeDeviceKey == key &&
        _phoneOverlay.Snapshot.State is PhoneOverlayState.Stopped or PhoneOverlayState.Faulted;

    private bool IsRepairingVideoWithAudio(string? key) => IsReopeningVideo(key) &&
        _audioStartup is not null && _phoneAudio.Snapshot is
        {
            StartupEnded: false,
            State: PhoneAudioState.Starting or PhoneAudioState.Playing or PhoneAudioState.Degraded
        };

    private async ValueTask CleanUpStartFailureAsync(bool preserveAudio)
    {
        if (!preserveAudio) { await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false); return; }
        try { await StopPendingResumeAsync().ConfigureAwait(false); }
        finally
        {
            try { await _phoneOverlay.StopAsync(CancellationToken.None).ConfigureAwait(false); }
            finally
            {
                try { await StopControlWorkerAsync().ConfigureAwait(false); }
                finally { await _phoneControl.StopAsync(CancellationToken.None).ConfigureAwait(false); }
            }
        }
    }

    private async ValueTask StartOwnedAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        CancellationToken cancellationToken)
    {
        EnsureCanStart(deviceKey);
        Publish(new PhoneMediaSessionSnapshot(
            PhoneMediaSessionState.Starting,
            PhoneReasonCodes.MediaStarting,
            "正在启动手机媒体会话"));
        bool keepAudio = IsRepairingVideoWithAudio(deviceKey);
        if (IsReopeningVideo(deviceKey))
        {
            await StopPendingResumeAsync().ConfigureAwait(false);
            await StopControlWorkerAsync().ConfigureAwait(false);
            await _phoneOverlay.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        await _phoneOverlay.StartAsync(deviceKey, videoOptions, cancellationToken)
            .ConfigureAwait(false);
        await StartAuxiliaryChannelsAsync(deviceKey, startAudio: !keepAudio, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask StartAuxiliaryChannelsAsync(string? deviceKey, bool startAudio, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!PhoneAudioAvailable)
        {
            await _phoneControl.StartAsync(deviceKey, token).ConfigureAwait(false);
            return;
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
        // Some retry/manual-open paths can enter with a previous partial session.
        await StopControlWorkerAsync().ConfigureAwait(false);
        _controlConnection = new(deviceKey, t => RunControlWithVideoAsync(deviceKey, t));
        if (startAudio)
        {
            // Retire both the startup observer and its actual audio worker. Its final
            // publication must finish before the new owner may read readiness.
            if (_audioStartup is not null)
            {
                await StopPendingResumeAsync().ConfigureAwait(false);
                try { await StopAudioWorkerAsync().ConfigureAwait(false); }
                finally { await _phoneAudio.StopAsync(CancellationToken.None).ConfigureAwait(false); }
            }
            _audioStartup = new(deviceKey, t => _phoneAudio.StartForVrAsync(deviceKey, t));
        }
        token.ThrowIfCancellationRequested();
        EnsureCanStart(deviceKey);
    }

    private async ValueTask RunControlWithVideoAsync(string deviceKey, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void ObserveVideo(object? sender, PhoneOverlayChangedEventArgs args)
        {
            if (args.Snapshot.State is PhoneOverlayState.Stopped or PhoneOverlayState.Faulted) { ended.TrySetResult(); }
        }

        _phoneOverlay.StateChanged += ObserveVideo;
        try
        {
            if (_phoneOverlay.Snapshot.State is PhoneOverlayState.Stopped or PhoneOverlayState.Faulted) { return; }
            ValueTask connection = _phoneControl.RunAndroidVrConnectionAsync(deviceKey, lifetime.Token);
            try { await ended.Task.WaitAsync(token).ConfigureAwait(false); }
            finally
            {
                await lifetime.CancelAsync().ConfigureAwait(false);
                try { await connection.ConfigureAwait(false); }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                // Stop/restart already owns normal cleanup. A spontaneous video loss also releases control.
                if (!token.IsCancellationRequested) { await _phoneControl.StopAsync(CancellationToken.None).ConfigureAwait(false); }
            }
        }
        finally { _phoneOverlay.StateChanged -= ObserveVideo; }
    }

    private async ValueTask StopControlWorkerAsync()
    {
        if (Interlocked.Exchange(ref _controlConnection, null) is { } worker)
        { await worker.DisposeAsync().ConfigureAwait(false); }
    }

    private async ValueTask StopAudioWorkerAsync()
    {
        if (Interlocked.Exchange(ref _audioStartup, null) is { } worker)
        { await worker.DisposeAsync().ConfigureAwait(false); }
    }

    private async ValueTask WaitForStartReadyAsync(string? deviceKey, CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            while (!CanStart(deviceKey)) { await Task.Delay(100, deadline.Token).ConfigureAwait(false); }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PhoneOverlayServiceException(PhoneReasonCodes.MediaStartNotReady,
                "请等待 ADB、已授权手机和 SteamVR 全部就绪后再打开浮窗");
        }
    }

    private bool PhoneAudioAvailable => _phoneConnection?.Snapshot.SelectedDevice?.IsHarmony != true;

    private static PhoneMediaSessionSnapshot PlaybackCommandFailed() => new(PhoneMediaSessionState.Running,
        PhoneReasonCodes.MediaDeferredResumeFailed, "未能恢复手机媒体播放，可在手机上继续播放");

    private void PublishRunning(bool playbackOk) => Publish(!playbackOk ? PlaybackCommandFailed() : new PhoneMediaSessionSnapshot(
        PhoneMediaSessionState.Running,
        PhoneReasonCodes.MediaRunning,
        PhoneAudioAvailable ? "手机画面已启动" : "鸿蒙手机画面正在播放，支持触控"));

    private async ValueTask PrepareDeviceAsync(string? deviceKey)
    {
        DiscardOtherDevicePause(deviceKey);
        if (_activeDeviceKey is not null &&
            !string.Equals(_activeDeviceKey, deviceKey, StringComparison.Ordinal))
        {
            await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private void DiscardOtherDevicePause(string? deviceKey)
    {
        if (_pendingPhonePlaybackPause is { } pending &&
            !string.Equals(pending.DeviceKey, deviceKey, StringComparison.Ordinal))
        {
            // A single session only owns one phone's pending playback. Changing
            // phones leaves the old phone paused and never sends it a later key.
            _pendingPhonePlaybackPause = null;
        }
    }

    public async ValueTask ResumeForDesktopAsync(string deviceKey, CancellationToken token)
    {
        await _lifecycle.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!_sessionActive && _phoneConnection?.Snapshot.SelectedDevice?.DeviceKey == deviceKey)
            {
                DiscardOtherDevicePause(deviceKey);
                if (_pendingPhonePlaybackPause is { } lease)
                { await SendResumeAsync(lease, token).ConfigureAwait(false); }
            }
        }
        finally { _lifecycle.Release(); }
    }

    private async ValueTask<bool> ResumePendingPhoneMediaAsync(string? deviceKey, CancellationToken cancellationToken)
    {
        DiscardOtherDevicePause(deviceKey);
        if (_pendingPhonePlaybackPause is not { } mediaPause)
        {
            return true;
        }

        if (mediaPause.ResumeRequired && _audioStartup is { } audio &&
            audio.DeviceKey == deviceKey && !_phoneAudio.Snapshot.CanResumePlayback)
        {
            await StopPendingResumeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _playbackResume = new(audio.DeviceKey, token => ResumeWhenAudioReadyAsync(audio, mediaPause, token));
            return true;
        }
        return await TrySendResumeAsync(mediaPause, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask SendResumeAsync(AndroidMediaPauseLease lease, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Once the key is attempted its outcome can be ambiguous. The next close
        // must re-read phone playback, including a user's intervening manual play.
        _pendingPhonePlaybackPause = null;
        await _androidMediaPlayback.ResumeAfterVrReadyAsync(lease, token).ConfigureAwait(false);
    }

    private async ValueTask<bool> TrySendResumeAsync(AndroidMediaPauseLease lease, CancellationToken token)
    {
        try { await SendResumeAsync(lease, token).ConfigureAwait(false); return true; }
        catch (Exception error) when (!token.IsCancellationRequested && (error is AndroidConnectionException or IOException))
        { return false; }
    }

    // One pending play intent per owned session. Stop and handoff cancel the waiter before
    // joining it. Only the lifecycle owner may consume a lease or send a media key.
    private async ValueTask ResumeWhenAudioReadyAsync(VrChannelOperation audio, AndroidMediaPauseLease lease, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(object? sender, PhoneAudioChangedEventArgs args)
            {
                if (args.Snapshot.CanResumePlayback || args.Snapshot.StartupEnded) { signal.TrySetResult(); }
            }
            bool timedOut = false;
            _phoneAudio.StateChanged += Observe;
            try
            {
                PhoneAudioSnapshot state = _phoneAudio.Snapshot;
                if (!state.CanResumePlayback && !state.StartupEnded)
                {
                    // Allow for three 15-second Android opens and their backoffs.
                    try { await signal.Task.WaitAsync(TimeSpan.FromMinutes(1), token).ConfigureAwait(false); }
                    catch (TimeoutException) { timedOut = true; }
                }
            }
            finally { _phoneAudio.StateChanged -= Observe; }

            await _lifecycle.WaitAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                if (!IsDesiredRunning() || !ReferenceEquals(_audioStartup, audio) || !ReferenceEquals(_pendingPhonePlaybackPause, lease) ||
                    _phoneOverlay.Snapshot.State != PhoneOverlayState.Running ||
                    (_phoneConnection is not null && _phoneConnection.Snapshot.SelectedDevice?.DeviceKey != audio.DeviceKey)) { return; }
                PhoneAudioSnapshot state = _phoneAudio.Snapshot;
                if (state.CanResumePlayback)
                {
                    if (!await TrySendResumeAsync(lease, token).ConfigureAwait(false)) { Publish(PlaybackCommandFailed()); }
                    return;
                }
                if (state.StartupEnded || timedOut)
                {
                    _pendingPhonePlaybackPause = null;
                    Publish(Snapshot with { ReasonCode = PhoneReasonCodes.MediaResumeAudioUnavailable, Message = "手机音频不可用，原媒体保持暂停" });
                    return;
                }
            }
            finally { _lifecycle.Release(); }
        }
    }

    private async ValueTask StopPendingResumeAsync()
    {
        if (Interlocked.Exchange(ref _playbackResume, null) is { } worker)
        { await worker.DisposeAsync().ConfigureAwait(false); }
    }

    private async ValueTask<AndroidMediaPauseLease> EnsurePhonePlaybackPausedAsync(
        string? deviceKey,
        CancellationToken cancellationToken)
    {
        DiscardOtherDevicePause(deviceKey);
        if (_pendingPhonePlaybackPause is { } pendingPause)
        {
            return pendingPause;
        }

        AndroidMediaPauseLease mediaPause = await _androidMediaPlayback
            .PauseForVrInterruptionAsync(deviceKey, cancellationToken)
            .ConfigureAwait(false);
        _pendingPhonePlaybackPause = mediaPause;
        return mediaPause;
    }

    private void OnPhoneConnectionStateChanged(
        object? sender,
        AndroidConnectionChangedEventArgs eventArgs)
    {
        if (_disposed)
        {
            return;
        }

        lock (_reconnectGate)
        {
            AndroidConnectionSnapshot connection = eventArgs.Snapshot;
            // Compare with accepted notifications, not the separately readable
            // live snapshot: it may already be Ready after an unseen disconnect.
            if (connection.Revision <= (_lastConnectionSnapshot?.Revision ?? -1))
            {
                return;
            }

            bool wasReadyForSameDevice = _lastConnectionSnapshot is { IsReady: true } previous &&
                string.Equals(previous.SelectedDevice?.DeviceKey,
                    connection.SelectedDevice?.DeviceKey, StringComparison.Ordinal);
            _lastConnectionSnapshot = connection;
            string? currentKey = connection.IsReady ? connection.SelectedDevice?.DeviceKey : null;
            if (Volatile.Read(ref _controlConnection) is { } control && control.DeviceKey != currentKey) { control.RequestStop(); }
            if (Volatile.Read(ref _audioStartup) is { } audio && audio.DeviceKey != currentKey) { audio.RequestStop(); }
            if (Volatile.Read(ref _playbackResume) is { } resume && resume.DeviceKey != currentKey) { resume.RequestStop(); }
            if (!connection.IsReady)
            {
                _ = CancelReconnect();
                if (IsDesiredRunning())
                {
                    Publish(new PhoneMediaSessionSnapshot(
                        PhoneMediaSessionState.WaitingForDevice,
                        PhoneReasonCodes.MediaWaitingForDevice,
                        "手机已断开，等待当前连接方式下的自动连接设备"));
                    (_, _, AndroidVideoOptions? waitingOptions) = ReadDesiredRunning();
                    if (waitingOptions is not null) { ScheduleReconnect(null, waitingOptions); }
                }

                return;
            }

            (bool desired, _, AndroidVideoOptions? options) = ReadDesiredRunning();
            if (!desired || options is null || connection.SelectedDevice?.DeviceKey is not { } selectedKey)
            {
                _ = CancelReconnect();
                return;
            }

            if (!wasReadyForSameDevice)
            {
                // Discovery has enforced transport and automatic eligibility.
                lock (_stateGate) { _desiredDeviceKey = selectedKey; }
                ScheduleReconnect(selectedKey, options);
            }
        }
    }

    private void ScheduleReconnect(string? deviceKey, AndroidVideoOptions videoOptions)
    {
        lock (_reconnectGate)
        {
            if (_reconnectLifetime is not null)
            {
                _ = CancelAndDisposeAsync(_reconnectLifetime);
            }

            _reconnectLifetime = CancellationTokenSource.CreateLinkedTokenSource(
                _disposeLifetime.Token);
            _reconnectTask = RecoverAfterReconnectAsync(
                deviceKey,
                videoOptions,
                _reconnectLifetime.Token);
        }
    }

    private async Task RecoverAfterReconnectAsync(
        string? deviceKey,
        AndroidVideoOptions videoOptions,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(750), cancellationToken)
                .ConfigureAwait(false);
            if (deviceKey is null)
            {
                await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (IsDesiredRunning() && _phoneConnection?.Snapshot.IsReady != true)
                    { await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false); }
                }
                finally { _lifecycle.Release(); }
                return;
            }
            const int maximumAttempts = 3;
            for (int attempt = 1; attempt <= maximumAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!CanRecover(deviceKey))
                {
                    return;
                }

                try
                {
                    await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        if (!CanRecover(deviceKey))
                        {
                            return;
                        }

                        await WaitForStartReadyAsync(deviceKey, cancellationToken).ConfigureAwait(false);
                        if (!_automaticVideoAllowed(videoOptions))
                        {
                            ClearDesiredRunning();
                            await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false);
                            Publish(new(PhoneMediaSessionState.Faulted, "PHONE_MEDIA_VIDEO_RECOVERY_BLOCKED", "画面参数需要确认，自动恢复已暂停；请在媒体页处理后手动打开"));
                            return;
                        }
                        Publish(new PhoneMediaSessionSnapshot(
                            PhoneMediaSessionState.Starting,
                            PhoneReasonCodes.MediaReconnecting,
                            attempt == 1
                                ? "手机已重新连接，正在自动恢复浮窗、音频和控制"
                                : $"正在重试自动恢复（{attempt}/{maximumAttempts}）"));
                        await StopOwnedChannelsAsync(cancellationToken)
                            .ConfigureAwait(false);
                        await StartOwnedAsync(deviceKey, videoOptions, cancellationToken)
                            .ConfigureAwait(false);
                        bool playbackOk = await ResumePendingPhoneMediaAsync(deviceKey, cancellationToken).ConfigureAwait(false);
                        _activeDeviceKey = deviceKey;
                        _sessionActive = true;
                        PublishRunning(playbackOk);
                        return;
                    }
                    catch
                    {
                        await StopOwnedChannelsAsync(CancellationToken.None).ConfigureAwait(false);
                        throw;
                    }
                    finally
                    {
                        _lifecycle.Release();
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception) when (
                    exception is AndroidConnectionException or PhoneOverlayServiceException or
                        PhoneControlServiceException or IOException or InvalidOperationException)
                {
                    if (attempt == maximumAttempts)
                    {
                        Publish(new PhoneMediaSessionSnapshot(
                            PhoneMediaSessionState.Faulted,
                            PhoneReasonCodes.MediaReconnectFailed,
                            "手机重新连接后自动恢复失败，请手动重新打开浮窗"));
                        return;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            Publish(new PhoneMediaSessionSnapshot(
                PhoneMediaSessionState.Faulted,
                PhoneReasonCodes.MediaReconnectUnexpected,
                "手机重连恢复遇到未预期错误，请手动重新打开浮窗"));
        }
    }

    private void CancelAuxiliaryOperations()
    {
        Volatile.Read(ref _playbackResume)?.RequestStop();
        Volatile.Read(ref _controlConnection)?.RequestStop();
        Volatile.Read(ref _audioStartup)?.RequestStop();
    }

    private async ValueTask StopOwnedChannelsAsync(CancellationToken cancellationToken)
    {
        CancelAuxiliaryOperations();
        try
        {
            try { await StopPendingResumeAsync().ConfigureAwait(false); }
            finally
            {
                try { await StopAudioWorkerAsync().ConfigureAwait(false); }
                finally { await _phoneAudio.StopAsync(cancellationToken).ConfigureAwait(false); }
            }
        }
        finally
        {
            try
            {
                await _phoneOverlay.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    try { await StopControlWorkerAsync().ConfigureAwait(false); }
                    finally { await _phoneControl.StopAsync(cancellationToken).ConfigureAwait(false); }
                }
                finally
                {
                    _sessionActive = false;
                    _activeDeviceKey = null;
                }
            }
        }
    }

    private bool CanRecover(string deviceKey)
    {
        (bool desired, string? desiredDeviceKey, _) = ReadDesiredRunning();
        return desired &&
            string.Equals(desiredDeviceKey, deviceKey, StringComparison.Ordinal) &&
            _phoneConnection?.Snapshot is { IsReady: true } connection &&
            string.Equals(
                connection.SelectedDevice?.DeviceKey,
                deviceKey,
                StringComparison.Ordinal);
    }

    private void SetDesiredRunning(string? deviceKey, AndroidVideoOptions videoOptions)
    {
        _ = CancelReconnect();
        lock (_stateGate)
        {
            _desiredRunning = true;
            _desiredDeviceKey = deviceKey;
            _desiredVideoOptions = videoOptions;
        }
    }

    private void ClearDesiredRunning()
    {
        lock (_stateGate)
        {
            _desiredRunning = false;
            _desiredDeviceKey = null;
            _desiredVideoOptions = null;
        }

        _ = CancelReconnect();
    }

    private bool IsDesiredRunning()
    {
        lock (_stateGate)
        {
            return _desiredRunning;
        }
    }

    private (bool Desired, string? DeviceKey, AndroidVideoOptions? Options) ReadDesiredRunning()
    {
        lock (_stateGate)
        {
            return (_desiredRunning, _desiredDeviceKey, _desiredVideoOptions);
        }
    }

    private Task CancelReconnect()
    {
        lock (_reconnectGate)
        {
            if (_reconnectLifetime is not null)
            {
                _ = CancelAndDisposeAsync(_reconnectLifetime);
            }

            _reconnectLifetime = null;
            Task pending = _reconnectTask;
            _reconnectTask = Task.CompletedTask;
            return pending;
        }
    }

    private static async Task CancelAndDisposeAsync(CancellationTokenSource source)
    {
        await source.CancelAsync().ConfigureAwait(false);
        source.Dispose();
    }

    private void Publish(PhoneMediaSessionSnapshot snapshot)
    {
        lock (_stateGate)
        {
            if (snapshot.State == PhoneMediaSessionState.Running &&
                _phoneOverlay.Snapshot.State is PhoneOverlayState.Stopped or PhoneOverlayState.Faulted)
            { snapshot = VideoEnded(); }
            _snapshot = snapshot;
        }

        StateChanged?.Invoke(this, new PhoneMediaSessionChangedEventArgs(snapshot));
    }
}
