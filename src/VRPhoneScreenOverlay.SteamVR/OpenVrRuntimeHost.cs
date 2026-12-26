using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrRuntimeHost
{
    internal static OpenVrRegistrationGate RegistrationGate { get; } = new();
    private static object Gate => RegistrationGate.SyncRoot;
    private static readonly OpenVrActionUpdateCoordinator _actionUpdates = new();
    private static readonly OpenVrRuntimeEvents _events = new();
    private static CVRSystem? _system;
    private static int _consumers;

    // A blocked upload or preview outlives its caller. Keep the runtime alive
    // until that native owner has actually finished its last cleanup call.
    internal static IDisposable AcquireConsumer()
    {
        lock (Gate) { Interlocked.Increment(ref _consumers); }
        return new Consumer();
    }

    private sealed class Consumer : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) { Interlocked.Decrement(ref _consumers); }
        }
    }

    private static void CheckIdle()
    {
        if (Volatile.Read(ref _consumers) != 0)
        { throw OpenVrNativeRetirement.Pending(); }
    }
    private static bool _actionManifestSubmitted;

    internal static OpenVrNativeRetirement Retirements { get; } = new();
    internal static object MotionWrites { get; } = new();
    // Only serializes handoff of UpdateActionState between standalone and phone input.
    // Acquire before ApiGate. Preview writes, restore and GPU work never take it.
    internal static object InputHandoff { get; } = new();
    internal static object ApiGate => Gate;
    internal static CVRSystem? CurrentSystem => _system;

    internal static OpenVrActionUpdateCoordinator ActionUpdates => _actionUpdates;
    internal static OpenVrRuntimeEvents Events => _events;

    public static CVRSystem GetOrStart(ref EVRInitError initializationError)
    {
        lock (Gate)
        {
            if (_system is not null)
            {
                initializationError = EVRInitError.None;
                return _system;
            }

            if (RegistrationGate.Active)
            {
                initializationError = EVRInitError.IPC_NamespaceUnavailable;
                return null!;
            }

            // Overlay initialization may launch SteamVR. Never invoke it while the
            // runtime is absent; the existing worker retries after SteamVR starts.
            if (!OpenVrRuntimeAvailability.IsRunning())
            {
                initializationError = EVRInitError.Init_NoServerForBackgroundApp;
                return null!;
            }

            if (!OpenVrRuntimeAvailability.IsNamespaceAvailable())
            {
                initializationError = EVRInitError.IPC_NamespaceUnavailable;
                return null!;
            }

            CVRSystem system = OpenVR.Init(
                ref initializationError,
                EVRApplicationType.VRApplication_Overlay);
            if (initializationError == EVRInitError.None)
            {
                _system = system;
            }

            return system;
        }
    }

    public static EVRInputError EnsureActionManifestSubmitted()
    {
        lock (Gate)
        {
            if (_actionManifestSubmitted)
            {
                return EVRInputError.None;
            }

            if (RegistrationGate.Active) { return EVRInputError.InvalidHandle; }
            EVRInputError error = OpenVrInputManifest.RegisterAndSubmit();
            if (error is EVRInputError.None or EVRInputError.IPCError)
            {
                _actionManifestSubmitted = true;

            }

            return error;
        }
    }

    public static void Shutdown()
    {
        CheckIdle();
        lock (Gate)
        {
            CheckIdle();
            if (_system is null)
            {
                return;
            }

            OpenVR.Shutdown();
            _system = null;
            _actionManifestSubmitted = false;
            _events.Reset();
        }
    }
}
