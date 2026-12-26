using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal sealed class OpenVrClipboardView(CVROverlay overlay, Func<int, int, D3D11ControlTexture>? textureFactory = null, OpenVrSurfaceUploads? uploads = null) : IDisposable
{
    private readonly OpenVrStaticSurface _button = new(overlay, "io.github.vrphonescreen.overlay.phone.clipboard-button", textureFactory, uploads);
    private readonly OpenVrStaticSurface _panel = new(overlay, "io.github.vrphonescreen.overlay.phone.clipboard-panel", textureFactory, uploads);
    private HmdMatrix34_t _buttonPose;
    private HmdMatrix34_t _panelPose;
    private bool _buttonUploaded;
    private bool _paintedEnabled;
    private bool _buttonVisible;
    private bool _panelVisible;
    private ClipboardPanelFrame? _painted;
    public void Render(OpenVrPhoneMenuState state, HmdMatrix34_t root, float width, float aspect)
    {
        if (!state.ControlsVisible || state.Clipboard is null) { Hide(); return; }
        var buttonFocus = state.Focus(OpenVrPhoneSurface.ClipboardButton);
        if ((!_buttonUploaded || buttonFocus != _button.Focus || _paintedEnabled != state.PhoneConnected) && _button.CanUpdatePixels)
        {
            bool enabled = state.PhoneConnected;
            _buttonUploaded = _button.SetPixels(enabled ? ButtonPixels() : OpenVrDisabledIcon.Create(ButtonPixels()), 64, 64, buttonFocus, !_buttonUploaded || enabled != _paintedEnabled);
            if (_buttonUploaded) { _paintedEnabled = enabled; }
        }
        _buttonPose = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.ClipboardButton, root, width, aspect, state.ClassicShell);
        _buttonVisible = _button.Show(_buttonPose, OpenVrPhoneMenuLayout.DotWidth);
        ClipboardPanelFrame? next = state.Clipboard.Frame;
        var textFocus = state.Focus(OpenVrPhoneSurface.ClipboardPanel);
        if (state.ClipboardVisible && next is not null && (next != _painted || textFocus != _panel.Focus) && _panel.CanUpdatePixels &&
            _panel.SetPixels(next.Pixels, OpenVrTranslationChannel.Width, OpenVrTranslationChannel.Height, textFocus, next != _painted)) { _painted = next; }
        _panelPose = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.ClipboardPanel, root, width, aspect, state.ClassicShell);
        _panelVisible = state.ClipboardVisible && next == _painted && _panel.Show(_panelPose, OpenVrTranslationChannel.WidthMeters);
        if (!state.ClipboardVisible) { _panel.Hide(); }
    }
    public bool TryPick(HmdMatrix34_t pointer, out OpenVrPhoneMenuHit hit, bool captured = false)
    {
        hit = default;
        if (_buttonVisible && OpenVrPhoneMenuLayout.TryIntersect(pointer, _buttonPose, OpenVrPhoneMenuLayout.DotWidth, 1, out var button))
        { hit = new(OpenVrMenuTarget.ClipboardToggle, 0, button, OpenVrPhoneSurface.ClipboardButton); return true; }
        if ((_panelVisible || captured && _panel.IsShown) && OpenVrPhoneMenuLayout.TryIntersect(pointer, _panelPose,
            OpenVrTranslationChannel.WidthMeters, OpenVrTranslationChannel.Aspect, out var panel))
        {
            int x = (int)(panel.vUVs.v0 * OpenVrTranslationChannel.Width);
            int y = (int)((1 - panel.vUVs.v1) * OpenVrTranslationChannel.Height);
            if (!VRPhoneScreenOverlay.Presentation.RoundedPanelGeometry.Contains(x, y, OpenVrTranslationChannel.Width, OpenVrTranslationChannel.Height)) { return false; }
            ClipboardPanelHit? selected = _painted?.Hits.FirstOrDefault(area => x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height);
            hit = new(OpenVrMenuTarget.ClipboardAction, 0, panel, OpenVrPhoneSurface.ClipboardPanel, ClipboardHit: selected);
            return true;
        }
        return false;
    }
    internal static byte[] ButtonPixels() => OpenVrMenuIcons.Tool(OpenVrMenuIcon.Clipboard);
    public void Hide() { _button.Hide(); _panel.Hide(); _buttonVisible = false; _panelVisible = false; }
    public void Dispose() { _button.Dispose(); _panel.Dispose(); }
}
