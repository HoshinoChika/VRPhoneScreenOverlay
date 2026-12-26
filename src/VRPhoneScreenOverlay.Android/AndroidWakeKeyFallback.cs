using System.ComponentModel;

namespace VRPhoneScreenOverlay.Android;

internal sealed class AndroidWakeKeyFallback(string deviceKey, IAndroidConnectionLogSink log,
    Func<CancellationToken, ValueTask<AdbCommandResult>> sendWakeKey)
{
    private bool _permissionDenied;

    internal async ValueTask SendAsync(CancellationToken cancellationToken)
    {
        if (_permissionDenied) { return; }
        try
        {
            AdbCommandResult result = await sendWakeKey(cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                _permissionDenied = result.Diagnostic?.ErrorCategory == "input-permission-denied";
                log.TryWrite(new AndroidConnectionLogEntry(
                    DateTimeOffset.UtcNow,
                    "control_wake_fallback",
                    result.TimedOut
                        ? AndroidReasonCodes.WakeKeyTimeout
                        : AndroidReasonCodes.WakeKeyFailed,
                    "scrcpy 唤醒指令已发送，但 Android 唤醒键发送失败",
                    deviceKey,
                    DurationMilliseconds: (long)result.Duration.TotalMilliseconds)
                { AdbCommand = result.Diagnostic });
            }
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or AndroidConnectionException or Win32Exception)
        {
            log.TryWrite(new AndroidConnectionLogEntry(
                DateTimeOffset.UtcNow,
                "control_wake_fallback",
                AndroidReasonCodes.WakeKeyFailed,
                "scrcpy 唤醒指令已发送，但 Android 唤醒键发送失败",
                deviceKey)
            {
                AdbCommand = AdbDiagnosticPolicy.Describe(["shell", "input", "keyevent"], "wake-fallback") with
                { ExceptionType = exception.GetType().FullName, HResult = exception.HResult, ErrorCategory = "wake-fallback-failed" }
            });
        }
    }
}
