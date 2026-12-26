using System.Drawing.Drawing2D;

namespace VRPhoneScreenOverlay.App;

public sealed class SignalLabel : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        int dot = UiLayoutMetrics.Pixels(this, 6);
        int space = UiLayoutMetrics.Pixels(this, 13);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        int left = TextAlign == ContentAlignment.MiddleRight
            ? Math.Max(0, Width - space - TextRenderer.MeasureText(e.Graphics, Text, Font, Size.Empty, flags).Width)
            : 0;
        using SolidBrush glow = new(Color.FromArgb(26, ForeColor));
        using SolidBrush ink = new(ForeColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillEllipse(glow, left - dot / 3, (Height - dot) / 2 - dot / 3, dot + dot * 2 / 3, dot + dot * 2 / 3);
        e.Graphics.FillEllipse(ink, left, (Height - dot) / 2, dot, dot);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left + space, 0, Width - left - space, Height),
            ForeColor, flags | TextFormatFlags.EndEllipsis);
    }
}
