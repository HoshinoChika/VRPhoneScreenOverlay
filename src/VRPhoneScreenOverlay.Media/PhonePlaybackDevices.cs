using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace VRPhoneScreenOverlay.Media;

public sealed record PhonePlaybackDevice(string Id, string Name)
{
    public override string ToString() => Name;
}

// A capacity-one wakeup coalesces hotplug notifications. Only the catalog worker calls Core Audio.
public sealed class PhonePlaybackDevices : IDisposable
{
    public const string Phone = "phone";
    private readonly SemaphoreSlim _refresh = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private PhonePlaybackDevice[] _items = [];
    public IReadOnlyList<PhonePlaybackDevice> Items => Volatile.Read(ref _items);
    public event EventHandler? Changed;

    public PhonePlaybackDevices() => _worker = Task.Run(MonitorAsync);

    private async Task MonitorAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using MMDeviceEnumerator enumerator = new();
                using var notifications = enumerator.CreateNotificationClient(false);
                notifications.DeviceAdded += Wake;
                notifications.DeviceRemoved += Wake;
                notifications.DeviceStateChanged += Wake;
                while (!_stop.IsCancellationRequested)
                {
                    RefreshEndpoints(enumerator);
                    await _refresh.WaitAsync(_stop.Token).ConfigureAwait(false);
                }
            }
            catch (COMException)
            {
                SetItems([]);
                await Task.Delay(TimeSpan.FromSeconds(3), _stop.Token).ConfigureAwait(false);
            }
        }
    }

    private void RefreshEndpoints(MMDeviceEnumerator enumerator)
    {
        using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        List<PhonePlaybackDevice> items = [];
        foreach (MMDevice device in devices)
        {
            using (device) { items.Add(new(device.ID, device.FriendlyName)); }
        }
        SetItems(items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray());
    }

    private void SetItems(PhonePlaybackDevice[] items)
    {
        if (Items.SequenceEqual(items)) { return; }
        Volatile.Write(ref _items, items);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Wake(object? sender, EventArgs args)
    {
        try { _refresh.Release(); }
        catch (SemaphoreFullException) { } // A refresh is already pending.
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _worker.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally { _stop.Dispose(); _refresh.Dispose(); }
    }
}
