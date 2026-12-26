using VRPhoneScreenOverlay.Presentation;
using static VRPhoneScreenOverlay.SteamVR.OpenVrPhoneMenuLayout;
using static VRPhoneScreenOverlay.SteamVR.OpenVrMenuTarget;

namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrControlFocus(int X, int Y, int W, int H, bool Pressed, bool Selected = false)
{
    public static OpenVrControlFocus From(OpenVrPhoneMenuHit hit, bool pressed, bool encoder)
    {
        int dy = RootControlsOffset(encoder);
        OpenVrControlFocus Step(int y, OpenVrMenuTarget down) =>
            new(hit.Target == down ? MinusX : PlusX, y, StepWidth, StepHeight, pressed);
        if (hit.Surface == OpenVrPhoneSurface.Keypad)
        {
            if (hit.Target == KeypadToggle) { return new(KeypadCloseX, KeypadCloseY, KeypadCloseWidth, KeypadCloseHeight, pressed); }
            int key = hit.Target switch
            {
                Digit0 => 10,
                Backspace => 9,
                Confirm => 11,
                >= Digit1 and <= Digit9 => hit.Target - Digit1,
                _ => -1,
            };
            return key < 0 ? default : new(22 + key % 3 * 320 / 3, 52 + key / 3 * 62, 102, 58, pressed);
        }
        return hit.Target switch
        {
            Dot or TranslationToggle or ClipboardToggle or Screenshot => new(1, 1, 62, 62, pressed),
            TranslationAction when hit.TranslationHit is { } t => new(t.X, t.Y, t.Width, t.Height, pressed),
            ClipboardAction when hit.ClipboardHit is { } c => new(c.X, c.Y, c.Width, c.Height, pressed),
            PhoneToggle => new(12, 16, 336, 60, pressed),
            VideoSettings => new(12, VideoEntryTop, 336, 56, pressed),
            Opacity => new(12, SliderTop + dy, 336, SliderHeight, pressed),
            ScreenGuardToggle => new(12, 162 + dy, 336, 60, pressed),
            PlayspaceToggle => new(12, 226 + dy, 336, 60, pressed),
            FlingToggle => new(12, 294 + dy, 336, 60, pressed),
            MotionSettings => new(20, 368 + dy, 216, 42, pressed),
            PlayspaceReset => new(244, 368 + dy, 96, 42, pressed),
            KeypadToggle => new(12, 434 + dy, 336, 48, pressed),
            VideoBack or MotionBack => new(12, 12, 336, 56, pressed),
            ClassicShell or OrnateShell => new(hit.Target == ClassicShell ? ClassicShellX : OrnateShellX,
                ShellChoiceTop(encoder), ShellChoiceWidth, StepHeight, pressed),
            VideoDiscard => new(DiscardX, ApplyTop(encoder), DiscardWidth, 56, pressed),
            VideoApply => new(ApplyX, ApplyTop(encoder), ApplyWidth, 56, pressed),
            ResolutionDown or ResolutionUp => Step(ResolutionTop, ResolutionDown),
            BitrateDown or BitrateUp => Step(BitrateTop, BitrateDown),
            FrameRateDown or FrameRateUp => Step(FrameRateTop, FrameRateDown),
            MultiplierDown or MultiplierUp => Step(80, MultiplierDown),
            StrengthDown or StrengthUp => Step(150, StrengthDown),
            GravityDown or GravityUp => Step(220, GravityDown),
            FrictionDown or FrictionUp => Step(290, FrictionDown),
            ResetModePrevious => new(12, 384, 56, 54, pressed),
            ResetMode => new(292, 384, 56, 54, pressed),
            _ => default,
        };
    }

    // Only touch the upload copy. Text and controls share the same straight-alpha texture.
    public void Paint(byte[] rgba, int stride)
    {
        if (H < 6) { return; }
        int radius = Math.Min(H / 2, 10);
        for (int y = 0; y < H; y++)
        {
            float dy = Math.Max(0, radius - 0.5f - Math.Min(y, H - 1 - y));
            for (int x = 0; x < W; x++)
            {
                float dx = Math.Max(0, radius - 0.5f - Math.Min(x, W - 1 - x));
                float inset = radius - MathF.Sqrt(dx * dx + dy * dy);
                if (inset <= -0.5f) { continue; }
                float stroke = Math.Clamp(2 - Math.Abs(inset - 1.5f), 0, 1);
                int i = ((Y + y) * stride + X + x) * 4;
                uint color = Pressed ? UiTheme.Accent : Selected ? 0xFF779CFF : UiTheme.Focus;
                float glow = Selected ? 0.42f : 0.24f - 0.14f * Math.Min(1, inset / 22);
                for (int c = 0; c < 3; c++)
                {
                    float fill = rgba[i + c];
                    if (Pressed) { fill *= 0.73f; }
                    else
                    {
                        float light = c == 0 ? 53 : c == 1 ? 151 : 255;
                        fill += (light - fill) * glow;
                    }
                    uint channel = (color >> (16 - 8 * c)) & 255;
                    rgba[i + c] = (byte)(fill + (channel - fill) * stroke);
                }
            }
        }
    }
}
