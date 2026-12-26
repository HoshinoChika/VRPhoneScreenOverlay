using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

// One video producer. Its owner drains it before clearing the texture or destroying
// the handle. Visibility changes may run concurrently with a blocked driver submission.
internal sealed class OpenVrPhoneVideoSurface(CVROverlay overlay, ulong handle) : IDisposable
{
    private readonly OpenVrRetainedVideoTexture _texture = new();
    private readonly object _state = new();
    private Action? _recovered;
    private bool _visible;

    private const string _bridgeKey = "phone-video-dx12";
    private D3D12OverlayBridge? _bridge;
    private readonly Func<Texture_t, EVROverlayError> _submitTexture = texture => overlay.SetOverlayTexture(handle, ref texture);

    public bool Submit(GpuVideoFrame frame, Action? recovery, bool useDx12 = false)
    {
        if (useDx12)
        {
            var source = frame.SourceTexture ?? throw new InvalidOperationException("DX12 source is missing.");
            try
            {
                if (_bridge is null)
                {
                    OpenVrRuntimeHost.Retirements.CheckAvailable(_bridgeKey);
                    _bridge = new D3D12OverlayBridge(source.Device);
                }
                if (!_bridge.Submit(source, _submitTexture)) { return false; }
            }
            catch (Exception error) when (error is SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.COMException or DllNotFoundException or EntryPointNotFoundException)
            { throw new OpenVrOverlayException("OPENVR_DX12_UNAVAILABLE", "当前显卡无法创建或传递 DX12 纹理", error); }
        }
        else
        {
            SubmitDx11(frame.NativeTexturePointer);
            ReleaseBridge();
        }
        NotifyVisible(recovery);
        return true;
    }

    private void SubmitDx11(nint pointer)
    {
        _texture.Update(pointer);
        Texture_t texture = new() { handle = pointer, eType = ETextureType.DirectX, eColorSpace = EColorSpace.Auto };
        var error = overlay.SetOverlayTexture(handle, ref texture);
        if (error != EVROverlayError.None)
        { throw new OpenVrOverlayException(OpenVrReasonCodes.OverlayTextureFailed, $"SteamVR 手机画面提交失败：{error}"); }
    }

    private void NotifyVisible(Action? recovery)
    {
        Action? notify;
        lock (_state)
        {
            if (recovery != null) { _recovered = recovery; }
            notify = _visible ? Interlocked.Exchange(ref _recovered, null) : null;
        }
        notify?.Invoke();
    }

    public void SetVisible(bool visible)
    {
        var error = visible ? overlay.ShowOverlay(handle) : overlay.HideOverlay(handle);
        if (error != EVROverlayError.None)
        { throw new OpenVrOverlayException(visible ? OpenVrReasonCodes.OverlayShowFailed : OpenVrReasonCodes.OverlayHideFailed, $"同步手机浮窗显示状态：{error}"); }
        Action? notify;
        lock (_state)
        {
            _visible = visible;
            notify = _visible ? Interlocked.Exchange(ref _recovered, null) : null;
        }
        notify?.Invoke();
    }

    public void Dispose()
    {
        // Full overlay teardown already runs on the bounded native retirement worker.
        _texture.Dispose();
        _bridge?.Dispose();
        _bridge = null;
    }

    public void Reset()
    {
        lock (_state) { _visible = false; _recovered = null; }
        _texture.Dispose();
        ReleaseBridge();
    }

    private void ReleaseBridge()
    {
        var bridge = _bridge;
        _bridge = null;
        if (bridge is null) { return; }
        if (!bridge.HasPendingWork) { bridge.Dispose(); return; }
        // The worker retains all textures and fences until GPU completion, even on timeout.
        Task? retirement = null;
        OpenVrRuntimeHost.Retirements.Run(_bridgeKey, ref retirement, bridge.Dispose, TimeSpan.FromSeconds(2));
    }
}
