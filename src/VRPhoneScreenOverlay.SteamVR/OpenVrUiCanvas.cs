using VRPhoneScreenOverlay.Presentation;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrUiCanvas
{
    private const string _characters = "0123456789%×+−›X.";
    private static readonly byte[] _glyphs = LoadGlyphs();

    public static void Pixel(byte[] pixels, int x, int y, uint color, float coverage, int stride = 360)
    {
        if (x < 0 || x >= stride || y < 0 || y >= pixels.Length / (stride * 4) || coverage <= 0) { return; }
        int offset = (y * stride + x) * 4;
        if (coverage >= 1 && (color >> 24) == 255)
        {
            pixels[offset] = (byte)((color >> 16) & 255);
            pixels[offset + 1] = (byte)((color >> 8) & 255);
            pixels[offset + 2] = (byte)(color & 255);
            pixels[offset + 3] = 255;
            return;
        }
        float alpha = ((color >> 24) / 255f) * coverage;
        float oldAlpha = pixels[offset + 3] / 255f;
        float combined = alpha + oldAlpha * (1 - alpha);
        if (combined <= 0) { return; }
        for (int c = 0; c < 3; c++)
        {
            byte value = (byte)((color >> (16 - c * 8)) & 255);
            pixels[offset + c] = (byte)Math.Clamp((value * alpha + pixels[offset + c] * oldAlpha * (1 - alpha)) / combined, 0, 255);
        }
        pixels[offset + 3] = (byte)Math.Clamp(combined * 255, 0, 255);
    }

    public static void Rounded(byte[] pixels, int x, int y, int width, int height, float radius, uint color)
    {
        for (int row = y; row < y + height; row++)
        {
            for (int col = x; col < x + width; col++)
            {
                float dx = Math.Max(MathF.Abs(col + 0.5f - x - width / 2f) - (width / 2f - radius), 0);
                float dy = Math.Max(MathF.Abs(row + 0.5f - y - height / 2f) - (height / 2f - radius), 0);
                float coverage = Math.Clamp(radius + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0, 1);
                Pixel(pixels, col, row, color, coverage);
            }
        }
    }

    public static void Card(byte[] pixels, int x, int y, int width, int height, uint color, int radius = 10)
    {
        bool panel = width == OpenVrPhoneMenuLayout.Width;
        (uint top, uint bottom) = color switch
        {
            _ when panel => (0xFF1B2C46u, 0xFF0E172Au),
            UiTheme.SurfaceRaised => (0xFF283D59u, 0xFF1C2D46u),
            UiTheme.PrimaryAction or UiTheme.AccentDark => (0xFF2673CEu, 0xFF4057BEu),
            UiTheme.Surface => (0xFF13223Au, 0xFF0E1B2Eu),
            _ => (color, color),
        };
        for (int row = 0; row < height; row++)
        {
            float t = row / (height - 1f);
            uint fill = Mix(top, bottom, t);
            uint edge = panel ? Mix(0xFF85C8FF, 0xFF857CDD, t) : Mix(0xFF4E6787, 0xFF2C425F, t);
            float dy = Math.Max(0, radius - 0.5f - Math.Min(row, height - 1 - row));
            for (int col = 0; col < width; col++)
            {
                float dx = Math.Max(0, radius - 0.5f - Math.Min(col, width - 1 - col));
                float inset = radius - MathF.Sqrt(dx * dx + dy * dy);
                float weight = panel ? Math.Clamp(1.8f - inset, 0, 0.86f) + 0.1f * Math.Clamp(1 - inset / 9, 0, 1)
                    : Math.Clamp(1.5f - inset, 0, 1);
                Pixel(pixels, x + col, y + row, weight > 0 ? Mix(fill, edge, weight) : fill,
                    Math.Clamp(inset + 0.5f, 0, 1));
            }
        }
    }

    private static uint Mix(uint first, uint second, float amount)
    {
        int Channel(int shift)
        {
            int a = (int)((first >> shift) & 255);
            int b = (int)((second >> shift) & 255);
            return a + (int)((b - a) * amount);
        }
        return 0xFF000000u | (uint)(Channel(16) << 16 | Channel(8) << 8 | Channel(0));
    }

    public static void Text(byte[] pixels, string text, int x, int y, float size = 1, uint color = UiTheme.TextPrimary)
    {
        int width = (int)(24 * size);
        int height = (int)(32 * size);
        foreach (char character in text)
        {
            int glyph = _characters.IndexOf(character, StringComparison.Ordinal);
            if (glyph >= 0)
            {
                for (int row = 0; row < height; row++)
                {
                    for (int col = 0; col < width; col++)
                    {
                        float sourceX = col / size;
                        float sourceY = row / size;
                        int x0 = Math.Min(23, (int)sourceX);
                        int y0 = Math.Min(31, (int)sourceY);
                        int x1 = Math.Min(23, x0 + 1);
                        int y1 = Math.Min(31, y0 + 1);
                        float dx = sourceX - x0;
                        float dy = sourceY - y0;
                        int start = glyph * 32 * 24;
                        float top = _glyphs[start + y0 * 24 + x0] * (1 - dx) + _glyphs[start + y0 * 24 + x1] * dx;
                        float bottom = _glyphs[start + y1 * 24 + x0] * (1 - dx) + _glyphs[start + y1 * 24 + x1] * dx;
                        Pixel(pixels, x + col, y + row, color, (top * (1 - dy) + bottom * dy) / 255f);
                    }
                }
            }
            x += Advance(character, size);
        }
    }

    public static int Advance(char character, float size) =>
        (int)MathF.Round((character switch { '.' => 6, '%' => 21, '×' => 17, _ => 14 }) * size);

    private static byte[] LoadGlyphs()
    {
        using Stream stream = typeof(OpenVrUiCanvas).Assembly.GetManifestResourceStream(
            "VRPhoneScreenOverlay.SteamVR.ControlGlyphs") ?? throw new InvalidOperationException("Control glyph resource missing.");
        byte[] glyphs = new byte[_characters.Length * 24 * 32];
        stream.ReadExactly(glyphs);
        return glyphs;
    }
}
