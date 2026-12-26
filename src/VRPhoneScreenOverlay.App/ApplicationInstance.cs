namespace VRPhoneScreenOverlay.App;

internal sealed class ApplicationInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _exiting;

    private ApplicationInstance(Mutex mutex, string name)
    {
        _mutex = mutex;
        _exiting = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".exiting");
        _exiting.Reset();
    }

    internal void MarkExiting() => _exiting.Set();

    internal static ApplicationInstance? TryAcquire(string name = @"Local\VRPhoneScreenOverlay.Application.v1",
        bool waitForCommittedExit = false)
    {
        var mutex = new Mutex(false, name);
        bool acquired = false;
        try
        {
            acquired = Wait(0);
            if (!acquired && waitForCommittedExit && EventWaitHandle.TryOpenExisting(name + ".exiting", out var exiting))
            {
                using (exiting)
                {
                    // A normal relaunch during committed shutdown gets the same mutex
                    // after exit (including watchdog termination). Healthy duplicates
                    // and diagnostic/helper launches retain the immediate rejection.
                    long deadline = Environment.TickCount64 + 28000;
                    while (!acquired && exiting.WaitOne(0) && Environment.TickCount64 < deadline)
                    { acquired = Wait(100); }
                }
            }
            // The former owner may have exited between the initial probe and
            // opening its signal. Recheck before rejecting the interactive launch.
            if (!acquired && waitForCommittedExit) { acquired = Wait(0); }
            if (acquired) { return new ApplicationInstance(mutex, name); }
            mutex.Dispose();
            return null;
        }
        catch
        {
            if (acquired) { mutex.ReleaseMutex(); }
            mutex.Dispose();
            throw;
        }

        bool Wait(int milliseconds)
        {
            try { return mutex.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }
        }
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _exiting.Dispose();
        _mutex.Dispose();
    }
}
