using VRPhoneScreenOverlay.Media;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.SteamVR;

namespace VRPhoneScreenOverlay.Session;

public interface IPhoneVideoPipelineFactory
{
    public bool UseDx12 => false;
    public ValueTask RestoreDx11Async(CancellationToken token) => ValueTask.CompletedTask;
    public IOpenVrSceneOverlay CreateOverlay();
    public IH264VideoDecoder CreateDecoder(int width, int height, int framesPerSecond, ReadOnlySpan<byte> configuration);
    public IH264VideoDecoder CreateDecoder(int width, int height, int framesPerSecond, ReadOnlySpan<byte> configuration,
        Action<DecoderInitializationEvent> observe) => CreateDecoder(width, height, framesPerSecond, configuration);
    public IGpuVideoFramePresenter CreatePresenter(long graphicsAdapterLuid);
}

public sealed class PhoneVideoPipelineFactory(OpenVrVideoSettingsChannel? videoSettings = null,
    VideoDecoderPreference decoderPreference = VideoDecoderPreference.Automatic, OpenVrTranslationChannel? translation = null,
    OpenVrClipboardChannel? clipboard = null, Func<IOpenVrSceneOverlay>? acquireOverlay = null, Func<VideoUploadSelection>? uploadSelection = null,
    Settings.IAppSettingsService? settings = null) : IPhoneVideoPipelineFactory
{
    public bool UseDx12 => settings?.Snapshot.Value.UseDx12 == true;

    public async ValueTask RestoreDx11Async(CancellationToken token)
    {
        if (settings is null) { return; }
        var current = settings.Snapshot.Value;
        await settings.RestoreChoicesAsync(current with { UseDx12 = true }, current with { UseDx12 = false }, token).ConfigureAwait(false);
    }

    private bool _sessionClassicShell;
    private VideoUploadSelection _sessionUpload = VideoUploadSelection.Resolve("auto", null);
    public IOpenVrSceneOverlay CreateOverlay()
    {
        _sessionClassicShell = settings?.Snapshot.Value.ClassicPhoneShell ?? videoSettings?.Current.ClassicShell ?? false;
        _sessionUpload = uploadSelection?.Invoke() ?? VideoUploadSelection.Resolve("auto", null);
        if (acquireOverlay is not null) { return acquireOverlay(); }
        return OpenVrSceneOverlayFactory.Create(videoSettings: videoSettings, translation: translation, clipboard: clipboard);
    }
    public IH264VideoDecoder CreateDecoder(int width, int height, int framesPerSecond, ReadOnlySpan<byte> configuration) =>
        VideoDecoderFactory.CreateMediaFoundationH264(width, height, framesPerSecond, configuration, preference: decoderPreference);
    public IH264VideoDecoder CreateDecoder(int width, int height, int framesPerSecond, ReadOnlySpan<byte> configuration,
        Action<DecoderInitializationEvent> observe) =>
        VideoDecoderFactory.CreateMediaFoundationH264(width, height, framesPerSecond, configuration, observe, decoderPreference);
    public IGpuVideoFramePresenter CreatePresenter(long graphicsAdapterLuid) =>
        GpuVideoFramePresenterFactory.CreateD3D11(graphicsAdapterLuid, _sessionUpload, _sessionClassicShell);
}
