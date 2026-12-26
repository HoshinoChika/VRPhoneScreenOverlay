namespace VRPhoneScreenOverlay.SteamVR;

// Native cleanup owns its handles until it returns. One operation per overlay
// key; timeout ends only the caller's wait. A failed retirement quarantines
// the key until process exit, preventing a competing owner or runtime reset.
internal sealed class OpenVrNativeRetirement
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Task> _active = [];

    public void CheckAvailable(string? key = null)
    {
        lock (_gate)
        {
            if (key is null ? _active.Count != 0 : _active.ContainsKey(key))
            { throw Pending(); }
        }
    }

    public void Run(string key, ref Task? owned, Action cleanup, TimeSpan deadline)
    {
        Task task;
        lock (_gate)
        {
            if (owned is null)
            {
                CheckAvailable(key);
                owned = Task.Factory.StartNew(() =>
                {
                    cleanup();
                    lock (_gate) { _active.Remove(key); }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                _active.Add(key, owned);
                _ = owned.ContinueWith(done => { _ = done.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            task = owned;
        }
        try { task.WaitAsync(deadline).GetAwaiter().GetResult(); }
        catch (TimeoutException) { throw Pending(); }
    }

    internal static OpenVrOverlayException Pending() =>
        new(OpenVrReasonCodes.InputStopTimeout, "VR 资源仍在使用或清理中，若持续未完成，请退出并重启软件");
}
