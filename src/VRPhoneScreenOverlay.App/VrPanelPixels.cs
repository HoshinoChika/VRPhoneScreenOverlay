using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using VRPhoneScreenOverlay.Presentation;

namespace VRPhoneScreenOverlay.App;

internal static class VrPanelPixels
{
    public static void DrawPanel(Graphics graphics, Size size)
    {
        var area = new Rectangle(Point.Empty, size);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using LinearGradientBrush fill = new(area, Color.FromArgb(26, 43, 68), Color.FromArgb(14, 23, 42), 75f);
        graphics.FillRectangle(fill, area);
        using LinearGradientBrush rim = new(area, UiPalette.Focus, UiPalette.Lavender, 52f);
        using Pen edge = new(rim, 2.5f);
        using var outline = SurfacePanel.CreateRoundedRectangle(Rectangle.Inflate(area, -2, -2),
            (int)(size.Width * RoundedPanelGeometry.CornerRadiusRatio) - 2);
        graphics.DrawPath(edge, outline);
    }

    public static byte[] ReadRoundedRgba(Bitmap bitmap)
    {
        var bounds = new Rectangle(Point.Empty, bitmap.Size);
        byte[] pixels = new byte[bounds.Width * bounds.Height * 4];
        // Both panels draw into full GDI-allocated 32bpp ARGB surfaces with packed BGRA rows.
        BitmapData data = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        for (int i = 0; i < pixels.Length; i += 4) { (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]); }
        RoundedPanelGeometry.Apply(pixels, bounds.Width, bounds.Height);
        return pixels;
    }
}
