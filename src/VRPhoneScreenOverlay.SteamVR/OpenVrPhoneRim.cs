using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal sealed class OpenVrPhoneRim(CVROverlay overlay, Func<int, int, D3D11ControlTexture>? textureFactory = null, OpenVrSurfaceUploads? uploads = null) : IDisposable
{
    private readonly OpenVrStaticSurface _rim = new(overlay, "io.github.vrphonescreen.overlay.phone.rim", textureFactory, uploads);
    private float _paintedAspect;
    private bool _paintedClassic;

    public void Update(bool visible, HmdMatrix34_t front, float width, float aspect, bool classic = false)
    {
        if (!visible) { _rim.Hide(); return; }
        if ((_paintedAspect != aspect || _paintedClassic != classic) && _rim.CanUpdatePixels &&
            _rim.SetPixels(OpenVrPhoneShellGeometry.Pixels(aspect, classic), OpenVrPhoneShellGeometry.TextureSize, OpenVrPhoneShellGeometry.TextureSize))
        {
            _paintedAspect = aspect;
            _paintedClassic = classic;
        }
        var outer = OpenVrPhoneShellGeometry.OuterSize(width, aspect, classic);
        HmdMatrix34_t behind = OpenVrTransformMath.Identity();
        behind.m11 = -0.00025f;
        _rim.Show(OpenVrTransformMath.Multiply(front, behind), outer.Width, outer.Aspect);
    }

    public void Dispose() => _rim.Dispose();
}
