using System.ComponentModel;

namespace VRPhoneScreenOverlay.App;

// The list lives on the same page as the field so window-only overlays can display it.
public class ModernDropDown : Button
{
    private string[] _items = [];
    private int _selectedIndex = -1;
    private ListBox? _list;
    private SurfacePanel? _popup;
    private OutsideInputCommit? _outside;
    private ControlHideSubscription? _pageHide;
    private bool _hover;
    private int _hoveredOption = -1;

    public ModernDropDown()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.ComboBox;
        BackColor = UiPalette.Surface;
        ForeColor = UiPalette.TextPrimary;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
    }

    internal event EventHandler? SelectionCommitted;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < -1 || value >= _items.Length) { throw new ArgumentOutOfRangeException(nameof(value)); }
            _selectedIndex = value;
            Text = value >= 0 ? _items[value] : "";
            if (_list is not null) { _list.SelectedIndex = value; }
            Invalidate();
        }
    }

    internal void SetItems(IEnumerable<string> items)
    {
        CloseList();
        _items = items.ToArray();
        SelectedIndex = _items.Length > 0 ? 0 : -1;
    }

    private int FieldPadding => Math.Max(6, Font.Height / 2);

    public override Size GetPreferredSize(Size proposedSize)
    {
        int longest = 0;
        foreach (string option in _items)
        {
            int width = TextRenderer.MeasureText(option, Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            longest = Math.Max(longest, width);
        }
        return new Size(longest + 4 * FieldPadding, Math.Max(Font.Height + 8, UiLayoutMetrics.Pixels(this, 34)));
    }

    internal void HighlightOptionAt(Point location)
    {
        if (_list is { } list)
        { SetHoveredOption(list.ClientRectangle.Contains(location) ? list.IndexFromPoint(location) : -1); }
    }

    private void SetHoveredOption(int index)
    {
        if (_list is not { } list || index == _hoveredOption) { return; }
        int previous = _hoveredOption;
        _hoveredOption = index;
        if (previous >= 0) { list.Invalidate(list.GetItemRectangle(previous)); }
        if (index >= 0) { list.Invalidate(list.GetItemRectangle(index)); }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_list is null) { OpenList(); } else { CloseList(); }
    }

    internal void OpenList()
    {
        if (_list is not null || !Visible || !Enabled || _items.Length == 0 || GetContainerControl() is not Control host) { return; }
        Point field = host.PointToClient(PointToScreen(Point.Empty));
        int itemHeight = Math.Max(Font.Height + 6, UiLayoutMetrics.Pixels(this, 28));
        int gap = UiLayoutMetrics.Pixels(this, 3);
        int inset = UiLayoutMetrics.Pixels(this, 5);
        int below = host.ClientSize.Height - field.Y - Height - gap;
        bool up = below < _items.Length * itemHeight + 2 * inset && field.Y > below;
        int available = (up ? field.Y - gap : below) - 2 * inset;
        if (available < Font.Height + 4) { return; }
        itemHeight = Math.Clamp(available / _items.Length, Font.Height + 4, itemHeight);
        int rows = Math.Clamp(available / itemHeight, 1, _items.Length);
        int height = rows * itemHeight + 2 * inset;
        var popup = new SurfacePanel
        {
            Name = Name + "Popup",
            SurfaceColor = UiPalette.SurfaceRaised,
            BorderColor = UiPalette.Border,
            CornerRadius = UiLayoutMetrics.Pixels(this, 7),
            Bounds = new Rectangle(field.X, up ? field.Y - height - gap : field.Y + Height + gap, Width, height)
        };
        using (var outline = SurfacePanel.CreateRoundedRectangle(popup.ClientRectangle, popup.CornerRadius))
        { popup.Region = new Region(outline); }
        ListBox list = new()
        {
            Name = Name + "Options",
            AccessibleName = AccessibleName,
            Font = Font,
            BackColor = UiPalette.SurfaceRaised,
            ForeColor = ForeColor,
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = itemHeight,
            TabStop = false,
            Bounds = new Rectangle(inset, inset, Width - 2 * inset, rows * itemHeight),
        };
        list.Items.AddRange(_items);
        list.SelectedIndex = SelectedIndex;
        list.DrawItem += DrawChoice;
        list.MouseMove += (_, e) => HighlightOptionAt(e.Location);
        list.MouseLeave += (_, _) => SetHoveredOption(-1);
        list.MouseWheel += (_, _) => list.BeginInvoke(() =>
        {
            if (_list == list) { HighlightOptionAt(list.PointToClient(Cursor.Position)); }
        });
        list.MouseClick += OnListClick;
        list.KeyDown += OnListKeyDown;
        list.LostFocus += OnListLostFocus;
        _list = list;
        _popup = popup;
        popup.Controls.Add(list);
        host.Controls.Add(popup);
        popup.BringToFront();
        host.ClientSizeChanged += OnHostSizeChanged;
        _pageHide = new(this, CloseList);
        if (FindForm() is { } form) { _outside = new OutsideInputCommit(form, this, CloseList, popup); }
        list.Focus();
        Invalidate();
    }

    private void CloseList()
    {
        if (_list is null) { return; }
        _list = null;
        _pageHide?.Dispose();
        _pageHide = null;
        _hoveredOption = -1;
        _outside?.Dispose();
        _outside = null;
        if (_popup?.Parent is { } host) { host.ClientSizeChanged -= OnHostSizeChanged; }
        _popup?.Dispose();
        _popup = null;
        Invalidate();
    }

    private void OnHostSizeChanged(object? sender, EventArgs e) => CloseList();
    private void OnListLostFocus(object? sender, EventArgs e)
    {
        if (IsHandleCreated && !IsDisposed && _list is { } list)
        {
            BeginInvoke(() =>
            {
                if (_list == list && !list.Focused && !Focused) { CloseList(); }
            });
        }
    }

    private void OnListClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _list?.IndexFromPoint(e.Location) is >= 0 and int index) { Commit(index); }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is not (Keys.Enter or Keys.Space or Keys.Escape)) { return; }
        e.SuppressKeyPress = true;
        if (e.KeyCode == Keys.Escape) { CloseList(); Focus(); }
        else if (_list?.SelectedIndex is >= 0 and int index) { Commit(index); }
    }

    private void Commit(int index)
    {
        CloseList();
        Focus();
        SelectedIndex = index;
        SelectionCommitted?.Invoke(this, EventArgs.Empty);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Down or Keys.Up or Keys.F4 or (Keys.Alt | Keys.Down))
        { OpenList(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = Enabled; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) { CloseList(); } }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) { _hover = false; CloseList(); }
        Invalidate();
    }
    protected override void Dispose(bool disposing) { if (disposing) { CloseList(); } base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        // ButtonBase is opaque, so this paint also owns the pixels outside the rounded path.
        Color background = BackColor;
        for (Control? host = Parent; host is not null; host = host.Parent)
        {
            Color surface = host is SurfacePanel card ? card.SurfaceColor : host.BackColor;
            if (surface.A == byte.MaxValue) { background = surface; break; }
        }
        using SolidBrush exterior = new(background);
        pevent.Graphics.FillRectangle(exterior, ClientRectangle);
        if (Width < 4 || Height < 4) { return; }
        int pad = FieldPadding;
        Rectangle bounds = new(1, 1, Width - 3, Height - 3);
        SurfacePanel.DrawSurface(pevent.Graphics, bounds, Math.Min(Height / 3, UiLayoutMetrics.Pixels(this, 8)),
            _hover ? UiPalette.SurfaceHover : UiPalette.SurfaceRaised,
            _list is not null || Focused ? UiPalette.Accent : UiPalette.Border);
        TextRenderer.DrawText(pevent.Graphics, Text, Font, new Rectangle(pad, 0, Math.Max(0, Width - pad * 4), Height),
            Enabled ? ForeColor : UiPalette.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        int half = Math.Max(4, pad / 2);
        int x = Width - 2 * pad, y = Height / 2, dy = (_list is null ? 1 : -1) * (half / 2);
        using Pen arrow = new(Enabled ? UiPalette.TextSecondary : UiPalette.TextMuted, Math.Max(1.5f, pad / 6f));
        pevent.Graphics.DrawLines(arrow, new Point[] { new(x - half, y - dy), new(x, y + dy), new(x + half, y - dy) });
    }

    private void DrawChoice(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _items.Length) { return; }
        bool selected = e.Index == SelectedIndex;
        bool highlighted = e.Index == _hoveredOption || (e.State & DrawItemState.Selected) != 0 && !selected;
        Color background = selected
            ? highlighted ? UiPalette.SelectionHover : UiPalette.Selection
            : highlighted ? UiPalette.SurfaceHover : UiPalette.SurfaceRaised;
        using SolidBrush fill = new(background);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected)
        {
            using SolidBrush accent = new(UiPalette.Accent);
            int stripe = UiLayoutMetrics.Pixels(this, 2);
            e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y + stripe, stripe, e.Bounds.Height - 2 * stripe);
        }
        int pad = Math.Max(1, FieldPadding - UiLayoutMetrics.Pixels(this, 5));
        Rectangle text = Rectangle.Inflate(e.Bounds, -pad, 0);
        TextRenderer.DrawText(e.Graphics, _items[e.Index], Font, text, ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}
