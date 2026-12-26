using System.Diagnostics;
using System.Globalization;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Android;

internal sealed class ScrcpyVideoSessionFactory(
    AndroidConnectionService connection,
    ScrcpySessionLauncher launcher,
    IAndroidConnectionLogSink log) : IAndroidVideoSessionFactory
{
    private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(15);
    private readonly AndroidConnectionService _connection = connection;
    private readonly ScrcpySessionLauncher _launcher = launcher;
    private readonly IAndroidConnectionLogSink _log = log;

    public async ValueTask<(int Width, int Height)?> ReadDisplaySizeAsync(string? deviceKey, CancellationToken token)
    {
        if (!_connection.TryResolveReadyDevice(deviceKey, out ResolvedAndroidDevice device))
        { throw new AndroidConnectionException(AndroidReasonCodes.VideoDeviceNotReady, "没有已授权且可用的安卓手机"); }
        TimeSpan timeout = TimeSpan.FromSeconds(1);
        AndroidDisplaySize size = default;
        try
        {
            AdbCommandResult result = await _launcher.RunDeviceCommandAsync(device, ["shell", "wm", "size"],
                timeout, OperationDeadline.Start(timeout), "ANDROID_VIDEO_SIZE_TIMEOUT", "读取视频显示尺寸超时", token).ConfigureAwait(false);
            if (result.Succeeded && AndroidDisplaySize.TryParseWmSize(result.StandardOutput, out var parsed)) { size = parsed; }
        }
        catch (AndroidConnectionException) when (!token.IsCancellationRequested)
        {
            // An optional metadata read can fail even when the encoder is available.
            // The normal video open still validates its own ADB transport.
        }
        token.ThrowIfCancellationRequested();
        if (!_connection.TryResolveReadyDevice(device.DeviceKey, out var current) || current.SessionEpoch != device.SessionEpoch)
        { throw new AndroidConnectionException(AndroidReasonCodes.VideoDeviceNotReady, "没有已授权且可用的安卓手机"); }
        return (size.Width, size.Height);
    }

    public async ValueTask<IAndroidVideoSession> OpenAsync(
        string? deviceKey,
        AndroidVideoOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!_connection.TryResolveReadyDevice(deviceKey, out ResolvedAndroidDevice device))
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.VideoDeviceNotReady,
                "没有已授权且可用的安卓手机");
        }

        OperationDeadline deadline = OperationDeadline.Start(_startupTimeout);
        if (options.PowerOnDevice)
        {
            await WakeDeviceBeforeVideoAsync(device, deadline, cancellationToken)
                .ConfigureAwait(false);
        }

        AndroidVideoClockSynchronizer? videoClock = await TrySynchronizeVideoClockAsync(
                device,
                deadline,
                cancellationToken)
            .ConfigureAwait(false);

        ScrcpyTransportLease transport = await _launcher.LaunchAsync(
                new ScrcpySessionLaunchRequest(
                    device,
                    ScrcpySessionKind.Video,
                    arguments => AddServerOptions(arguments, options),
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        try
        {
            ScrcpyVideoProtocolReader protocol = new(transport.Stream);
            ScrcpyVideoHandshake handshake = await ReadHandshakeAsync(
                    protocol,
                    deadline,
                    cancellationToken)
                .ConfigureAwait(false);
            _log.TryWrite(
                "video_connected",
                AndroidReasonCodes.VideoConnected,
                $"手机编码视频流已连接，编码 {handshake.Codec}",
                device.DeviceKey);
            return new ScrcpyVideoSession(
                device.DeviceKey,
                handshake.DeviceName,
                handshake.Codec,
                transport,
                protocol,
                videoClock,
                token => TrySynchronizeVideoClockAsync(device, OperationDeadline.Start(TimeSpan.FromSeconds(5)),
                    token, TimeSpan.FromSeconds(3)),
                _log);
        }
        catch
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<AndroidVideoClockSynchronizer?> TrySynchronizeVideoClockAsync(
        ResolvedAndroidDevice device,
        OperationDeadline deadline,
        CancellationToken cancellationToken,
        TimeSpan? logcatTimeout = null)
    {
        string marker = $"vps-{Guid.NewGuid():N}";
        long startedTimestamp = Stopwatch.GetTimestamp();
        string failureStage = "marker-command";
        try
        {
            AdbCommandResult markerResult = await _launcher.RunDeviceCommandAsync(
                    device,
                    ["shell", "log", "-t", "VRPhoneScreenClock", marker],
                    TimeSpan.FromSeconds(1),
                    deadline,
                    AndroidReasonCodes.VideoClockSyncTimeout,
                    "同步手机视频时钟超时",
                    cancellationToken)
                .ConfigureAwait(false);
            long completedTimestamp = Stopwatch.GetTimestamp();
            if (!markerResult.Succeeded)
            {
                return LogVideoClockUnavailable(device.DeviceKey, failureStage);
            }

            failureStage = "logcat-command";
            // Filter the unique marker before limiting output; a busy global tail can lose it.
            AdbCommandResult logcat = await _launcher.RunDeviceCommandAsync(
                    device,
                    [
                        "shell",
                        "logcat",
                        "-v",
                        "threadtime",
                        "-v",
                        "monotonic",
                        "-v",
                        "usec",
                        "-d",
                        "-e",
                        marker,
                        "-m",
                        "1",
                        "-s",
                        "VRPhoneScreenClock:I",
                        "*:S",
                    ],
                    logcatTimeout ?? TimeSpan.FromSeconds(1),
                    deadline,
                    AndroidReasonCodes.VideoClockSyncTimeout,
                    "同步手机视频时钟超时",
                    cancellationToken)
                .ConfigureAwait(false);
            failureStage = logcat.Succeeded ? "marker-or-clock-format" : "logcat-command";
            if (logcat.Succeeded && TryReadMonotonicSeconds(
                    logcat.StandardOutput,
                    marker,
                    out string monotonicSeconds) &&
                AndroidVideoClockSynchronizer.TryCreate(
                    monotonicSeconds,
                    startedTimestamp,
                    completedTimestamp,
                    out AndroidVideoClockSynchronizer? synchronizer))
            {
                _log.TryWrite(
                    "video_clock_synchronized",
                    AndroidReasonCodes.VideoClockSynchronized,
                    $"手机视频时钟已同步，往返 {synchronizer!.RoundTripDuration.TotalMilliseconds:F0} ms",
                    device.DeviceKey);
                return synchronizer;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AndroidConnectionException)
        {
        }

        return LogVideoClockUnavailable(device.DeviceKey, failureStage);
    }

    private AndroidVideoClockSynchronizer? LogVideoClockUnavailable(string deviceKey, string stage)
    {
        _log.TryWrite(
            "video_clock_unavailable",
            AndroidReasonCodes.VideoClockUnavailable,
            $"手机视频时钟暂不可同步，延迟数据不可用；阶段={stage}",
            deviceKey);
        return null;
    }

    internal static bool TryReadMonotonicSeconds(
        string logcatOutput,
        string marker,
        out string monotonicSeconds)
    {
        foreach (string line in logcatOutput.Split(['\r', '\n']))
        {
            if (!line.Contains(marker, StringComparison.Ordinal))
            {
                continue;
            }

            // Monotonic threadtime starts with seconds. Never mistake a PID or TID
            // for the device clock when a vendor returns a different format.
            string[] parts = line.Split([' ', '\t', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0].Contains('.', StringComparison.Ordinal) &&
                double.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                    out double value) && double.IsFinite(value) && value > 0)
            {
                monotonicSeconds = parts[0];
                return true;
            }
        }

        monotonicSeconds = string.Empty;
        return false;
    }

    private async ValueTask WakeDeviceBeforeVideoAsync(
        ResolvedAndroidDevice device,
        OperationDeadline deadline,
        CancellationToken cancellationToken)
    {
        AdbCommandResult wake = await _launcher.RunDeviceCommandAsync(
                device,
                ["shell", "input", "keyevent", "224"],
                TimeSpan.FromSeconds(2),
                deadline,
                AndroidReasonCodes.VideoWakeTimeout,
                "启动视频前唤醒手机超时",
                cancellationToken)
            .ConfigureAwait(false);
        if (!wake.Succeeded)
        {
            _log.TryWrite(
                "video_wake_failed",
                wake.TimedOut ? AndroidReasonCodes.VideoWakeTimeout : AndroidReasonCodes.VideoWakeFailed,
                "启动视频前唤醒手机失败，将继续尝试建立视频链路",
                device.DeviceKey);
            return;
        }

        _log.TryWrite(
            "video_wake_sent",
            AndroidReasonCodes.VideoWakeSent,
            "启动视频前已发送手机唤醒指令",
            device.DeviceKey);
        TimeSpan wakeSettleDelay = deadline.GetRemainingUpTo(TimeSpan.FromMilliseconds(300));
        if (wakeSettleDelay > TimeSpan.Zero)
        {
            await Task.Delay(wakeSettleDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<ScrcpyVideoHandshake> ReadHandshakeAsync(
        ScrcpyVideoProtocolReader protocol,
        OperationDeadline deadline,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadlineSource =
            deadline.CreateCancellationSource(cancellationToken);
        try
        {
            return await protocol.ReadHandshakeAsync(deadlineSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.VideoHandshakeTimeout,
                "等待手机视频协议握手超时");
        }
    }

    internal static void AddServerOptions(List<string> arguments, AndroidVideoOptions options)
    {
        arguments.Add("video_codec=h264");
        arguments.Add($"video_bit_rate={options.VideoBitrateBitsPerSecond.ToString(CultureInfo.InvariantCulture)}");
        arguments.Add("audio=false");
        arguments.Add($"max_fps={options.MaximumFramesPerSecond.ToString(CultureInfo.InvariantCulture)}");
        arguments.Add("tunnel_forward=true");
        arguments.Add("control=false");
        arguments.Add("clipboard_autosync=false");
        if (options.MaximumSize > 0) { arguments.Add($"max_size={options.MaximumSize.ToString(CultureInfo.InvariantCulture)}"); }
        if (!options.PowerOnDevice) { arguments.Add("power_on=false"); }
    }
}
