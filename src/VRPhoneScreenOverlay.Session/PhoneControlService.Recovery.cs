using System.Diagnostics;
using System.Net.Sockets;
using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Input;

namespace VRPhoneScreenOverlay.Session;

internal enum ControlFailureKind { Other, Transient, PermissionDenied }

public sealed partial class PhoneControlService
{
    // One worker per Android VR session, owned and joined by the media coordinator.
    // Fault notifications coalesce into one completion for the current attempt.
    private bool _vrConnectionManaged;

    private static ControlFailureKind ClassifyFailure(Exception error)
    {
        bool transient = false;
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is AndroidConnectionException { CommandDiagnostic.ErrorCategory: "input-permission-denied" })
            { return ControlFailureKind.PermissionDenied; }
            if (cause is IOException or SocketException or TimeoutException ||
                cause is InputDispatchException { ReasonCode: "PHONE_INPUT_SEND_TIMEOUT" } ||
                cause is AndroidConnectionException android && (android.ReasonCode.EndsWith("_TIMEOUT", StringComparison.Ordinal) ||
                    android.ReasonCode is "ANDROID_CONTROL_FORWARD_FAILED" or AndroidReasonCodes.ControlWriteFailed or
                        AndroidReasonCodes.ControlChannelAborted or AndroidReasonCodes.ControlServerExited))
            { transient = true; }
        }
        return transient ? ControlFailureKind.Transient : ControlFailureKind.Other;
    }

    public async ValueTask RunAndroidVrConnectionAsync(string deviceKey, CancellationToken token)
    {
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        int retries = 0;
        while (!token.IsCancellationRequested)
        {
            TaskCompletionSource<PhoneControlSnapshot> fault = new(TaskCreationOptions.RunContinuationsAsynchronously);
            int readyObserved = 0;
            void OnStateChanged(object? sender, PhoneControlChangedEventArgs change)
            {
                if (change.Snapshot.DeviceKey != deviceKey) { return; }
                if (change.Snapshot.State == PhoneControlState.Ready) { Volatile.Write(ref readyObserved, 1); }
                if (Volatile.Read(ref readyObserved) != 0 && change.Snapshot.State == PhoneControlState.Faulted)
                { fault.TrySetResult(change.Snapshot); }
            }

            ControlFailureKind failureKind;
            StateChanged += OnStateChanged;
            try
            {
                await StartCoreAsync(deviceKey, null, recovering: false, token, managed: true).ConfigureAwait(false);
                // Start may reuse an already-ready connection without emitting a new Ready event.
                Volatile.Write(ref readyObserved, 1);
                if (Snapshot is { State: PhoneControlState.Faulted } current && current.DeviceKey == deviceKey)
                { fault.TrySetResult(current); }
                long readyAt = Stopwatch.GetTimestamp();
                PhoneControlSnapshot failed = await fault.Task.WaitAsync(token).ConfigureAwait(false);
                failureKind = failed.FailureKind;
                if (Stopwatch.GetElapsedTime(readyAt) >= TimeSpan.FromMinutes(1)) { retries = 0; }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                Exception cause = error.InnerException ?? error;
                failureKind = ClassifyFailure(error);
                _log.TryWrite("control_recovery", cause is AndroidConnectionException failure ? failure.ReasonCode :
                    PhoneReasonCodes.ControlStartFailed, "手机控制通道启动失败", deviceKey);
            }
            finally { StateChanged -= OnStateChanged; }

            token.ThrowIfCancellationRequested();
            bool transient = failureKind == ControlFailureKind.Transient;
            if (!transient || retries == 2)
            {
                string reason = transient ? PhoneReasonCodes.ControlRecoveryExhausted : PhoneReasonCodes.ControlRecoveryUnavailable;
                string message = failureKind == ControlFailureKind.PermissionDenied ? InputPermissionDeniedMessage :
                    "手机控制不可用，可重新打开浮窗再试";
                Publish(Snapshot with { State = PhoneControlState.Faulted, DeviceKey = deviceKey, ReasonCode = reason, Message = message, FailureKind = failureKind });
                _log.TryWrite("control_recovery", reason, message, deviceKey);
                return;
            }
            retries++;
            string retryMessage = $"正在重试手机控制（{retries}/2）";
            Publish(Snapshot with { State = PhoneControlState.Starting, ReasonCode = PhoneReasonCodes.ControlReconnecting, Message = retryMessage });
            _log.TryWrite("control_recovery", PhoneReasonCodes.ControlReconnecting, retryMessage, deviceKey);
            await Task.Delay(TimeSpan.FromSeconds(retries == 1 ? 1 : 3), token).ConfigureAwait(false);
        }
    }
}
