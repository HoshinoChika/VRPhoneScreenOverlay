using System.ComponentModel;

namespace VRPhoneScreenOverlay.App;

/// <summary>Inline help placed immediately after a button's centered caption.</summary>
[ToolboxItem(true)]
public sealed class ButtonTextHelpIcon : ContextHelpIcon
{
    private Button? _button;

    protected override void OnParentChanged(EventArgs e)
    {
        Detach();
        base.OnParentChanged(e);
        _button = Parent as Button;
        if (_button is null) { return; }
        _button.Layout += OnButtonLayout;
        _button.FontChanged += OnCaptionChanged;
        _button.TextChanged += OnCaptionChanged;
        Arrange();
    }

    private void OnButtonLayout(object? sender, LayoutEventArgs e) => Arrange();
    private void OnCaptionChanged(object? sender, EventArgs e) => Arrange();

    internal void Arrange()
    {
        if (_button is not { } button) { return; }
        int textWidth = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
        int contentWidth = textWidth + (button is ModernButton modern ? modern.HorizontalIconSpace : 0);
        int size = UiLayoutMetrics.Pixels(button, 22);
        SetBounds((button.ClientSize.Width + contentWidth) / 2 + UiLayoutMetrics.Pixels(button, 2),
            (button.ClientSize.Height - size) / 2, size, size);
    }

    private void Detach()
    {
        if (_button is null) { return; }
        _button.Layout -= OnButtonLayout;
        _button.FontChanged -= OnCaptionChanged;
        _button.TextChanged -= OnCaptionChanged;
        _button = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Detach(); }
        base.Dispose(disposing);
    }
}
