namespace VRPhoneScreenOverlay.Session;

// The coordinator owns at most one operation of each kind (control, audio startup, delayed play) per device.
// Connection notifications may cancel concurrently; the lifecycle owner alone joins and disposes.
internal sealed class VrChannelOperation : IAsyncDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private readonly Task _work;
    private Task? _cancelling;

    public VrChannelOperation(string deviceKey, Func<CancellationToken, ValueTask> run)
    {
        DeviceKey = deviceKey;
        _work = run(_lifetime.Token).AsTask();
    }

    public string DeviceKey { get; }

    public void RequestStop()
    {
        lock (_gate) { _cancelling ??= _lifetime.CancelAsync(); }
    }

    public async ValueTask DisposeAsync()
    {
        RequestStop();
        try
        {
            await _cancelling!.ConfigureAwait(false);
            await _work.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        finally { _lifetime.Dispose(); }
    }
}
