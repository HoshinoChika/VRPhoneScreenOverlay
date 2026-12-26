using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.App;

public sealed class ControllerShortcutEditor : TableLayoutPanel
{
    private readonly Label[] _names = new Label[ControllerKeyMap.KeyCount];
    private readonly ModernDropDown[,] _choices = new ModernDropDown[ControllerKeyMap.KeyCount, 2];
    private ControllerKeyMap _draft = ControllerKeyMap.Default;
    private bool _trackpad;
    private readonly bool[] _supported = new bool[ControllerKeyMap.KeyCount];
    private static readonly string[] _labels =
        ["未分配", "返回", "手机桌面", "最近任务", "手机控制栏", "手机截屏", "唤回手机", "空间拖拽（整键）", "重置空间"];

    public ControllerShortcutEditor()
    {
        ColumnCount = 3;
        RowCount = 7;
        Padding = new Padding(8, 0, 8, 0);
        ColumnStyles.Add(new(SizeType.Percent, 27));
        ColumnStyles.Add(new(SizeType.Percent, 36));
        ColumnStyles.Add(new(SizeType.Percent, 37));
        AddLabel("按键", 0, 0);
        AddLabel("短按", 1, 0);
        AddLabel("长按 1 秒", 2, 0);
        for (int row = 0; row < ControllerKeyMap.KeyCount; row++)
        {
            _names[row] = AddLabel("", 0, row + 1);
            for (int column = 0; column < 2; column++)
            {
                ModernDropDown combo = new() { Name = $"key{row}Choice{column}", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left, Margin = new Padding(3, 2, 3, 2) };
                combo.SetItems(_labels);
                int key = row, gesture = column;
                combo.SelectionCommitted += (_, _) => SelectShortcut(key, gesture, (ControllerShortcut)combo.SelectedIndex);
                _choices[row, column] = combo;
                Controls.Add(combo, column + 1, row + 1);
            }
        }
        for (int row = 0; row < RowCount; row++) { RowStyles.Add(new(SizeType.Percent, 100f / RowCount)); }
        SetControllerType("pico_controller");
    }

    internal ControllerKeyMap Draft => _draft;

    internal void SetControllerType(string type)
    {
        bool pad = ControllerKeyMap.UsesTrackpadButtons(type);
        _trackpad = pad;
        for (int i = 0; i < ControllerKeyMap.KeyCount; i++)
        {
            bool left = i < 3;
            string name = (i % 3) switch
            {
                0 when pad || type == "holographic_controller" => "触控板按下",
                1 when pad || type == "holographic_controller" => "菜单键",
                0 => left && type != "knuckles" ? "X" : "A",
                1 => left && type != "knuckles" ? "Y" : "B",
                _ => "摇杆按下",
            };
            _names[i].Text = (left ? "左 " : "右 ") + name;
            bool supported = !pad || i % 3 != 2;
            RowStyles[i + 1].SizeType = supported ? SizeType.Percent : SizeType.Absolute;
            RowStyles[i + 1].Height = supported ? 100f / RowCount : 0;
            _supported[i] = supported;
            _names[i].Visible = supported;
            for (int col = 0; col < 2; col++)
            {
                _choices[i, col].AccessibleName = _names[i].Text + (col == 0 ? "短按" : "长按");
            }
        }
        LoadMap(_draft);
    }

    internal void LoadMap(ControllerKeyMap map)
    {
        _draft = map;
        for (int i = 0; i < ControllerKeyMap.KeyCount; i++) { UpdateRow(i); }
    }

    private void UpdateRow(int index)
    {
        ControllerKeyBinding key = _draft.Get(index, _trackpad);
        ModernDropDown tap = _choices[index, 0], hold = _choices[index, 1];
        tap.SelectedIndex = (int)key.Tap;
        hold.SelectedIndex = (int)(key.IsDrag ? ControllerShortcut.SpaceDrag : key.Hold);
        tap.ForeColor = tap.SelectedIndex == 0 ? UiPalette.TextSecondary : UiPalette.TextPrimary;
        hold.ForeColor = hold.SelectedIndex == 0 ? UiPalette.TextSecondary : UiPalette.TextPrimary;
        tap.Visible = _supported[index];
        hold.Visible = _supported[index] && !key.IsDrag;
        int span = key.IsDrag ? 2 : 1;
        if (GetColumnSpan(tap) != span) { SetColumnSpan(tap, span); }
    }

    private void SelectShortcut(int index, int column, ControllerShortcut action)
    {
        ControllerKeyBinding old = _draft.Get(index, _trackpad);
        _draft = _draft.WithKey(index, column == 0 ? old with { Tap = action } : old with { Hold = action }, _trackpad);
        UpdateRow(index);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (GetControlFromPosition(2, 0) is not Label heading) { return; }
        int x = heading.Left;
        for (int row = 0; row < ControllerKeyMap.KeyCount; row++)
        {
            ModernDropDown tap = _choices[row, 0];
            if (!tap.Visible) { continue; }
            if (row == 3)
            {
                using Pen divider = new(UiPalette.Border);
                int top = tap.Top - UiLayoutMetrics.Pixels(this, 4);
                e.Graphics.DrawLine(divider, tap.Left, top, ClientSize.Width - Padding.Right, top);
            }
            if (GetColumnSpan(tap) == 2 && x > tap.Right)
            {
                TextRenderer.DrawText(e.Graphics, "整键占用", Font, new Rectangle(x, tap.Top, heading.Width, tap.Height),
                    UiPalette.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    private sealed class KeyLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Text.Length < 3 || Height < 4) { return; }
            string key = Text[2..];
            bool stick = key == "摇杆按下";
            string badge = stick ? (Text[0] == '左' ? "L3" : "R3") : key.Length == 1 ? key : Text[..1];
            string caption = stick ? Text[0] + key : key.Length == 1 ? Text[0] + "手" : key;
            int side = Math.Min(Height - 2, UiLayoutMetrics.Pixels(this, 27));
            Rectangle block = new(0, (Height - side) / 2, side, side);
            SurfacePanel.DrawSurface(e.Graphics, block, side / 4, Text[0] == '左' ? UiPalette.Selection : UiPalette.VioletSurface, UiPalette.Border);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, badge, Font, block, ForeColor, flags | TextFormatFlags.HorizontalCenter);
            int x = side + UiLayoutMetrics.Pixels(this, 8);
            TextRenderer.DrawText(e.Graphics, caption, Font, new Rectangle(x, 0, Math.Max(1, Width - x), Height),
                UiPalette.TextPrimary, flags | TextFormatFlags.EndEllipsis);
        }
    }

    private Label AddLabel(string value, int column, int row)
    {
        Label label = row == 0 ? new Label() : new KeyLabel();
        label.Text = value;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Dock = DockStyle.Fill;
        label.Margin = new Padding(3, 2, 3, 2);
        label.ForeColor = row == 0 ? UiPalette.TextSecondary : row <= 3 ? UiPalette.Focus : UiPalette.Lavender;
        label.AutoEllipsis = true;
        Controls.Add(label, column, row);
        return label;
    }
}
