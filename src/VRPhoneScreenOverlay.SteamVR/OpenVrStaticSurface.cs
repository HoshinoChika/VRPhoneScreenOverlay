using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

// A failed control refresh must not tear down the phone input poller. Keep the
// last submitted texture and retry failed uploads after one second. Production
// submits pixels on the group worker; visibility stays on the presentation path.
internal sealed class OpenVrStaticSurface(CVROverlay overlay, string key,
    Func<int, int, D3D11ControlTexture>? textureFactory = null, OpenVrSurfaceUploads? uploads = null) : IDisposable
{
    private ulong _handle;
    private bool _visible;
    private volatile bool _textureReady;
    private sealed record Pixels(byte[] Bytes, int Width, int Height, long Revision);
    private long _desiredRevision, _submittedRevision, _coalesced;
    internal long CoalescedUpdates => Interlocked.Read(ref _coalesced);
    internal bool IsShown => _visible;
    private readonly object _pixelsGate = new();
    private Pixels? _wanted;
    private byte[]? _spare;
    private bool _queued;
    private float _alpha = 1;
    private float _appliedWidth = float.NaN;
    private float _appliedAspect = float.NaN;
    private D3D11ControlTexture? _texture;
    private long _retryAfter;
    private long _hideRetryAfter;
    private long _failures;
    public long FailedUpdates => Interlocked.Read(ref _failures);
    public bool CanUpdatePixels => Environment.TickCount64 >= Volatile.Read(ref _retryAfter);

    public OpenVrControlFocus Focus { get; private set; }

    public bool SetPixels(byte[] pixels, int width, int height, OpenVrControlFocus focus = default, bool contentChanged = true)
    {
        if (!CanUpdatePixels) { return false; }
        if (uploads is null)
        {
            if (focus != default)
            {
                pixels = (byte[])pixels.Clone();
                focus.Paint(pixels, width);
            }
            if (!Upload(pixels, width, height)) { return false; }
            Focus = focus;
            return true;
        }
        lock (_pixelsGate)
        {
            if (_wanted is not null) { Interlocked.Increment(ref _coalesced); }
            byte[]? buffer = _wanted?.Bytes ?? _spare;
            _spare = null;
            if (buffer?.Length != pixels.Length) { buffer = new byte[pixels.Length]; }
            pixels.CopyTo(buffer, 0);
            focus.Paint(buffer, width);
            // A highlight does not change hit geometry or suspend picking during submission.
            if (contentChanged) { _desiredRevision++; }
            _wanted = new(buffer, width, height, _desiredRevision);
            if (!SchedulePending()) { return false; }
            Focus = focus;
            return true;
        }
    }

    private bool SchedulePending()
    {
        if (_queued || _wanted is null) { return true; }
        _queued = uploads!.Schedule(UploadPending);
        return _queued;
    }

    private void UploadPending()
    {
        Pixels request;
        lock (_pixelsGate)
        {
            request = _wanted!;
            _wanted = null;
            _queued = false;
        }
        try
        {
            if (Upload(request.Bytes, request.Width, request.Height))
            {
                Volatile.Write(ref _submittedRevision, request.Revision);
                lock (_pixelsGate) { _spare = request.Bytes; }
                return;
            }
        }
        catch (Exception)
        {
            // Keep unexpected adapter/interop failures on the upload worker bounded.
            Interlocked.Increment(ref _failures);
            Volatile.Write(ref _retryAfter, Environment.TickCount64 + 1000);
        }
        lock (_pixelsGate)
        {
            if (_wanted is null) { _wanted = request; }
            else { _spare = request.Bytes; }
        }
    }

    private bool Upload(byte[] pixels, int width, int height)
    {
        try
        {
            if (_handle == 0)
            {
                Check(overlay.CreateOverlay(key, "VRPhoneScreen Overlay controls", ref _handle));
                Check(overlay.SetOverlayInputMethod(_handle, VROverlayInputMethod.None));
            }
            _texture ??= (textureFactory ?? D3D11ControlTexture.CreateForSteamVr)(width, height);
            if (_texture.Width != width || _texture.Height != height)
            {
                throw new ArgumentException("Control surface dimensions must remain fixed.");
            }
            _texture.Update(pixels);
            Texture_t texture = new() { handle = _texture.NativePointer, eType = ETextureType.DirectX, eColorSpace = EColorSpace.Auto };
            Check(overlay.SetOverlayTexture(_handle, ref texture));
            _texture.FlushSubmission();
            _textureReady = true;
            return true;
        }
        catch (Exception exception) when (exception is SharpGenException or COMException or OpenVrOverlayException or InvalidOperationException)
        {
            Interlocked.Increment(ref _failures);
            Volatile.Write(ref _retryAfter, Environment.TickCount64 + 1000);
            return false;
        }
    }

    public bool Show(HmdMatrix34_t transform, float width, float texelAspect = 1f, float alpha = 1f)
    {
        _hideRetryAfter = 0; // A new show request supersedes a pending hide.
        if (uploads is not null && Volatile.Read(ref _wanted) is not null && CanUpdatePixels)
        {
            lock (_pixelsGate) { SchedulePending(); }
        }
        if (!_textureReady || (!_visible && !ContentCurrent)) { return false; }
        if (!CanUpdatePixels) { return _visible && ContentCurrent; }
        try
        {
            alpha = Math.Clamp(alpha, 0, 1);
            if (_alpha != alpha)
            {
                Check(overlay.SetOverlayAlpha(_handle, alpha));
                _alpha = alpha;
            }
            if (_appliedWidth != width)
            {
                Check(overlay.SetOverlayWidthInMeters(_handle, width));
                _appliedWidth = width;
            }
            if (_appliedAspect != texelAspect)
            {
                Check(overlay.SetOverlayTexelAspect(_handle, texelAspect));
                _appliedAspect = texelAspect;
            }
            Check(overlay.SetOverlayTransformAbsolute(_handle,
                ETrackingUniverseOrigin.TrackingUniverseStanding, ref transform));
            if (!_visible)
            {
                Check(overlay.ShowOverlay(_handle));
                _visible = true;
            }
            return ContentCurrent;
        }
        catch (OpenVrOverlayException)
        {
            Interlocked.Increment(ref _failures);
            Volatile.Write(ref _retryAfter, Environment.TickCount64 + 1000);
            return _visible && ContentCurrent;
        }
    }

    private bool ContentCurrent => uploads is null || Volatile.Read(ref _submittedRevision) == _desiredRevision;

    public void Hide()
    {
        if (!_visible || Environment.TickCount64 < _hideRetryAfter) { return; }
        if (overlay.HideOverlay(_handle) == EVROverlayError.None)
        {
            _visible = false;
            _hideRetryAfter = 0;
        }
        else
        {
            Interlocked.Increment(ref _failures);
            _hideRetryAfter = Environment.TickCount64 + 1000;
        }
    }

    public void Dispose()
    {
        Hide();
        if (_handle != 0)
        {
            _ = overlay.ClearOverlayTexture(_handle);
            _ = overlay.DestroyOverlay(_handle);
            _handle = 0;
            _appliedWidth = _appliedAspect = float.NaN;
            _alpha = 1;
            _visible = false;
        }
        _textureReady = false;
        _texture?.Dispose();
        _texture = null;
    }

    private static void Check(EVROverlayError error)
    {
        if (error != EVROverlayError.None)
        {
            throw new OpenVrOverlayException("OPENVR_STATIC_SURFACE_FAILED", "SteamVR 附属浮窗暂时不可用");
        }
    }
}
