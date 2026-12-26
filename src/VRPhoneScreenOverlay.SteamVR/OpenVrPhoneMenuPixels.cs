using System.Globalization;
using static VRPhoneScreenOverlay.SteamVR.OpenVrPhoneMenuLayout;
using VRPhoneScreenOverlay.Presentation;

namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrMenuVisual(int Opacity = 100, bool DragEnabled = false, float Multiplier = 1, bool Keypad = false,
    bool KeypadExpanded = false, bool ScreenGuardEnabled = false, bool ScreenGuardFaulted = false, bool MotionExpanded = false, bool FlingEnabled = false,
    float FlingStrength = 1, float Gravity = 9.8f, float Friction = 0, bool ResetAllOffsets = false, bool MotionSaveFailed = false,
    bool VideoExpanded = false, OpenVrVideoOptions? VideoOptions = null, OpenVrVideoApplyState VideoState = OpenVrVideoApplyState.Idle, bool EncoderAvailable = true)
{
    public static OpenVrMenuVisual From(OpenVrPhoneMenuState state, OpenVrSharedPlayspaceInput playspace, bool encoderAvailable)
    {
        if (state.VideoExpanded)
        {
            return new(VideoExpanded: true, EncoderAvailable: encoderAvailable, VideoOptions: state.VideoDraft,
                VideoState: state.VideoSettings?.State ?? OpenVrVideoApplyState.Idle);
        }
        if (state.MotionExpanded)
        {
            var motion = state.MotionDraft;
            return new(MotionExpanded: true, Multiplier: playspace.Multiplier, FlingStrength: motion.FlingStrength,
                Gravity: motion.Gravity, Friction: motion.Friction, ResetAllOffsets: motion.ResetAllOffsets,
                MotionSaveFailed: playspace.MotionSaveState == OpenVrMotionSaveState.Failed);
        }
        return new(Opacity: state.OpacityPercent, DragEnabled: playspace.PlayspaceEnabled, FlingEnabled: playspace.FlingEnabled,
            Keypad: state.KeypadEnabled, KeypadExpanded: state.KeypadVisible, ScreenGuardEnabled: state.ScreenGuardEnabled,
            ScreenGuardFaulted: state.ScreenGuardFaulted, EncoderAvailable: encoderAvailable);
    }
}

internal static class OpenVrPhoneMenuPixels
{
    public static byte[] Dot() => OpenVrMenuIcons.Tool(OpenVrMenuIcon.Settings);

    public static void PaintPanel(byte[] pixels, OpenVrMenuVisual value)
    {
        PaintPanelContent(pixels, value);
        RoundedPanelGeometry.Apply(pixels, OpenVrPhoneMenuLayout.Width,
            OpenVrPhoneMenuLayout.PanelHeight(value.VideoExpanded, value.EncoderAvailable, value.MotionExpanded, value.Keypad));
    }

    private static void PaintPanelContent(byte[] pixels, OpenVrMenuVisual value)
    {
        Array.Clear(pixels);
        if (value.VideoExpanded) { PaintVideo(pixels, value); return; }
        if (value.MotionExpanded) { PaintMotion(pixels, value); return; }
        OpenVrUiCanvas.Card(pixels, 0, 0, 360, OpenVrPhoneMenuLayout.PanelHeight(false, value.EncoderAvailable, false, value.Keypad), UiTheme.Surface, 14);
        OpenVrUiCanvas.Card(pixels, 12, 16, 336, 60, UiTheme.SurfaceRaised);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Hide, 24, 30, 32);
        OpenVrPhoneMenuLabels.Draw(pixels, 0, 64, 30);
        if (value.EncoderAvailable)
        {
            const int top = OpenVrPhoneMenuLayout.VideoEntryTop;
            OpenVrUiCanvas.Card(pixels, 12, top, 336, 56, UiTheme.SurfaceRaised);
            OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Video, 24, top + 12, 32);
            OpenVrPhoneMenuLabels.Draw(pixels, 23, 64, top + 12);
            OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.ChevronRight, 310, top + 14, 28);
        }
        int offset = OpenVrPhoneMenuLayout.RootControlsOffset(value.EncoderAvailable);
        PaintOpacity(pixels, 1, value.Opacity, OpenVrPhoneMenuLayout.PhoneSliderY + offset);
        OpenVrPhoneMenuLabels.Draw(pixels, 9, 20, 176 + offset);
        Toggle(pixels, 176 + offset, value.ScreenGuardEnabled);
        if (value.ScreenGuardFaulted) { OpenVrUiCanvas.Rounded(pixels, 222, 188 + offset, 10, 10, 5, UiTheme.Danger); }
        // The two movement switches form one group; parameters live on the settings page.
        OpenVrUiCanvas.Card(pixels, 12, 226 + offset, 336, 192, UiTheme.SurfaceRaised);
        OpenVrPhoneMenuLabels.Draw(pixels, 2, 20, 240 + offset);
        Toggle(pixels, 240 + offset, value.DragEnabled, grouped: true);
        OpenVrPhoneMenuLabels.Draw(pixels, 12, 20, 304 + offset);
        Toggle(pixels, 304 + offset, value.FlingEnabled, grouped: true);
        OpenVrUiCanvas.Card(pixels, 20, 368 + offset, 216, 42, UiTheme.Surface);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Tune, 28, 375 + offset, 28);
        OpenVrPhoneMenuLabels.Draw(pixels, 10, 60, 373 + offset);
        OpenVrUiCanvas.Card(pixels, 244, 368 + offset, 96, 42, UiTheme.Surface);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Reset, 251, 377 + offset, 24);
        OpenVrPhoneMenuLabels.DrawCentered(pixels, 31, 305, 389 + offset);
        if (value.Keypad)
        {
            OpenVrUiCanvas.Card(pixels, 12, 434 + offset, 336, 48, value.KeypadExpanded ? UiTheme.NavigationSelected : UiTheme.SurfaceRaised);
            OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Keyboard, 24, 444 + offset, 28);
            OpenVrPhoneMenuLabels.Draw(pixels, 4, 64, 442 + offset);
            OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.ChevronRight, 310, 444 + offset, 28);
        }
    }

    private static void PaintOpacity(byte[] pixels, int label, int percent, int railY)
    {
        OpenVrPhoneMenuLabels.Draw(pixels, label, 20, railY - 56);
        string labelText = percent.ToString(CultureInfo.InvariantCulture) + "%";
        OpenVrUiCanvas.Text(pixels, labelText, 336 - NumberWidth(labelText), railY - 56, color: UiTheme.Focus);
        OpenVrUiCanvas.Rounded(pixels, 24, railY - 3, 312, 6, 3, UiTheme.Border);
        int length = Math.Clamp(percent, 0, 100) * 312 / 100;
        if (length > 0) { OpenVrUiCanvas.Rounded(pixels, 24, railY - 3, length, 6, 3, UiTheme.Accent); }
        OpenVrUiCanvas.Rounded(pixels, 14 + length, railY - 10, 20, 20, 10, UiTheme.TextPrimary);
    }

    private static void PaintVideo(byte[] pixels, OpenVrMenuVisual value)
    {
        OpenVrVideoOptions options = value.VideoOptions ?? new(100, 16, 60);
        OpenVrUiCanvas.Card(pixels, 0, 0, 360, PanelHeight(true, value.EncoderAvailable, false, false), UiTheme.Surface, 14);
        OpenVrUiCanvas.Card(pixels, 12, 12, 336, 56, UiTheme.SurfaceRaised);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Back, 24, 26, 28);
        OpenVrPhoneMenuLabels.Draw(pixels, 11, 64, 24);
        OpenVrPhoneMenuLabels.Draw(pixels, 23, 232, 24, UiTheme.Info);
        bool busy = value.VideoState == OpenVrVideoApplyState.Applying;
        if (value.EncoderAvailable)
        {
            MotionNumber(pixels, 24, ResolutionTop + 8, options.Resolution, percentage: true, busy: busy);
            MotionNumber(pixels, 25, BitrateTop + 8, options.Bitrate, busy: busy);
            MotionNumber(pixels, 26, FrameRateTop + 8, options.FrameRate, busy: busy);
        }
        int top = ShellTop(value.EncoderAvailable);
        OpenVrPhoneMenuLabels.Draw(pixels, 32, 20, top);
        OpenVrPhoneMenuLabels.Draw(pixels, 33, 20, top + 28, UiTheme.TextSecondary);
        int choices = ShellChoiceTop(value.EncoderAvailable);
        ShellChoice(pixels, ClassicShellX, choices, 34, options.ClassicShell, busy);
        ShellChoice(pixels, OrnateShellX, choices, 35, !options.ClassicShell, busy);
        int apply = ApplyTop(value.EncoderAvailable);
        OpenVrUiCanvas.Card(pixels, DiscardX, apply, DiscardWidth, 56, busy ? UiTheme.Surface : UiTheme.SurfaceRaised);
        OpenVrPhoneMenuLabels.DrawCentered(pixels, 36, DiscardX + DiscardWidth / 2, apply + 28);
        OpenVrUiCanvas.Card(pixels, ApplyX, apply, ApplyWidth, 56, busy ? UiTheme.Selection : UiTheme.PrimaryAction);
        OpenVrPhoneMenuLabels.DrawCentered(pixels, busy ? 28 : 27, ApplyX + ApplyWidth / 2, apply + 28);
        if (value.VideoState == OpenVrVideoApplyState.Failed) { Result(pixels, 29, false, apply + 72); }
        if (value.VideoState == OpenVrVideoApplyState.Applied) { Result(pixels, 30, true, apply + 72); }
    }

    private static void ShellChoice(byte[] pixels, int x, int y, int label, bool selected, bool busy)
    {
        OpenVrUiCanvas.Card(pixels, x, y, ShellChoiceWidth, StepHeight,
            selected ? UiTheme.Selection : busy ? UiTheme.Surface : UiTheme.SurfaceRaised);
        if (selected)
        {
            OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Check, x + 7, y + 16, 20, UiTheme.Focus);
        }
        OpenVrPhoneMenuLabels.DrawCentered(pixels, label, x + ShellChoiceWidth / 2 + (selected ? 11 : 0), y + StepHeight / 2);
    }

    private static void PaintMotion(byte[] pixels, OpenVrMenuVisual value)
    {
        OpenVrUiCanvas.Card(pixels, 0, 0, 360, OpenVrPhoneMenuLayout.MotionHeight, UiTheme.Surface, 14);
        OpenVrUiCanvas.Card(pixels, 12, 12, 336, 56, UiTheme.SurfaceRaised);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Back, 24, 26, 28);
        OpenVrPhoneMenuLabels.Draw(pixels, 11, 64, 24);
        OpenVrPhoneMenuLabels.Draw(pixels, 10, 190, 24, UiTheme.Info);
        MotionNumber(pixels, 3, 88, value.Multiplier, multiplier: true);
        MotionNumber(pixels, 13, 158, value.FlingStrength);
        MotionNumber(pixels, 14, 228, value.Gravity);
        MotionNumber(pixels, 15, 298, value.Friction);
        OpenVrPhoneMenuLabels.Draw(pixels, 22, 20, 350);
        OpenVrUiCanvas.Card(pixels, 12, 384, 336, 54, UiTheme.SurfaceRaised);
        OpenVrPhoneMenuLabels.DrawCentered(pixels, value.ResetAllOffsets ? 17 : 16, 180, 411);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.ChevronLeft, 22, 398, 28);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.ChevronRight, 310, 398, 28);
        if (value.MotionSaveFailed) { Result(pixels, 21, false, 446); }
    }

    private static void Result(byte[] pixels, int label, bool success, int top)
    {
        OpenVrUiCanvas.Rounded(pixels, 12, top, 336, 48, 10, success ? UiTheme.SuccessSurface : UiTheme.DangerSurface);
        OpenVrMenuIcons.Draw(pixels, success ? OpenVrMenuIcon.Check : OpenVrMenuIcon.CloseCircle, 24, top + 10, 28);
        OpenVrPhoneMenuLabels.Draw(pixels, label, 64, top + 8, success ? UiTheme.Success : UiTheme.Danger);
    }

    private static int NumberWidth(string text)
    {
        int width = 0;
        foreach (char c in text) { width += OpenVrUiCanvas.Advance(c, 1); }
        return width;
    }

    private static void MotionNumber(byte[] pixels, int label, int top, float value, bool multiplier = false, bool percentage = false, bool busy = false)
    {
        OpenVrPhoneMenuLabels.Draw(pixels, label, 20, top);
        OpenVrUiCanvas.Card(pixels, MinusX, top - 8, StepWidth, StepHeight, busy ? UiTheme.Surface : UiTheme.SurfaceRaised);
        OpenVrUiCanvas.Card(pixels, PlusX, top - 8, StepWidth, StepHeight, busy ? UiTheme.Surface : UiTheme.SurfaceRaised);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Minus, MinusX + 11, top + 4, 28, busy ? UiTheme.TextMuted : UiTheme.Info);
        string number = multiplier ? value.ToString("0", CultureInfo.InvariantCulture) + "×" : value.ToString("0.#", CultureInfo.InvariantCulture);
        if (percentage) { number += "%"; }
        OpenVrUiCanvas.Text(pixels, number, (MinusX + StepWidth + PlusX - NumberWidth(number)) / 2, top + 2);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.Plus, PlusX + 11, top + 4, 28, busy ? UiTheme.TextMuted : UiTheme.Info);
    }

    public static void PaintKeypad(byte[] pixels, int digitCount)
    {
        Array.Clear(pixels);
        OpenVrUiCanvas.Card(pixels, 0, 0, 360, OpenVrPhoneMenuLayout.KeypadHeight, UiTheme.Surface, 14);
        OpenVrPhoneMenuLabels.Draw(pixels, 4, 20, 8);
        OpenVrMenuIcons.Draw(pixels, OpenVrMenuIcon.CloseCircle, 314, 6, 36);
        for (int digit = 0; digit < digitCount; digit++) { OpenVrUiCanvas.Rounded(pixels, 170 + digit * 8, 21, 5, 5, 2.5f, UiTheme.Accent); }
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                int left = 20 + col * 320 / 3;
                int top = 50 + row * 62;
                OpenVrUiCanvas.Card(pixels, left + 2, top + 2, 102, 58,
                    row == 3 && col == 2 ? UiTheme.AccentDark : UiTheme.SurfaceRaised);
                string label = row == 3 ? col switch { 0 => "DEL", 1 => "0", _ => "OK" }
                    : (row * 3 + col + 1).ToString(CultureInfo.InvariantCulture);
                if (row == 3 && col != 1)
                {
                    OpenVrMenuIcons.Draw(pixels, col == 0 ? OpenVrMenuIcon.Backspace : OpenVrMenuIcon.Check, left + 37, top + 15, 32);
                }
                else { Text(pixels, label, left + 39, top + 9, 4); }
            }
        }
    }

    private static void Toggle(byte[] pixels, int top, bool enabled, bool grouped = false)
    {
        OpenVrUiCanvas.Rounded(pixels, 256, top, 84, 36, 18, enabled ? UiTheme.SwitchOn : grouped ? UiTheme.Surface : UiTheme.SurfaceRaised);
        OpenVrPhoneMenuLabels.Draw(pixels, enabled ? 5 : 6, enabled ? 268 : 290, top + 2);
        OpenVrUiCanvas.Rounded(pixels, enabled ? 308 : 260, top + 4, 28, 28, 14, enabled ? 0xFF96FFDC : UiTheme.TextPrimary);
    }

    private static void Text(byte[] pixels, string text, int x, int y, int scale) =>
        OpenVrUiCanvas.Text(pixels, text, x, y, scale / 3f);
}
