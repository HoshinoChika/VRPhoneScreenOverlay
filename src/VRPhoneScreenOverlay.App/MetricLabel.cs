using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace VRPhoneScreenOverlay.App;

public sealed class MetricLabel : Label
{
    private readonly double?[] _samples = new double?[30];
    private long? _lastSecond;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color LineColor { get; set; } = UiPalette.Focus;
    internal ReadOnlySpan<double?> Samples => _samples;

    // Each column represents one real second. Leave gaps when the UI was suspended.
    internal void Sample(long second, double? value)
    {
        int elapsed = _lastSecond is long last ? (int)Math.Clamp(second - last, 0, _samples.Length) : _samples.Length;
        if (elapsed > 0)
        {
            Array.Copy(_samples, elapsed, _samples, 0, _samples.Length - elapsed);
            Array.Clear(_samples, _samples.Length - elapsed, elapsed);
        }
        _samples[^1] = value;
        _lastSecond = second;
        Invalidate();
    }

    internal void ClearSamples()
    {
        if (_lastSecond is null) { return; }
        _lastSecond = null;
        Array.Clear(_samples);
        Invalidate();
    }

    private void DrawTrend(Graphics g, int top)
    {
        if (_lastSecond is null || top >= Height - 4) { return; }
        double min = double.MaxValue, max = double.MinValue;
        foreach (double? sample in _samples)
        {
            if (sample is not double value) { continue; }
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }
        if (min > max) { return; }
        double range = Math.Max(Math.Max(1, max * 0.12), max - min);
        float scale = Height / 48f;
        float floor = Height - 3 * scale;
        using Pen line = new(LineColor, 1.55f * scale) { LineJoin = LineJoin.Round, EndCap = LineCap.Round };
        using LinearGradientBrush area = new(new Point(0, top), new Point(0, Height),
            Color.FromArgb(92, LineColor), Color.FromArgb(0, LineColor));
        using SolidBrush dot = new(LineColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Span<PointF> points = stackalloc PointF[_samples.Length + 2];
        int count = 0;
        for (int i = 0; i <= _samples.Length; i++)
        {
            if (i < _samples.Length && _samples[i] is double value)
            {
                double normalized = 0.5 + (value - (min + max) / 2) / range;
                points[count++] = new PointF(2 * scale + (Width - 6 * scale) * i / (_samples.Length - 1),
                    floor - (float)normalized * (floor - top - 2 * scale));
                continue;
            }
            if (count == 0) { continue; }
            PointF end = points[count - 1];
            if (count > 1)
            {
                points[count] = new(end.X, Height);
                points[count + 1] = new(points[0].X, Height);
                g.FillPolygon(area, points[..(count + 2)]);
                g.DrawLines(line, points[..count]);
            }
            g.FillEllipse(dot, end.X - 2 * scale, end.Y - 2 * scale, 4 * scale, 4 * scale);
            count = 0;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int textHeight = Math.Min(Height, UiLayoutMetrics.Pixels(this, 26));
        DrawTrend(e.Graphics, textHeight);
        int separator = Text.IndexOf(' ', StringComparison.Ordinal);
        string number = separator < 0 ? Text : Text[..separator];
        using Font unitFont = new(Font.FontFamily, Font.Size * 0.78f, FontStyle.Regular, Font.Unit);
        string unit = separator < 0 ? "" : Text[separator..];
        int unitWidth = TextRenderer.MeasureText(e.Graphics, unit, unitFont, Size.Empty, flags).Width;
        int available = Math.Max(1, Width - unitWidth);
        int width = TextRenderer.MeasureText(e.Graphics, number, Font, Size.Empty, flags).Width;
        Font numberFont = width > available ? unitFont : Font;
        if (width > available) { width = TextRenderer.MeasureText(e.Graphics, number, numberFont, Size.Empty, flags).Width; }
        width = Math.Min(width, available);
        TextRenderer.DrawText(e.Graphics, number, numberFont, new Rectangle(0, 0, available, textHeight),
            Text == "--" ? UiPalette.TextSecondary : ForeColor, flags);
        if (separator >= 0)
        {
            TextRenderer.DrawText(e.Graphics, unit, unitFont, new Rectangle(width, 0, Width - width, textHeight),
                UiPalette.TextSecondary, flags);
        }
    }
}
