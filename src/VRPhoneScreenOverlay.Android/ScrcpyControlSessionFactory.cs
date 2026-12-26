using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Android;

internal sealed class ScrcpyControlSessionFactory(
    AndroidConnectionService connection,
    ScrcpySessionLauncher launcher,
    IAndroidConnectionLogSink log, IPhoneClipboardSink? clipboard = null) : IAndroidControlSessionFactory
{
    private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(15);
    private readonly AndroidConnectionService _connection = connection;
    private readonly ScrcpySessionLauncher _launcher = launcher;
    private readonly IAndroidConnectionLogSink _log = log;

    public ValueTask<IAndroidControlSession> OpenAsync(string? deviceKey, CancellationToken cancellationToken) =>
        OpenCoreAsync(deviceKey, false, cancellationToken);

    public ValueTask<IAndroidControlSession> OpenDesktopAsync(string? deviceKey, CancellationToken cancellationToken) =>
        OpenCoreAsync(deviceKey, true, cancellationToken);

    private async ValueTask<IAndroidControlSession> OpenCoreAsync(
        string? deviceKey, bool desktopKeyboard,
        CancellationToken cancellationToken)
    {
        if (!_connection.TryResolveReadyDevice(deviceKey, out ResolvedAndroidDevice device))
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.ControlDeviceNotReady,
                "没有已授权且可用的安卓手机");
        }

        OperationDeadline deadline = OperationDeadline.Start(_startupTimeout);
        AndroidDisplaySize displaySize = await ReadDisplaySizeAsync(
                device,
                deadline,
                cancellationToken)
            .ConfigureAwait(false);
        AdbCommandResult rotation = await _launcher.RunDeviceCommandAsync(device, ["shell", "dumpsys", "-t", "1", "display"],
            TimeSpan.FromSeconds(1), deadline, "ANDROID_CONTROL_ROTATION_TIMEOUT", "手机旋转信息未能读取", cancellationToken).ConfigureAwait(false);
        (int? rotationValue, string rotationStatus) = rotation.Succeeded ? AndroidDisplayRotation.Parse(rotation.StandardOutput) : (null, "command-failed");
        displaySize = displaySize with { Rotation = rotationValue, RotationStatus = rotationStatus };
        ScrcpyTransportLease transport = await _launcher.LaunchAsync(
                new ScrcpySessionLaunchRequest(
                    device,
                    ScrcpySessionKind.Control,
                    arguments => AddServerOptions(arguments, clipboard is not null, desktopKeyboard),
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        try
        {
            ScrcpyControlProtocolWriter protocol = new(transport.Stream);
            _log.TryWrite(
                "control_connected",
                AndroidReasonCodes.ControlConnected,
                "独立手机控制通道已连接",
                device.DeviceKey);
            return new ScrcpyControlSession(
                device.DeviceKey,
                transport,
                protocol,
                displaySize,
                _log, clipboard);
        }
        catch
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<AndroidDisplaySize> ReadDisplaySizeAsync(
        ResolvedAndroidDevice device,
        OperationDeadline deadline,
        CancellationToken cancellationToken)
    {
        AdbCommandResult result = await _launcher.RunDeviceCommandAsync(
                device,
                ["shell", "wm", "size"],
                TimeSpan.FromSeconds(3),
                deadline,
                AndroidReasonCodes.ControlDisplaySizeTimeout,
                "读取手机原生显示尺寸超时",
                cancellationToken)
            .ConfigureAwait(false);
        if (result.TimedOut)
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.ControlDisplaySizeTimeout,
                "读取手机原生显示尺寸超时，未启动触控以避免坐标偏移")
            { CommandDiagnostic = result.Diagnostic };
        }

        if (!result.Succeeded ||
            !AndroidDisplaySize.TryParseWmSize(result.StandardOutput, out AndroidDisplaySize size))
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.ControlDisplaySizeFailed,
                "无法读取手机原生显示尺寸，未启动触控以避免坐标偏移")
            { CommandDiagnostic = result.Diagnostic };
        }

        _log.TryWrite(new AndroidConnectionLogEntry(
            DateTimeOffset.UtcNow,
            "control_display_size",
            AndroidReasonCodes.ControlDisplaySizeReady,
            $"手机触控使用原生显示尺寸 {size.Width}x{size.Height}",
            device.DeviceKey,
            VideoWidth: size.Width,
            VideoHeight: size.Height));
        return size;
    }

    internal static void AddServerOptions(List<string> arguments, bool clipboard, bool desktopKeyboard)
    {
        arguments.Add("video=false");
        arguments.Add("audio=false");
        arguments.Add("control=true");
        arguments.Add(desktopKeyboard ? "desktop_keyboard=true" : "desktop_keyboard=false");
        arguments.Add("tunnel_forward=true");
        arguments.Add(clipboard ? "clipboard_autosync=true" : "clipboard_autosync=false");
        arguments.Add("send_device_meta=false");
        arguments.Add("send_frame_meta=false");
        arguments.Add("send_stream_meta=false");
    }
}
