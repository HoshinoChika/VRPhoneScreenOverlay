using VRPhoneScreenOverlay.App.Views;

namespace VRPhoneScreenOverlay.App;

// Designer coordinates remain at 96 DPI. Always rescale from these original
// bounds, not the last monitor's rounded bounds. Pixel fonts prevent the OS DPI
// and our screen-size scaling from independently enlarging the same text twice.
internal sealed class UiScaleLayout : IDisposable
{
    private readonly MainShellView _root;
    private readonly List<Baseline> _controls = [];
    private readonly Dictionary<FontSpec, Font> _fonts = [];
    private bool _disposed;

    public UiScaleLayout(MainShellView root)
    {
        _root = root;
        Capture(root, Point.Empty);
        root.Disposed += OnRootDisposed;
    }

    public void Apply(float scale)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(scale, 0);
        _root.ContentScale = scale;
        foreach (Baseline item in _controls) { item.Control.SuspendLayout(); }
        try
        {
            foreach (Baseline item in _controls)
            {
                FontSpec target = item.Font with { Pixels = item.Font.Pixels * scale };
                if (!_fonts.TryGetValue(target, out Font? font))
                {
                    font = new Font(target.Name, target.Pixels, target.Style, GraphicsUnit.Pixel);
                    _fonts.Add(target, font);
                }
                item.Control.Font = font;
                item.Control.Padding = ScalePadding(item.Padding, scale);
                item.Control.Margin = ScalePadding(item.Margin, scale);
                Rectangle bounds = item.AbsoluteBounds;
                // Share the root coordinate grid, including the parent's rounding
                // phase, so adjacent edges and parent/child edges stay aligned.
                item.Control.Bounds = new Rectangle(
                    Round(bounds.X, scale) - Round(item.ParentOrigin.X, scale),
                    Round(bounds.Y, scale) - Round(item.ParentOrigin.Y, scale),
                    Round(bounds.Right, scale) - Round(bounds.Left, scale),
                    Round(bounds.Bottom, scale) - Round(bounds.Top, scale));
            }
        }
        finally
        {
            foreach (Baseline item in _controls)
            { if (item.Control is ContextHelpIcon help) { help.AlignToLabel(); } }
            _root.CloseConfirmation.ApplyModeLayout(scale);
            for (int index = _controls.Count - 1; index >= 0; index--)
            {
                _controls[index].Control.ResumeLayout(true);
                _controls[index].Control.Invalidate();
            }
            foreach (Baseline item in _controls)
            {
                if (item.Control is ButtonTextHelpIcon buttonHelp) { buttonHelp.Arrange(); }
                else if (item.Control is AboutPageView about) { about.ApplyScrollLayout(scale); }
                else if (item.Control is SettingsPageView settings) { settings.ApplyStatusLayout(); }
            }
        }

        // An open popup can borrow a font without belonging to the designer baseline.
        HashSet<Font> inUse = new(ReferenceEqualityComparer.Instance);
        CollectFonts(_root, inUse);
        foreach (var entry in _fonts)
        {
            if (inUse.Contains(entry.Value)) { continue; }
            _fonts.Remove(entry.Key);
            entry.Value.Dispose();
        }
    }

    private static void CollectFonts(Control control, HashSet<Font> inUse)
    {
        inUse.Add(control.Font);
        foreach (Control child in control.Controls) { CollectFonts(child, inUse); }
    }

    // A snapshot or test may end layout updates while its controls are still alive.
    public void Dispose() => _disposed = true;

    private void OnRootDisposed(object? sender, EventArgs e)
    {
        _disposed = true;
        _root.Disposed -= OnRootDisposed;
        foreach (Font font in _fonts.Values) { font.Dispose(); }
        _fonts.Clear();
    }

    private void Capture(Control control, Point parentOrigin)
    {
        Font font = control.Font;
        Rectangle absolute = control.Bounds;
        absolute.Offset(parentOrigin);
        _controls.Add(new Baseline(control, absolute, parentOrigin, control.Padding, control.Margin,
            new FontSpec(font.Name, font.SizeInPoints * 96f / 72f, font.Style)));
        foreach (Control child in control.Controls) { Capture(child, absolute.Location); }
    }

    private static int Round(int value, float scale) => (int)MathF.Round(value * scale);

    private static Padding ScalePadding(Padding value, float scale) => new(
        Round(value.Left, scale), Round(value.Top, scale), Round(value.Right, scale), Round(value.Bottom, scale));

    private sealed record Baseline(Control Control, Rectangle AbsoluteBounds, Point ParentOrigin, Padding Padding, Padding Margin, FontSpec Font);
    private readonly record struct FontSpec(string Name, float Pixels, FontStyle Style);
}
