using System.Diagnostics;
using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.Session;

internal sealed class HarmonyPhoneVideo(string key, HarmonyVideo bridge, Action<HarmonyPhoneVideo> closed,
    CancellationToken epoch) : IAndroidVideoSession, IVideoDependencyRecovery
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // Single reader. At most one configuration and its associated picture remain after a read.
    private readonly Queue<(AndroidVideoStreamItemKind Kind, byte[] Payload, bool Key)> _pending = new(3);
    private (int Width, int Height) _size;
    private long _recoveryAt;
    private bool _awaitingRestart;
    private readonly object _closeGate = new();
    private Task? _closing;
    public async ValueTask RecoverKeyFrameAsync(CancellationToken cancellationToken)
    {
        if (_recoveryAt != 0) { return; }
        _recoveryAt = Stopwatch.GetTimestamp();
        _awaitingRestart = true;
        await bridge.WriteAsync(6, 0, 0, cancellationToken).ConfigureAwait(false);
    }
    private readonly SemaphoreSlim _geometryGate = new(1, 1);
    private long _dimensions;
    private long _revision;
    internal long GeometryRevision => Interlocked.Read(ref _revision);
    internal async ValueTask<bool> WriteControlAsync(byte command, int x, int y, int width, int height, CancellationToken token)
    {
        await _geometryGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (command is 1 or 2 && !MatchesDimensions(width, height)) { return false; }
            await bridge.WriteAsync(command, x, y, token).ConfigureAwait(false);
            return true;
        }
        finally { _geometryGate.Release(); }
    }
    internal bool MatchesDimensions(int width, int height) => Volatile.Read(ref _dimensions) == ((long)width << 32 | (uint)height);
    public string DeviceKey => key;
    public string DeviceName => "HarmonyOS";
    public AndroidVideoCodec Codec => AndroidVideoCodec.H264;
    public async ValueTask<AndroidVideoStreamItem> ReadNextAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(epoch, cancellationToken);
        while (_pending.Count == 0)
        {
            if (_recoveryAt != 0)
            {
                var remaining = TimeSpan.FromSeconds(12) - Stopwatch.GetElapsedTime(_recoveryAt);
                if (remaining <= TimeSpan.Zero) { throw new IOException("HARMONY_KEYFRAME_TIMEOUT"); }
                linked.CancelAfter(remaining);
            }
            var frame = await bridge.ReadAsync(linked.Token).ConfigureAwait(false);
            if (_awaitingRestart)
            {
                if (frame.Payload.Length == 0) { _awaitingRestart = false; _size = default; }
                continue;
            }
            if (frame.KeyFrame && frame.HasPicture) { _recoveryAt = 0; }
            if (frame.Configuration != null)
            {
                await _geometryGate.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    if (_size != default)
                    { await bridge.WriteAsync(7, 0, 0, linked.Token).ConfigureAwait(false); }
                    _size = (frame.Width, frame.Height);
                    Volatile.Write(ref _dimensions, (long)frame.Width << 32 | (uint)frame.Height);
                    Interlocked.Increment(ref _revision);
                }
                finally { _geometryGate.Release(); }
                _pending.Enqueue((AndroidVideoStreamItemKind.Session, [], false));
                _pending.Enqueue((AndroidVideoStreamItemKind.Configuration, frame.Configuration, false));
            }
            if (frame.HasPicture && _size.Width > 0) { _pending.Enqueue((AndroidVideoStreamItemKind.Media, frame.Payload, frame.KeyFrame)); }
        }
        linked.Token.ThrowIfCancellationRequested();
        var item = _pending.Dequeue();
        return Item(item.Kind, item.Payload, item.Key);
    }
    private AndroidVideoStreamItem Item(AndroidVideoStreamItemKind kind, byte[] bytes, bool keyFrame) =>
        new(kind, _size.Width, _size.Height, false, _clock.Elapsed.Ticks / 10, keyFrame, bytes, null);
    public ValueTask DisposeAsync()
    {
        lock (_closeGate) { return new(_closing ??= CloseAsync()); }
    }
    private async Task CloseAsync()
    {
        try { await bridge.DisposeAsync().ConfigureAwait(false); }
        finally { closed(this); }
    }
}
