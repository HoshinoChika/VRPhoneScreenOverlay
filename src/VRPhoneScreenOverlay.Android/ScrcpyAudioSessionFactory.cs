using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Android;

internal sealed class ScrcpyAudioSessionFactory(
    AndroidConnectionService connection,
    ScrcpySessionLauncher launcher,
    IAndroidConnectionLogSink log) : IAndroidAudioSessionFactory
{
    private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(15);
    private readonly AndroidConnectionService _connection = connection;
    private readonly ScrcpySessionLauncher _launcher = launcher;
    private readonly IAndroidConnectionLogSink _log = log;

    public async ValueTask<IAndroidAudioSession> OpenAsync(
        string? deviceKey,
        AndroidAudioOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Codec != AndroidAudioCodec.Opus)
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.AudioCodecUnsupported,
                "当前版本只启用低延迟 Opus 音频");
        }

        if (!_connection.TryResolveReadyDevice(deviceKey, out ResolvedAndroidDevice device))
        {
            throw new AndroidConnectionException(
                AndroidReasonCodes.AudioDeviceNotReady,
                "没有已授权且可用的安卓手机");
        }

        AndroidDeviceDetails? details = _connection.Snapshot.SelectedDevice;
        AndroidCapability audioCapability = details?.Capabilities.InternalAudio ??
            AndroidDeviceCapabilities.Unknown.InternalAudio;
        if (audioCapability.State == AndroidCapabilityState.Unavailable)
        {
            throw new AndroidConnectionException(audioCapability.ReasonCode, audioCapability.Message);
        }

        OperationDeadline deadline = OperationDeadline.Start(_startupTimeout);
        ScrcpyTransportLease transport = await _launcher.LaunchAsync(
                new ScrcpySessionLaunchRequest(
                    device,
                    ScrcpySessionKind.Audio,
                    arguments => AddServerOptions(arguments, options),
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        try
        {
            ScrcpyAudioProtocolReader protocol = new(transport.Stream);
            ScrcpyAudioHandshake handshake = await ReadHandshakeAsync(
                    protocol,
                    deadline,
                    cancellationToken)
                .ConfigureAwait(false);
            _log.TryWrite(
                "audio_connected",
                AndroidReasonCodes.AudioConnected,
                $"手机内部音频流已连接，编码 {handshake.Codec}",
                device.DeviceKey);
            return new ScrcpyAudioSession(
                device.DeviceKey,
                handshake.DeviceName,
                handshake.Codec,
                transport,
                protocol,
                _log);
        }
        catch
        {
            await transport.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async ValueTask<ScrcpyAudioHandshake> ReadHandshakeAsync(
        ScrcpyAudioProtocolReader protocol,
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
                AndroidReasonCodes.AudioHandshakeTimeout,
                "等待手机音频协议握手超时");
        }
    }

    internal static void AddServerOptions(List<string> arguments, AndroidAudioOptions options)
    {
        arguments.Add("video=false");
        arguments.Add("audio=true");
        arguments.Add("audio_codec=opus");
        arguments.Add("audio_source=output");
        arguments.Add("control=false");
        arguments.Add("clipboard_autosync=false");
        arguments.Add("tunnel_forward=true");
        if (!options.PowerOnDevice) { arguments.Add("power_on=false"); }
    }
}
