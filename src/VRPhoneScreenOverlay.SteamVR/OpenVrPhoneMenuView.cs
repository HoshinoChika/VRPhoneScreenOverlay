using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

// Display/update is independent of hit testing. All three GPU surfaces are
// prepared before the first phone presentation, even while their UI is folded.
internal sealed class OpenVrPhoneMenuView(CVROverlay overlay, Func<int, int, D3D11ControlTexture>? textureFactory = null, OpenVrSurfaceUploads? uploads = null) : IDisposable
{
    private readonly OpenVrScreenshotView _screenshot = new(overlay, textureFactory, uploads);
    private readonly OpenVrClipboardView _clipboard = new(overlay, textureFactory, uploads);
    private readonly OpenVrStaticSurface _placeholder = new(overlay, "io.github.vrphonescreen.overlay.phone.disconnected", textureFactory, uploads);
    private (OpenVrPhonePlaceholderState State, bool Classic)? _placeholderUploaded;
    private readonly OpenVrStaticSurface _dot = new(overlay, "io.github.vrphonescreen.overlay.phone.menu-dot", textureFactory, uploads);
    private readonly OpenVrStaticSurface _panel = new(overlay, "io.github.vrphonescreen.overlay.phone.menu-panel", textureFactory, uploads);
    private readonly OpenVrStaticSurface _keypad = new(overlay, "io.github.vrphonescreen.overlay.phone.unlock-keypad", textureFactory, uploads);
    private readonly OpenVrStaticSurface _translationButton = new(overlay, "io.github.vrphonescreen.overlay.phone.translation-button", textureFactory, uploads);
    private readonly OpenVrStaticSurface _translationPanel = new(overlay, "io.github.vrphonescreen.overlay.phone.translation-panel", textureFactory, uploads);
    private HmdMatrix34_t _translationButtonTransform;
    private HmdMatrix34_t _translationPanelTransform;
    private bool _translationButtonVisible;
    private bool _translationVisible;
    private bool _translationButtonUploaded;
    private TranslationPanelFrame? _translationFrame;
    private readonly byte[] _keypadPixels = new byte[OpenVrPhoneMenuLayout.Width * OpenVrPhoneMenuLayout.KeypadHeight * 4];
    private int _paintedDigits = -1;
    private bool _keypadVisible;
    private HmdMatrix34_t _keypadTransform;
    private bool _dotUploaded;
    private bool _dotVisible;
    private bool _panelVisible, _panelShownForCapture;
    private bool _motionVisible;
    private bool _videoVisible;
    private bool _encoderAvailable;
    private float _adjacentHeight;
    private HmdMatrix34_t _dotTransform;
    private HmdMatrix34_t _panelTransform;
    private OpenVrMenuVisual? _painted;
    private readonly byte[] _pixels = new byte[OpenVrPhoneMenuLayout.Width * OpenVrPhoneMenuLayout.Height * 4];

    public void Render(OpenVrPhoneMenuState state, HmdMatrix34_t phone, float width, float aspect,
        OpenVrSharedPlayspaceInput playspace)
    {
        state.SynchronizePhoneConnection();
        bool classic = state.ClassicShell;
        var dotFocus = state.Focus(OpenVrPhoneSurface.Dot);
        if ((!_dotUploaded || (state.ControlsVisible && _dot.Focus != dotFocus)) && _dot.CanUpdatePixels)
        { _dotUploaded = _dot.SetPixels(OpenVrPhoneMenuPixels.Dot(), 64, 64, dotFocus, !_dotUploaded); }
        _motionVisible = state.MotionExpanded;
        _videoVisible = state.VideoExpanded;
        _encoderAvailable = state.MediaRowsVisible;
        OpenVrMenuVisual visual = OpenVrMenuVisual.From(state, playspace, _encoderAvailable);
        var panelFocus = state.Focus(OpenVrPhoneSurface.Menu);
        if (visual.VideoExpanded && visual.VideoState == OpenVrVideoApplyState.Applying && panelFocus.Y >= 68)
        { panelFocus = default; }
        if (_painted is { } old && (old.VideoExpanded != visual.VideoExpanded || old.MotionExpanded != visual.MotionExpanded ||
            old.EncoderAvailable != visual.EncoderAvailable))
        { panelFocus = default; }
        if ((_painted != visual || _panel.Focus != panelFocus) && _panel.CanUpdatePixels)
        {
            if (_painted != visual) { OpenVrPhoneMenuPixels.PaintPanel(_pixels, visual); }
            if (_panel.SetPixels(_pixels, OpenVrPhoneMenuLayout.Width, OpenVrPhoneMenuLayout.Height, panelFocus, _painted != visual)) { _painted = visual; }
        }
        var keyFocus = state.Focus(OpenVrPhoneSurface.Keypad);
        if ((_paintedDigits != state.EnteredDigitCount || _keypad.Focus != keyFocus) && _keypad.CanUpdatePixels)
        {
            OpenVrPhoneMenuPixels.PaintKeypad(_keypadPixels, state.EnteredDigitCount);
            if (_keypad.SetPixels(_keypadPixels, OpenVrPhoneMenuLayout.Width, OpenVrPhoneMenuLayout.KeypadHeight, keyFocus, _paintedDigits != state.EnteredDigitCount))
            { _paintedDigits = state.EnteredDigitCount; }
        }
        if (!state.ControlsVisible) { Hide(); return; }
        if (state.DisconnectedPlaceholder && state.PhoneVisible)
        {
            if (_placeholderUploaded != (state.PlaceholderState, classic) && _placeholder.CanUpdatePixels)
            {
                if (_placeholder.SetPixels(OpenVrDisconnectedPhonePixels.Create(state.PlaceholderState, classic),
                    OpenVrDisconnectedPhonePixels.Size, OpenVrDisconnectedPhonePixels.Size))
                { _placeholderUploaded = (state.PlaceholderState, classic); }
            }
            _placeholder.Show(phone, width, aspect, state.OpacityPercent / 100f);
        }
        else { _placeholder.Hide(); }
        _clipboard.Render(state, phone, width, aspect);
        _screenshot.Render(state, phone, width, aspect);
        _dotTransform = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.Dot, phone, width, aspect, classic);
        _dotVisible = _dot.Show(_dotTransform, OpenVrPhoneMenuLayout.DotWidth);
        if (state.Translation is not null)
        {
            var buttonFocus = state.Focus(OpenVrPhoneSurface.TranslationButton);
            if ((!_translationButtonUploaded || buttonFocus != _translationButton.Focus) && _translationButton.CanUpdatePixels)
            { _translationButtonUploaded = _translationButton.SetPixels(OpenVrMenuIcons.Tool(OpenVrMenuIcon.Translate), 64, 64, buttonFocus, !_translationButtonUploaded); }
            _translationButtonTransform = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.TranslationButton, phone, width, aspect, classic);
            _translationButtonVisible = _translationButton.Show(_translationButtonTransform, OpenVrPhoneMenuLayout.DotWidth);
            TranslationPanelFrame? frame = state.Translation.Frame;
            var textFocus = state.Focus(OpenVrPhoneSurface.TranslationPanel);
            if (state.TranslationVisible && frame is not null && (frame != _translationFrame || textFocus != _translationPanel.Focus) && _translationPanel.CanUpdatePixels &&
                _translationPanel.SetPixels(frame.Pixels, OpenVrTranslationChannel.Width, OpenVrTranslationChannel.Height, textFocus, frame != _translationFrame))
            { _translationFrame = frame; }
            _translationPanelTransform = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.TranslationPanel, phone, width, aspect, classic);
            _translationVisible = state.TranslationVisible && frame == _translationFrame && _translationPanel.Show(_translationPanelTransform, OpenVrTranslationChannel.WidthMeters);
            if (!state.TranslationVisible) { _translationPanel.Hide(); }
        }
        var shell = OpenVrPhoneShellGeometry.OuterSize(width, aspect, classic);
        _adjacentHeight = Math.Max(shell.Width / shell.Aspect,
            OpenVrPhoneMenuLayout.PanelWidth * OpenVrPhoneMenuLayout.PanelHeight(state.VideoExpanded, _encoderAvailable, state.MotionExpanded, state.KeypadEnabled) / OpenVrPhoneMenuLayout.Width);
        _panelTransform = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.Menu, phone, width, aspect, classic);
        _panelVisible = state.SidebarVisible && _panel.Show(_panelTransform, OpenVrPhoneMenuLayout.PanelWidth);
        _panelShownForCapture = state.SidebarVisible && _panel.IsShown;
        if (!state.SidebarVisible) { _panel.Hide(); }
        _keypadTransform = OpenVrPhoneGroupLayout.SurfacePose(OpenVrPhoneSurface.Keypad, phone, width, aspect, classic);
        _keypadVisible = state.KeypadVisible && _keypad.Show(_keypadTransform, OpenVrPhoneMenuLayout.KeypadWidth);
        if (!state.KeypadVisible) { _keypad.Hide(); }
    }

    public bool TryPick(HmdMatrix34_t pointer, bool keypad, out OpenVrPhoneMenuHit hit, OpenVrMenuTarget capturedTarget = OpenVrMenuTarget.None)
    {
        hit = default;
        if (_screenshot.TryPick(pointer, out hit)) { return true; }
        if (_clipboard.TryPick(pointer, out hit, capturedTarget == OpenVrMenuTarget.ClipboardAction)) { return true; }
        if (_translationButtonVisible && OpenVrPhoneMenuLayout.TryIntersect(pointer, _translationButtonTransform,
            OpenVrPhoneMenuLayout.DotWidth, 1, out var translationButtonHit))
        {
            hit = new(OpenVrMenuTarget.TranslationToggle, 0, translationButtonHit, OpenVrPhoneSurface.TranslationButton);
            return true;
        }
        // A queued redraw suspends new clicks, but the hand already holding this panel
        // can still intersect its visible surface until it releases or leaves.
        if ((_translationVisible || capturedTarget == OpenVrMenuTarget.TranslationAction && _translationPanel.IsShown) &&
            OpenVrPhoneMenuLayout.TryIntersect(pointer, _translationPanelTransform,
            OpenVrTranslationChannel.WidthMeters, OpenVrTranslationChannel.Aspect, out var translationHit))
        {
            int x = (int)(translationHit.vUVs.v0 * OpenVrTranslationChannel.Width);
            int y = (int)((1 - translationHit.vUVs.v1) * OpenVrTranslationChannel.Height);
            if (!VRPhoneScreenOverlay.Presentation.RoundedPanelGeometry.Contains(x, y, OpenVrTranslationChannel.Width, OpenVrTranslationChannel.Height)) { return false; }
            int index = -1;
            if (_translationFrame is not null)
            {
                for (int i = 0; i < _translationFrame.Hits.Count; i++)
                {
                    TranslationPanelHit area = _translationFrame.Hits[i];
                    if (x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height) { index = i; break; }
                }
            }
            hit = new(OpenVrMenuTarget.TranslationAction, index, translationHit, OpenVrPhoneSurface.TranslationPanel,
                index >= 0 ? _translationFrame!.Hits[index] : null);
            return true;
        }
        if (capturedTarget == OpenVrMenuTarget.Opacity && _panelShownForCapture && !_videoVisible && !_motionVisible &&
            OpenVrPhoneMenuLayout.TryIntersectOpacityDrag(pointer, _panelTransform, out var dragHit, out float dragFraction,
                OpenVrPhoneMenuLayout.RootControlsOffset(_encoderAvailable) +
                OpenVrPhoneMenuLayout.PhoneSliderY))
        {
            hit = new(capturedTarget, dragFraction, dragHit, OpenVrPhoneSurface.Menu);
            return true;
        }
        if (_keypadVisible && OpenVrPhoneMenuLayout.TryIntersect(pointer, _keypadTransform,
            OpenVrPhoneMenuLayout.KeypadWidth, OpenVrPhoneMenuLayout.KeypadAspect, out var keypadHit) &&
            OpenVrPhoneMenuLayout.TryMapKeypad(keypadHit.vUVs.v0, 1 - keypadHit.vUVs.v1, out var key))
        {
            hit = new(key, 0, keypadHit, OpenVrPhoneSurface.Keypad);
            return true;
        }
        if (_dotVisible && OpenVrPhoneMenuLayout.TryIntersectGearRegion(pointer, _dotTransform,
            _panelVisible, _adjacentHeight, out var dotHit))
        {
            hit = new(OpenVrMenuTarget.Dot, 0, dotHit, OpenVrPhoneSurface.Dot);
            return true;
        }
        if (_panelVisible && OpenVrPhoneMenuLayout.TryIntersect(pointer, _panelTransform, OpenVrPhoneMenuLayout.PanelWidth,
            OpenVrPhoneMenuLayout.PanelAspect, out var panelHit) &&
            OpenVrPhoneMenuLayout.TryMap(panelHit.vUVs.v0, 1 - panelHit.vUVs.v1, keypad, out var target, out float fraction, _motionVisible, _videoVisible, _encoderAvailable))
        {
            if (_painted is { VideoExpanded: true, VideoState: OpenVrVideoApplyState.Applying } && target != OpenVrMenuTarget.VideoBack)
            { target = OpenVrMenuTarget.None; }
            hit = new(target, fraction, panelHit, OpenVrPhoneSurface.Menu);
            return true;
        }
        return false;
    }

    public void Hide()
    {
        _screenshot.Hide();
        _placeholder.Hide();
        _clipboard.Hide();
        _dot.Hide();
        _panel.Hide();
        _keypad.Hide();
        _translationButton.Hide();
        _translationPanel.Hide();
        _translationButtonVisible = false;
        _translationVisible = false;
        _keypadVisible = false;
        _dotVisible = false;
        _panelVisible = _panelShownForCapture = false;
    }

    public void Dispose() { _screenshot.Dispose(); _placeholder.Dispose(); _clipboard.Dispose(); _dot.Dispose(); _panel.Dispose(); _keypad.Dispose(); _translationButton.Dispose(); _translationPanel.Dispose(); }
}
