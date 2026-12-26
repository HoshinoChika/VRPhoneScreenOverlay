using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Settings;

namespace VRPhoneScreenOverlay.Session;

public static class PhoneVideoOptionsFactory
{
    internal static async ValueTask<AndroidVideoOptions> ResolveForStartAsync(IAndroidVideoSessionFactory video,
        string? deviceKey, AndroidVideoOptions options, CancellationToken token)
    {
        if (options.RequestedResolutionPercent is not int requested) { return options; }
        var size = await video.ReadDisplaySizeAsync(deviceKey, token).ConfigureAwait(false);
        if (size is null) { return options; }
        if (size.Value.Width <= 0 || size.Value.Height <= 0)
        {
            // Native encoding follows the device when its current size is unknown.
            // Keep the last known cap for an explicitly reduced profile.
            return requested == 100 ? options with { ResolutionPercent = 100, MaximumSize = 0 } : options;
        }
        var profile = VideoResolutionProfiles.Resolve(size.Value.Width, size.Value.Height, requested);
        return options with { ResolutionPercent = profile.Percent, MaximumSize = profile.MaximumSize };
    }

    public static AndroidVideoOptions Create(AppSettings settings, AndroidDeviceDetails? device, PhoneOverlaySnapshot overlay)
    {
        (int width, int height) = GetNativeDisplayDimensions(device, overlay);
        VideoResolutionProfile resolution = width > 0 && height > 0
            ? VideoResolutionProfiles.Resolve(width, height, settings.VideoResolutionPercent)
            : new VideoResolutionProfile(100, 1, 1, 0, false);
        return new AndroidVideoOptions
        {
            RequestedResolutionPercent = settings.VideoResolutionPercent,
            ResolutionPercent = resolution.Percent,
            MaximumSize = resolution.MaximumSize,
            VideoBitrateBitsPerSecond = settings.VideoBitrateMbps * 1_000_000,
            MaximumFramesPerSecond = settings.VideoMaximumFramesPerSecond,
        };
    }

    public static (int Width, int Height) GetNativeDisplayDimensions(AndroidDeviceDetails? device, PhoneOverlaySnapshot overlay)
    {
        int width = device?.NativeDisplayWidth ?? 0;
        int height = device?.NativeDisplayHeight ?? 0;
        if (width > 0 && height > 0 && overlay.Width > 0 && overlay.Height > 0 &&
            (width > height) != (overlay.Width > overlay.Height))
        { (width, height) = (height, width); }
        return (width, height);
    }
}
