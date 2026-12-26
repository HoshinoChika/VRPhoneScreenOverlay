using System.Collections.Concurrent;

namespace VRPhoneScreenOverlay.SteamVR;

// One worker per phone group. Each surface can queue at most
// one refresh, keeping only its latest pixel snapshot. A full queue retries
// on a later presentation. No native call runs under the queue lock.
internal sealed class OpenVrSurfaceUploads : IDisposable
{
    private readonly BlockingCollection<Action> _pending = new(16);
    private readonly Lazy<Thread> _worker;
    private long _rejected;

    public OpenVrSurfaceUploads()
    {
        _worker = new(() =>
        {
            var worker = new Thread(Run) { IsBackground = true, Name = "VRPhoneScreen control textures" };
            worker.Start();
            return worker;
        });
    }

    internal long Rejected => Interlocked.Read(ref _rejected);
    internal bool Schedule(Action upload)
    {
        _ = _worker.Value;
        if (_pending.TryAdd(upload)) { return true; }
        Interlocked.Increment(ref _rejected);
        return false;
    }

    private void Run()
    {
        foreach (Action upload in _pending.GetConsumingEnumerable())
        {
            if (_pending.IsAddingCompleted) { break; }
            upload();
        }
    }

    // Called only after all producers stop, on the native retirement thread.
    public void Dispose()
    {
        _pending.CompleteAdding();
        if (_worker.IsValueCreated) { _worker.Value.Join(); }
        _pending.Dispose();
    }
}
