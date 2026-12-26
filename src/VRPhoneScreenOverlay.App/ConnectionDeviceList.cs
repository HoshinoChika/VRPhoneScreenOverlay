using VRPhoneScreenOverlay.Android;

namespace VRPhoneScreenOverlay.App;

internal sealed record ConnectionDeviceListEntry(ManagedAndroidDevice Device)
{
    internal string Detail => AndroidDisplayNames.Transport(Device.Transport) + " · " +
        (Device.IsSelected ? "当前连接" : Device.IsAvailable ? AndroidDisplayNames.DeviceStatus(Device.Status) : "未连接") +
        (Device.AutoConnect ? " · 自动连接" : "");

    public override string ToString() => Device.DisplayName;
}

public sealed class ConnectionDeviceList : ListBox
{
    internal bool TryHitDevice(Point location, out ConnectionDeviceListEntry? entry)
    {
        int index = IndexFromPoint(location);
        entry = index >= 0 && index < Items.Count && GetItemRectangle(index).Contains(location)
            ? Items[index] as ConnectionDeviceListEntry : null;
        return entry is not null;
    }
    public ConnectionDeviceList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        HorizontalScrollbar = false;
        UpdateRowHeight();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateRowHeight();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRowHeight();
    }

    private void UpdateRowHeight() => ItemHeight = Math.Max(Font.Height * 2 + 8, ClientSize.Height / 3);

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) { return; }
        if (Items[e.Index] is not ConnectionDeviceListEntry entry) { e.DrawBackground(); return; }
        bool current = entry.Device.IsSelected;
        using SolidBrush background = new(BackColor);
        e.Graphics.FillRectangle(background, e.Bounds);
        int pad = Math.Max(4, Font.Height / 3);
        Rectangle tile = Rectangle.Inflate(e.Bounds, -1, -2);
        if (tile.Width <= 1 || tile.Height <= 1) { return; }
        SurfacePanel.DrawSurface(e.Graphics, tile, pad + 2,
            current ? UiPalette.SuccessSurface : UiPalette.SurfaceRaised,
            (e.State & DrawItemState.Selected) != 0 ? UiPalette.Focus : current ? UiPalette.SwitchOn : UiPalette.BorderSoft);
        int size = Font.Height + pad;
        UiIcons.Draw(e.Graphics, UiIcons.Phone, new Rectangle(tile.Left + pad, tile.Top + (tile.Height - size) / 2, size, size),
            current ? UiPalette.Success : UiPalette.Info);
        int x = tile.Left + 2 * pad + size;
        Rectangle first = new(x, tile.Top + (tile.Height - Font.Height * 2) / 2, Math.Max(1, tile.Right - x - pad), Font.Height);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, entry.ToString(), Font, first, UiPalette.TextPrimary, flags);
        using Font secondary = new(Font.FontFamily, Font.Size * .9f, FontStyle.Regular, Font.Unit);
        TextRenderer.DrawText(e.Graphics, entry.Detail, secondary,
            new Rectangle(first.X, first.Bottom, first.Width, Font.Height), current ? UiPalette.Success : UiPalette.TextSecondary, flags);
        if ((e.State & DrawItemState.Focus) != 0) { e.DrawFocusRectangle(); }
    }
}
