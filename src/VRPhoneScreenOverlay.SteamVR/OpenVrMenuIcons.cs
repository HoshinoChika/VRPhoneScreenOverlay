using VRPhoneScreenOverlay.Presentation;

namespace VRPhoneScreenOverlay.SteamVR;

internal enum OpenVrMenuIcon
{
    Translate,
    Clipboard,
    Keyboard,
    Hide,
    Reset,
    CloseCircle,
    Plus,
    Minus,
    ChevronRight,
    ChevronLeft,
    Back,
    Backspace,
    Check,
    Settings,
    Tune,
    Video,
}

/// <summary>Rounded white strokes on the same 24-unit grid as the desktop icons.</summary>
internal static class OpenVrMenuIcons
{
    public static byte[] Tool(OpenVrMenuIcon icon)
    {
        byte[] pixels = new byte[64 * 64 * 4];
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                int i = (y * 64 + x) * 4;
                var color = VrButtonBackground.Pixel(x, y);
                pixels[i] = (byte)color.Red;
                pixels[i + 1] = (byte)color.Green;
                pixels[i + 2] = (byte)color.Blue;
                pixels[i + 3] = color.Alpha;
            }
        }
        Draw(pixels, icon, 10, 10, 44, UiTheme.TextPrimary, 64);
        return pixels;
    }

    public static void Draw(byte[] pixels, OpenVrMenuIcon icon, int left, int top, int size,
        uint color = 0xFFBBDFFF, int stride = 360)
    {
        SettingsGlyph? glyph = icon switch
        {
            OpenVrMenuIcon.Settings => SettingsGlyph.Gear,
            OpenVrMenuIcon.Tune => SettingsGlyph.Tune,
            _ => null,
        };
        ReadOnlySpan<(float X1, float Y1, float X2, float Y2)> lines = icon switch
        {
            OpenVrMenuIcon.Translate => [(2, 5, 15, 5), (8, 2, 8, 5), (12, 5, 9, 11), (9, 11, 3, 17),
                (5, 8, 11, 14), (11, 22, 16.5f, 9), (16.5f, 9, 22, 22), (13, 18, 20, 18)],
            OpenVrMenuIcon.Clipboard => [(8, 5, 5, 5), (5, 5, 5, 21), (5, 21, 19, 21), (19, 21, 19, 5),
                (19, 5, 16, 5), (8, 3, 16, 3), (16, 3, 16, 7), (16, 7, 8, 7), (8, 7, 8, 3), (9, 12, 15, 12), (9, 16, 13, 16)],
            OpenVrMenuIcon.Keyboard => [(2, 5, 22, 5), (22, 5, 22, 19), (22, 19, 2, 19), (2, 19, 2, 5),
                (6, 9, 6.2f, 9), (10, 9, 10.2f, 9), (14, 9, 14.2f, 9), (18, 9, 18.2f, 9), (8, 14, 16, 14)],
            OpenVrMenuIcon.Hide => [(3, 3, 21, 21), (2, 12, 6, 7), (2, 12, 6, 17), (6, 17, 12, 19), (12, 19, 16, 18),
                (10, 5, 12, 5), (12, 5, 18, 7), (18, 7, 22, 12), (22, 12, 19, 16), (9, 10, 9, 13), (9, 13, 12, 15)],
            OpenVrMenuIcon.Reset => [(4, 3, 4, 10), (4, 10, 10, 10)],
            OpenVrMenuIcon.CloseCircle => [(8, 8, 16, 16), (16, 8, 8, 16)],
            OpenVrMenuIcon.Video => [(16, 10, 21, 7.5f), (21, 7.5f, 21, 16.5f), (21, 16.5f, 16, 14)],
            OpenVrMenuIcon.Plus => [(5, 12, 19, 12), (12, 5, 12, 19)],
            OpenVrMenuIcon.Minus => [(5, 12, 19, 12)],
            OpenVrMenuIcon.ChevronRight => [(9, 5, 16, 12), (16, 12, 9, 19)],
            OpenVrMenuIcon.ChevronLeft => [(15, 5, 8, 12), (8, 12, 15, 19)],
            OpenVrMenuIcon.Back => [(10, 5, 3, 12), (3, 12, 10, 19), (3, 12, 21, 12)],
            OpenVrMenuIcon.Backspace => [(8, 5, 21, 5), (21, 5, 21, 19), (21, 19, 8, 19),
                (8, 19, 2, 12), (2, 12, 8, 5), (11, 9, 17, 15), (17, 9, 11, 15)],
            OpenVrMenuIcon.Check => [(4, 12.5f, 9.5f, 18), (9.5f, 18, 20, 6)],
            _ => glyph is null ? [] : glyph.Lines,
        };
        float scale = size / 24f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = (x + 0.5f) / scale;
                float py = (y + 0.5f) / scale;
                float distance = float.MaxValue;
                foreach (var line in lines)
                {
                    float dx = line.X2 - line.X1;
                    float dy = line.Y2 - line.Y1;
                    float fraction = Math.Clamp(((px - line.X1) * dx + (py - line.Y1) * dy) / (dx * dx + dy * dy), 0, 1);
                    float rx = px - line.X1 - fraction * dx;
                    float ry = py - line.Y1 - fraction * dy;
                    distance = Math.Min(distance, MathF.Sqrt(rx * rx + ry * ry));
                }
                if (icon == OpenVrMenuIcon.Reset && (px >= 12 || py <= 10 || py >= 16))
                {
                    float radius = MathF.Sqrt((px - 12) * (px - 12) + (py - 12) * (py - 12));
                    distance = Math.Min(distance, MathF.Abs(radius - 8.5f));
                }
                if (icon == OpenVrMenuIcon.CloseCircle)
                {
                    float radius = MathF.Sqrt((px - 12) * (px - 12) + (py - 12) * (py - 12));
                    distance = Math.Min(distance, MathF.Abs(radius - 9));
                }
                if (glyph is not null)
                {
                    foreach (var ring in glyph.Rings)
                    {
                        float dx = px - ring.X;
                        float dy = py - ring.Y;
                        distance = Math.Min(distance, MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - ring.Radius));
                    }
                }
                if (icon == OpenVrMenuIcon.Video)
                {
                    float qx = MathF.Abs(px - 9.5f) - 4;
                    float qy = MathF.Abs(py - 12) - 3.5f;
                    float edge = MathF.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - 2.5f;
                    distance = Math.Min(distance, MathF.Abs(edge));
                }
                float coverage = Math.Clamp((0.95f - distance) * scale + 0.5f, 0, 1);
                if (coverage > 0) { OpenVrUiCanvas.Pixel(pixels, left + x, top + y, color, coverage, stride); }
            }
        }
    }
}
