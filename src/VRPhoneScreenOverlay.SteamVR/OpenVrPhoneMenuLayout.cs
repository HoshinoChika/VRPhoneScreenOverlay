using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrPhoneMenuHit(OpenVrMenuTarget Target, float SliderFraction,
    VROverlayIntersectionResults_t Intersection, OpenVrPhoneSurface Surface = OpenVrPhoneSurface.Phone,
    TranslationPanelHit? TranslationHit = null, ClipboardPanelHit? ClipboardHit = null);

internal static class OpenVrPhoneMenuLayout
{
    public const int Width = 360;
    public const int Height = 640;
    public const int MinusX = 160;
    public const int PlusX = 300;
    public const int StepWidth = 50;
    public const int StepHeight = 52;

    private static OpenVrMenuTarget StepTarget(float x, OpenVrMenuTarget down, OpenVrMenuTarget up) =>
        x is >= MinusX and < MinusX + StepWidth ? down : x is >= PlusX and < PlusX + StepWidth ? up : OpenVrMenuTarget.None;

    public const int ResolutionTop = 84;
    public const int BitrateTop = 156;
    public const int FrameRateTop = 230;
    public static int ShellTop(bool encoder) => encoder ? 290 : 82;
    public const int ShellChoiceWidth = 91;
    public const int ClassicShellX = MinusX;
    public const int OrnateShellX = PlusX + StepWidth - ShellChoiceWidth;
    public static int ShellChoiceTop(bool encoder) => ShellTop(encoder) + 4;
    public const int DiscardX = 12;
    public const int DiscardWidth = 124;
    public const int ApplyX = 148;
    public const int ApplyWidth = 200;
    public static int ApplyTop(bool encoder) => ShellTop(encoder) + 70;
    public const int PhoneSliderY = 140;
    public const int SliderTop = PhoneSliderY - 20;
    public const int SliderHeight = 40;
    public const int KeypadCloseX = 310;
    public const int KeypadCloseY = 4;
    public const int KeypadCloseWidth = 44;
    public const int KeypadCloseHeight = 40;
    public const int VideoEntryTop = 82;
    public static int RootControlsOffset(bool encoderAvailable) => encoderAvailable ? 64 : 0;
    public static int PanelHeight(bool video, bool encoderAvailable, bool motion, bool keypad) =>
        video ? ApplyTop(encoderAvailable) + 144 : motion ? MotionHeight : (keypad ? 492 : 428) + RootControlsOffset(encoderAvailable);
    public const int MotionHeight = 504;
    public const float DotWidth = 0.056f;
    public const float ControlGap = 0.008f;
    public const float PanelWidth = 0.32f;
    public const float PanelAspect = Width / (float)Height;
    public const int KeypadHeight = 320;
    public const float KeypadWidth = 0.26f;
    public const float KeypadAspect = Width / (float)KeypadHeight;

    public static HmdMatrix34_t DotTransform(HmdMatrix34_t phone, float width, float aspect, bool classic = false)
    {
        var shell = OpenVrPhoneShellGeometry.OuterSize(width, aspect, classic);
        HmdMatrix34_t relative = OpenVrTransformMath.Identity();
        relative.m3 = shell.Width / 2 + ControlGap + DotWidth / 2;
        relative.m7 = shell.Width / shell.Aspect / 2 - DotWidth / 2;
        return OpenVrTransformMath.Multiply(phone, relative);
    }

    public static HmdMatrix34_t PanelTransform(HmdMatrix34_t dot)
    {
        HmdMatrix34_t relative = OpenVrTransformMath.Identity();
        relative.m3 = DotWidth / 2 + ControlGap + PanelWidth / 2;
        relative.m7 = DotWidth / 2 - PanelWidth / PanelAspect / 2;
        return OpenVrTransformMath.Multiply(dot, relative);
    }

    public static HmdMatrix34_t KeypadTransform(HmdMatrix34_t phone, float width, float aspect, bool classic = false)
    {
        HmdMatrix34_t relative = OpenVrTransformMath.Identity();
        var shell = OpenVrPhoneShellGeometry.OuterSize(width, aspect, classic);
        float halfHeight = shell.Width / shell.Aspect / 2;
        relative.m3 = shell.Width / 2 + ControlGap + KeypadWidth / 2;
        relative.m7 = -halfHeight + KeypadWidth / KeypadAspect / 2;
        // If the phone is very short, keep the keyboard below the sidebar.
        float menuBottom = halfHeight - PanelWidth * PanelHeight(false, true, false, true) / Width;
        relative.m7 = Math.Min(relative.m7, menuBottom - KeypadWidth / KeypadAspect / 2 - ControlGap);
        return OpenVrTransformMath.Multiply(phone, relative);
    }

    public static bool InsideDot(float x, float y) =>
        float.IsFinite(x) && float.IsFinite(y) && x is >= 0 and <= 1 && y is >= 0 and <= 1;

    public static bool TryMap(float x, float y, bool keypad, out OpenVrMenuTarget target, out float fraction, bool motion = false, bool video = false, bool encoderAvailable = true)
    {
        target = OpenVrMenuTarget.None;
        fraction = 0;
        int panelHeight = PanelHeight(video, encoderAvailable, motion, keypad);
        if (!float.IsFinite(x) || !float.IsFinite(y) || x is < 0 or > 1 || y < 0 || y * Height > panelHeight) { return false; }
        float px = x * Width;
        float py = y * Height;
        if (!VRPhoneScreenOverlay.Presentation.RoundedPanelGeometry.Contains(px, py, Width, panelHeight)) { return false; }
        if (video)
        {
            if (py is >= 12 and < 68) { target = OpenVrMenuTarget.VideoBack; }
            else if (encoderAvailable && py is >= ResolutionTop and < ResolutionTop + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.ResolutionDown, OpenVrMenuTarget.ResolutionUp); }
            else if (encoderAvailable && py is >= BitrateTop and < BitrateTop + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.BitrateDown, OpenVrMenuTarget.BitrateUp); }
            else if (encoderAvailable && py is >= FrameRateTop and < FrameRateTop + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.FrameRateDown, OpenVrMenuTarget.FrameRateUp); }
            else if (py >= ShellChoiceTop(encoderAvailable) && py < ShellChoiceTop(encoderAvailable) + StepHeight)
            {
                if (px is >= ClassicShellX and < ClassicShellX + ShellChoiceWidth) { target = OpenVrMenuTarget.ClassicShell; }
                else if (px is >= OrnateShellX and < OrnateShellX + ShellChoiceWidth) { target = OpenVrMenuTarget.OrnateShell; }
            }
            else if (py >= ApplyTop(encoderAvailable) && py < ApplyTop(encoderAvailable) + 56)
            {
                if (px is >= DiscardX and < DiscardX + DiscardWidth) { target = OpenVrMenuTarget.VideoDiscard; }
                else if (px is >= ApplyX and < ApplyX + ApplyWidth) { target = OpenVrMenuTarget.VideoApply; }
            }
            return true;
        }
        if (motion)
        {
            if (py is >= 12 and < 68) { target = OpenVrMenuTarget.MotionBack; }
            else if (py is >= 80 and < 80 + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.MultiplierDown, OpenVrMenuTarget.MultiplierUp); }
            else if (py is >= 150 and < 150 + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.StrengthDown, OpenVrMenuTarget.StrengthUp); }
            else if (py is >= 220 and < 220 + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.GravityDown, OpenVrMenuTarget.GravityUp); }
            else if (py is >= 290 and < 290 + StepHeight) { target = StepTarget(px, OpenVrMenuTarget.FrictionDown, OpenVrMenuTarget.FrictionUp); }
            else if (py is >= 384 and < 438)
            { target = px < 68 ? OpenVrMenuTarget.ResetModePrevious : px >= 292 ? OpenVrMenuTarget.ResetMode : OpenVrMenuTarget.None; }
            return true;
        }
        if (py is >= 16 and < 76) { target = OpenVrMenuTarget.PhoneToggle; return true; }
        if (encoderAvailable && py is >= VideoEntryTop and < VideoEntryTop + 56)
        { target = OpenVrMenuTarget.VideoSettings; return true; }
        py -= RootControlsOffset(encoderAvailable);
        if (py is >= SliderTop and < SliderTop + SliderHeight && px is >= 8 and <= 352)
        {
            target = OpenVrMenuTarget.Opacity;
            fraction = Math.Clamp((px - 24) / 312, 0, 1);
        }
        else if (py is >= 162 and < 222) { target = OpenVrMenuTarget.ScreenGuardToggle; }
        else if (py is >= 226 and < 286) { target = OpenVrMenuTarget.PlayspaceToggle; }
        else if (py is >= 294 and < 358) { target = OpenVrMenuTarget.FlingToggle; }
        else if (py is >= 368 and < 410 && px is >= 20 and < 340) { target = px < 236 ? OpenVrMenuTarget.MotionSettings : px >= 244 ? OpenVrMenuTarget.PlayspaceReset : OpenVrMenuTarget.None; }
        else if (keypad && py is >= 434 and < 490) { target = OpenVrMenuTarget.KeypadToggle; }
        return true; // Blank areas inside the panel still count as inside, not outside-dismiss.
    }

    public static bool TryMapKeypad(float x, float y, out OpenVrMenuTarget target)
    {
        target = OpenVrMenuTarget.None;
        if (!InsideDot(x, y)) { return false; }
        float px = x * Width;
        float py = y * KeypadHeight;
        if (px is >= KeypadCloseX and < KeypadCloseX + KeypadCloseWidth &&
            py is >= KeypadCloseY and < KeypadCloseY + KeypadCloseHeight)
        { target = OpenVrMenuTarget.KeypadToggle; }
        else if (py is >= 50 and < 298 && px is >= 20 and < 340)
        {
            int column = (int)((px - 20) / (320f / 3));
            int row = (int)((py - 50) / 62);
            int digit = row * 3 + column + 1;
            target = row == 3 ? column switch { 0 => OpenVrMenuTarget.Backspace, 1 => OpenVrMenuTarget.Digit0, _ => OpenVrMenuTarget.Confirm }
                : OpenVrMenuTarget.Digit0 + digit;
        }
        return true;
    }

    // The horizontal space between phone and open menu belongs to the gear.
    // It has no rendered surface, but keeps the ray and button target continuous.
    public static bool TryIntersectGearRegion(HmdMatrix34_t pointer, HmdMatrix34_t dot,
        bool expanded, float adjacentHeight, out VROverlayIntersectionResults_t hit)
    {
        const float margin = 0.003f;
        float right = expanded ? ControlGap : margin;
        float width = DotWidth + ControlGap + right;
        float height = expanded ? Math.Max(DotWidth, adjacentHeight) + 2 * margin : DotWidth + 2 * margin;
        HmdMatrix34_t offset = OpenVrTransformMath.Identity();
        offset.m3 = (right - ControlGap) / 2;
        offset.m7 = DotWidth / 2 + margin - height / 2;
        if (!TryIntersect(pointer, OpenVrTransformMath.Multiply(dot, offset), width, width / height, out hit)) { return false; }
        // Preserve the real dot's coordinate system for anchored group grabs.
        hit.vUVs.v0 = (hit.vUVs.v0 * width - ControlGap) / DotWidth;
        hit.vUVs.v1 = (hit.vUVs.v1 * height - (height - DotWidth - margin)) / DotWidth;
        return true;
    }

    public static bool TryIntersectOpacityDrag(HmdMatrix34_t pointer, HmdMatrix34_t panel,
        out VROverlayIntersectionResults_t hit, out float fraction, int centerY)
    {
        const float dragWidth = 488;
        const float dragHeight = 208;
        float pixel = PanelWidth / Width;
        HmdMatrix34_t offset = OpenVrTransformMath.Identity();
        offset.m7 = (Height / 2f - centerY) * pixel;
        fraction = 0;
        if (!TryIntersect(pointer, OpenVrTransformMath.Multiply(panel, offset), dragWidth * pixel,
                dragWidth / dragHeight, out hit)) { return false; }
        float x = hit.vUVs.v0 * dragWidth - 64;
        float y = centerY + dragHeight / 2 - hit.vUVs.v1 * dragHeight;
        fraction = Math.Clamp((x - 24) / 312, 0, 1);
        hit.vUVs.v0 = x / Width;
        hit.vUVs.v1 = 1 - y / Height;
        return true;
    }

    public static bool TryIntersect(HmdMatrix34_t pointer, HmdMatrix34_t panel, float width, float aspect,
        out VROverlayIntersectionResults_t hit)
    {
        hit = default;
        float facing = pointer.m2 * panel.m2 + pointer.m6 * panel.m6 + pointer.m10 * panel.m10;
        return facing > 0 && OpenVrPhoneRaycaster.TryIntersect(pointer, panel, width, aspect, out hit);
    }
}
