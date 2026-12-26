using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Settings;
using VRPhoneScreenOverlay.SteamVR;

namespace VRPhoneScreenOverlay.Session;

public sealed class VrVideoSettingsController : IAsyncDisposable, IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;

    public VrVideoSettingsController(OpenVrVideoSettingsChannel channel, SettingsApplicationService application,
        IAppSettingsService settings, IAndroidConnectionService phone)
    {
        channel.ConfigureChoices(AppSettingsPolicy.VideoBitratesMbps, AppSettingsPolicy.VideoMaximumFrameRates);
        _worker = RunAsync(channel, application, settings, phone, _stop.Token);
    }

    private static async Task RunAsync(OpenVrVideoSettingsChannel channel, SettingsApplicationService application,
        IAppSettingsService settings, IAndroidConnectionService phone, CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(100));
        (int Width, int Height) previousDimensions = default;
        IReadOnlyList<int> resolutions = [100];
        OpenVrVideoOptions? published = null;
        try
        {
            do
            {
                bool harmony = phone is PhonePlatformConnection { Preferences.Enabled: true };
                AppSettings current = settings.Snapshot.Value;
                AndroidDeviceDetails? device = harmony ? null : phone.Snapshot.SelectedDevice;
                (int Width, int Height) dimensions = (device?.NativeDisplayWidth ?? 0, device?.NativeDisplayHeight ?? 0);
                if (dimensions != previousDimensions)
                {
                    resolutions = dimensions is { Width: > 0, Height: > 0 }
                        ? VideoResolutionProfiles.Create(dimensions.Width, dimensions.Height)
                            .Reverse().Select(value => value.Percent).ToArray() : [100];
                    previousDimensions = dimensions;
                    published = null;
                }
                if (published is null || published.Resolution != current.VideoResolutionPercent ||
                    published.ClassicShell != current.ClassicPhoneShell ||
                    published.Bitrate != current.VideoBitrateMbps || published.FrameRate != current.VideoMaximumFramesPerSecond)
                { Publish(current); }
                if (channel.Take() is { } request)
                {
                    bool success = false;
                    try
                    {
                        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        deadline.CancelAfter(TimeSpan.FromSeconds(45));
                        AppSettings candidate = settings.Snapshot.Value with { ClassicPhoneShell = request.ClassicShell };
                        if (!harmony)
                        {
                            candidate = candidate with
                            {
                                VideoResolutionPercent = resolutions.Contains(request.Resolution) ? request.Resolution : candidate.VideoResolutionPercent,
                                VideoBitrateMbps = request.Bitrate,
                                VideoMaximumFramesPerSecond = request.FrameRate,
                            };
                        }
                        await application.ApplyAsync(candidate, deadline.Token).ConfigureAwait(false);
                        success = true;
                    }
                    catch (SettingsApplyException) { }
                    catch (OperationCanceledException) { }
                    finally { Publish(settings.Snapshot.Value); channel.Complete(success); }
                }
            } while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }

        void Publish(AppSettings value)
        {
            published = new(value.VideoResolutionPercent, value.VideoBitrateMbps, value.VideoMaximumFramesPerSecond, value.ClassicPhoneShell);
            channel.Publish(published, resolutions);
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        try { await _worker.ConfigureAwait(false); }
        finally { _stop.Dispose(); }
    }
}
