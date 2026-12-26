using VRPhoneScreenOverlay.Media;
using VRPhoneScreenOverlay.Settings;

namespace VRPhoneScreenOverlay.Session;

public interface IPhoneAudioRoute
{
    public string Effective { get; }
    public event EventHandler? Changed;
}

public sealed class PhoneAudioRouting : IPhoneAudioRoute, IDisposable
{
    private readonly IAppSettingsService _settings;
    private readonly PhonePlaybackDevices _devices;
    public PhoneAudioRouting(IAppSettingsService settings, PhonePlaybackDevices devices)
    {
        _settings = settings;
        _devices = devices;
        settings.Changed += OnChanged;
        devices.Changed += OnChanged;
    }

    public event EventHandler? Changed;
    public IReadOnlyList<PhonePlaybackDevice> Devices => _devices.Items;
    public string Effective => Resolve(_settings.Snapshot.Value.PhoneAudioOutput, Devices);
    internal static string Resolve(string selected, IReadOnlyList<PhonePlaybackDevice> devices) =>
        selected.Length == 0 || devices.Any(item => item.Id == selected) ? selected : PhonePlaybackDevices.Phone;

    private void OnChanged(object? sender, EventArgs args) => Changed?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        _settings.Changed -= OnChanged;
        _devices.Changed -= OnChanged;
    }
}
