using Valve.VR;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.SteamVR;

public sealed record OpenVrOverlaySettings(
    string Key,
    string Name,
    float WidthMeters = 0.65f,
    float DistanceMeters = 1.1f)
{
    public static OpenVrOverlaySettings PhoneDefault { get; } = new(
        "io.github.vrphonescreen.overlay.phone",
        "VRPhoneScreen Overlay - Phone");
}

public interface IOpenVrSceneOverlay : IDisposable
{
    public ValueTask SwitchControllerHandAsync(OpenVrControllerHand hand, CancellationToken cancellationToken);
    public bool IsVisible { get; }

    public long GraphicsAdapterLuid { get; }

    public OpenVrPhoneInteractionSnapshot Interaction { get; }
    public PhoneInputPathDiagnostic? CaptureInputEvidence() => Interaction.InputPath;

    public OpenVrBindingHealthSnapshot BindingHealth { get; }

    public event OpenVrPhoneInputSink? PhoneInputReceived;

    public void ConfigureLockScreenFeatures(
        bool keepAwakeWhileGrabbed,
        bool unlockKeypadEnabled);

    public void Submit(GpuVideoFrame frame);
    public void SubmitRecoveryFrame(GpuVideoFrame frame, Action visible)
    {
        Submit(frame);
        if (IsVisible) { visible(); }
    }
    public bool TrySubmitVideo(GpuVideoFrame frame, Action? visible, bool useDx12 = false)
    {
        if (useDx12) { throw new OpenVrOverlayException("OPENVR_DX12_UNAVAILABLE", "当前浮窗未提供 DX12 输出"); }
        if (visible is null) { Submit(frame); }
        else { SubmitRecoveryFrame(frame, visible); }
        return true;
    }
    public void DisconnectVideo() => Hide();
    public void EnableStandaloneMenu() { }
    public void SetPhoneLocked(bool? locked);
    public void SetScreenGuard(bool enabled, bool faulted);
    public void NotifyControlGeometryRevision(long revision) { }

    public OpenVrBindingResult OpenBindingUi();

    public void Hide();
}

public static class OpenVrSceneOverlayFactory
{
    public static IOpenVrSceneOverlay Create(OpenVrOverlaySettings? settings = null, OpenVrVideoSettingsChannel? videoSettings = null, OpenVrTranslationChannel? translation = null,
        OpenVrClipboardChannel? clipboard = null, Func<OpenVrPhonePlaceholderState>? phoneState = null) =>
        new OpenVrSceneOverlay(settings ?? OpenVrOverlaySettings.PhoneDefault, videoSettings, translation, clipboard, phoneState);
}

public sealed class OpenVrOverlayException(
    string reasonCode,
    string message,
    Exception? inner = null) : Exception(message, inner)
{
    public string ReasonCode { get; } = reasonCode;
}

internal sealed class OpenVrSceneOverlay : IOpenVrSceneOverlay
{
    public ValueTask SwitchControllerHandAsync(OpenVrControllerHand hand, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        OpenVrPhoneInteraction? interaction = Volatile.Read(ref _interaction);
        return interaction?.SwitchControllerHandAsync(hand, cancellationToken) ??
            ValueTask.FromException(new InvalidOperationException("Phone input unavailable."));
    }
    public void SetScreenGuard(bool enabled, bool faulted)
    {
        // Pure atomic state handoff. Never wait for ApiGate from a control-state
        // callback: the input thread may be publishing a command in that gate.
        _interaction?.SetScreenGuard(enabled, faulted);
    }

    public void SetPhoneLocked(bool? locked)
    {
        Volatile.Read(ref _interaction)?.SetPhoneLocked(locked);
    }
    private readonly object _gate = OpenVrRuntimeHost.ApiGate;
    private readonly float _shortEdgeMeters;
    private readonly object _videoLifetime = new();
    private readonly OpenVrPhoneVideoSurface? _videoSurface;
    private OpenVrPhoneInteraction? _interaction;
    private CVROverlay? _overlay;
    private ulong _handle = OpenVR.k_ulOverlayHandleInvalid;
    private readonly string _key;
    private readonly IDisposable? _runtimeLease;
    private Task? _retirement;
    private volatile bool _disposed;

    public OpenVrSceneOverlay(OpenVrOverlaySettings settings, OpenVrVideoSettingsChannel? videoSettings = null, OpenVrTranslationChannel? translation = null,
        OpenVrClipboardChannel? clipboard = null, Func<OpenVrPhonePlaceholderState>? phoneState = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.Key) || string.IsNullOrWhiteSpace(settings.Name))
        {
            throw new ArgumentException("OpenVR overlay key and name must not be empty.", nameof(settings));
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.WidthMeters, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.DistanceMeters, 0);
        _key = settings.Key;
        OpenVrRuntimeHost.Retirements.CheckAvailable(_key);
        _shortEdgeMeters = settings.WidthMeters;

        try
        {
            _runtimeLease = OpenVrRuntimeHost.AcquireConsumer();
            EVRInitError initializationError = EVRInitError.None;
            CVRSystem system = OpenVrRuntimeHost.GetOrStart(ref initializationError);
            if (initializationError != EVRInitError.None)
            {
                throw new OpenVrOverlayException(
                    OpenVrReasonCodes.InitializationFailed,
                    $"SteamVR 初始化失败：{initializationError}");
            }

            ulong rawAdapterLuid = 0;
            system.GetOutputDevice(ref rawAdapterLuid, ETextureType.DirectX, nint.Zero);
            GraphicsAdapterLuid = unchecked((long)rawAdapterLuid);
            _overlay = OpenVR.Overlay ?? throw new OpenVrOverlayException(
                OpenVrReasonCodes.OverlayInterfaceMissing,
                "SteamVR 没有返回浮窗接口");

            Check(
                _overlay.CreateOverlay(settings.Key, settings.Name, ref _handle),
                OpenVrReasonCodes.OverlayCreateFailed,
                "SteamVR 手机浮窗创建失败");
            Check(
                _overlay.SetOverlayWidthInMeters(_handle, settings.WidthMeters),
                OpenVrReasonCodes.OverlayWidthFailed,
                "SteamVR 手机浮窗尺寸设置失败");
            Check(
                _overlay.SetOverlayAlpha(_handle, 1f),
                OpenVrReasonCodes.OverlayAlphaFailed,
                "SteamVR 手机浮窗透明度设置失败");
            Check(
                _overlay.SetOverlayInputMethod(_handle, VROverlayInputMethod.None),
                OpenVrReasonCodes.OverlayInputFailed,
                "SteamVR 手机浮窗输入模式设置失败");
            _videoSurface = new(_overlay, _handle);
            _interaction = new OpenVrPhoneInteraction(
                _gate,
                system,
                _overlay,
                _handle,
                settings.DistanceMeters,
                _videoSurface.SetVisible, videoSettings, translation, clipboard, phoneState);
            _interaction.PhoneInputReceived += OnPhoneInputReceived;
        }
        catch (OpenVrOverlayException)
        {
            Dispose();
            throw;
        }
        catch (Exception exception) when (
            exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Dispose();
            throw new OpenVrOverlayException(
                OpenVrReasonCodes.NativeLibraryFailed,
                "OpenVR 运行库加载失败",
                exception);
        }
        catch (Exception exception)
        {
            Dispose();
            throw new OpenVrOverlayException(
                OpenVrReasonCodes.InitializationUnexpected,
                "SteamVR 浮窗初始化遇到未预期错误",
                exception);
        }
    }

    public bool IsVisible => _interaction?.PhonePresented ?? false;
    public void NotifyControlGeometryRevision(long revision) => _interaction?.NotifyControlGeometryRevision(revision);

    public long GraphicsAdapterLuid { get; }

    public OpenVrPhoneInteractionSnapshot Interaction =>
        _interaction?.Snapshot ?? OpenVrPhoneInteractionSnapshot.Stopped;
    public PhoneInputPathDiagnostic? CaptureInputEvidence() => _interaction?.CaptureInputEvidence();

    public OpenVrBindingHealthSnapshot BindingHealth =>
        _interaction?.BindingHealth ?? OpenVrBindingHealthSnapshot.Stopped;

    public event OpenVrPhoneInputSink? PhoneInputReceived;

    public void ConfigureLockScreenFeatures(
        bool keepAwakeWhileGrabbed,
        bool unlockKeypadEnabled)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _interaction?.ConfigureLockScreenFeatures(
            keepAwakeWhileGrabbed,
            unlockKeypadEnabled);
    }

    public void SubmitRecoveryFrame(GpuVideoFrame frame, Action visible) => TrySubmitVideo(frame, visible);

    public void Submit(GpuVideoFrame frame) => TrySubmitVideo(frame, null);

    public bool TrySubmitVideo(GpuVideoFrame frame, Action? recovered, bool useDx12 = false)
    {
        if (frame.NativeTexturePointer == nint.Zero)
        { throw new ArgumentException("GPU frame texture pointer must not be zero.", nameof(frame)); }

        lock (_videoLifetime)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            float widthMeters = CalculateOverlayWidthMeters(_shortEdgeMeters, frame.Width, frame.Height);
            // Keep even a hidden overlay's texture current. A recall only shows
            // the handle, including when a static phone sends no further frames.
            if (!_videoSurface!.Submit(frame, recovered, useDx12)) { return false; }
            lock (_gate)
            {
                _interaction!.UpdateFrameGeometry(widthMeters, frame.Width, frame.Height, frame.ClassicShell);
                _interaction.RefreshTrackedPresentation();
                _interaction.ConfirmFrameGeometry();
            }
            return true;
        }
    }

    public void EnableStandaloneMenu()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _interaction!.EnableStandaloneMenu();
        }
    }

    public void DisconnectVideo()
    {
        lock (_videoLifetime)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _interaction!.DisconnectVideo();
                try { _videoSurface!.SetVisible(false); }
                finally
                {
                    _ = _overlay!.ClearOverlayTexture(_handle);
                }
            }
            _videoSurface!.Reset();
        }
    }

    internal static float CalculateOverlayWidthMeters(
        float shortEdgeMeters,
        int frameWidth,
        int frameHeight)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(shortEdgeMeters, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(frameHeight, 1);

        return frameWidth <= frameHeight
            ? shortEdgeMeters
            : shortEdgeMeters * frameWidth / frameHeight;
    }

    public void Hide()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Monitor.TryEnter(_gate, TimeSpan.FromMilliseconds(250)))
        { throw new OpenVrOverlayException(OpenVrReasonCodes.OverlayHideFailed, "VR 输入忙，进入浮窗清理"); }
        try { _interaction?.StopPresentation(); }
        finally { Monitor.Exit(_gate); }
    }

    public OpenVrBindingResult OpenBindingUi()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _interaction?.OpenBindingUi() ?? new OpenVrBindingResult(
            false,
            OpenVrReasonCodes.InputNotReady,
            "SteamVR 手柄输入尚未就绪");
    }

    public void Dispose()
    {
        OpenVrRuntimeHost.Retirements.Run(_key, ref _retirement, () =>
        {
            _disposed = true;
            _interaction?.RequestStop();
            lock (_videoLifetime) { DisposeAfterVideo(); }
        }, TimeSpan.FromSeconds(2));
    }

    private void DisposeAfterVideo()
    {
        OpenVrPhoneInteraction? interaction;
        lock (_gate)
        {
            interaction = _interaction;
            _interaction = null;
            if (interaction is not null)
            {
                interaction.PhoneInputReceived -= OnPhoneInputReceived;
            }
        }

        interaction?.Dispose();

        lock (_gate)
        {
            if (_overlay is not null && _handle != OpenVR.k_ulOverlayHandleInvalid)
            {
                _ = _overlay.HideOverlay(_handle);
                _ = _overlay.ClearOverlayTexture(_handle);
                _ = _overlay.DestroyOverlay(_handle);
                _handle = OpenVR.k_ulOverlayHandleInvalid;
            }

            _overlay = null;
        }
        _videoSurface?.Dispose();
        _runtimeLease?.Dispose();
    }

    private void OnPhoneInputReceived(OpenVrPhoneInputCommand command) =>
        PhoneInputReceived?.Invoke(command);

    private static void Check(EVROverlayError error, string reasonCode, string message)
    {
        if (error != EVROverlayError.None)
        {
            throw new OpenVrOverlayException(reasonCode, $"{message}：{error}");
        }
    }
}
