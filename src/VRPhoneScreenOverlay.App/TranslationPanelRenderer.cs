using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.SteamVR;

namespace VRPhoneScreenOverlay.App;

internal static class TranslationPanelRenderer
{
    public static TranslationPanelFrame Render(IReadOnlyList<TranslationRecord> records, ISet<Guid> expanded,
        string status, bool busy, int scroll, long revision, TranslationPanelAction? pressed = null, bool shutterSound = true)
    {
        using var bitmap = new Bitmap(OpenVrTranslationChannel.Width, OpenVrTranslationChannel.Height, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        VrPanelPixels.DrawPanel(graphics, bitmap.Size);
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var titleFont = new Font("Microsoft YaHei UI", 32, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textFont = new Font("Microsoft YaHei UI", 26, FontStyle.Regular, GraphicsUnit.Pixel);
        using var smallFont = new Font("Microsoft YaHei UI", 23, FontStyle.Regular, GraphicsUnit.Pixel);
        using var currentBrush = new SolidBrush(Color.FromArgb(27, 49, 77));
        using var failedBrush = new SolidBrush(UiPalette.Danger);
        using var buttonBrush = new SolidBrush(Color.FromArgb(38, 58, 85));
        using var cardBrush = new SolidBrush(UiPalette.Surface);
        using var primaryBrush = new SolidBrush(UiPalette.AccentDark);
        using var textBrush = new SolidBrush(UiPalette.TextPrimary);
        using var secondaryBrush = new SolidBrush(UiPalette.TextSecondary);
        using var infoBrush = new SolidBrush(UiPalette.Info);
        using var borderPen = new Pen(UiPalette.Border, 1.5f);
        var hits = new List<TranslationPanelHit>();
        graphics.DrawString("翻译助手", titleFont, textBrush, 24, 18);
        graphics.DrawString("截图声", smallFont, secondaryBrush, 432, 26);
        using (GraphicsPath track = SurfacePanel.CreateRoundedRectangle(new Rectangle(526, 24, 94, 38), 19))
        using (var trackBrush = new SolidBrush(shutterSound ? UiPalette.SwitchOn : UiPalette.ToggleOff))
        {
            graphics.FillPath(trackBrush, track);
            graphics.FillEllipse(textBrush, shutterSound ? 584 : 530, 28, 30, 30);
        }
        hits.Add(new(428, 14, 202, 60, TranslationPanelAction.SoundToggle));
        Button("关闭", 640, 14, 104, TranslationPanelAction.Close);
        Button("答题并翻译", 24, 86, 230, TranslationPanelAction.Answer, !busy);
        Button("翻译", 268, 86, 230, TranslationPanelAction.Translate, !busy);
        Button("解释画面", 512, 86, 232, TranslationPanelAction.Explain, !busy);
        graphics.DrawString(status, smallFont, infoBrush, new RectangleF(24, 154, 720, 86));
        graphics.SetClip(new Rectangle(16, 240, 736, 704));
        var layout = records.Select(record =>
        {
            bool open = expanded.Contains(record.Id);
            int head = open ? (int)Math.Ceiling(graphics.MeasureString(record.Title, titleFont, 676).Height) + 70 : 72;
            int body = open ? (int)Math.Ceiling(graphics.MeasureString(record.Text, textFont, 676).Height) + 24 : 0;
            return (Open: open, Head: head, Height: head + body + 12);
        }).ToArray();
        int maximumScroll = Math.Max(0, 248 + layout.Sum(item => item.Height) - 944);
        scroll = Math.Clamp(scroll, 0, maximumScroll);
        int y = 248 - scroll;
        using var collapsed = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        for (int index = 0; index < records.Count; index++)
        {
            TranslationRecord record = records[index];
            var (open, head, height) = layout[index];
            if (y + height >= 240 && y < 944)
            {
                using GraphicsPath card = SurfacePanel.CreateRoundedRectangle(new Rectangle(24, y, 720, height - 12), 16);
                graphics.FillPath(open && index == 0 ? currentBrush : cardBrush, card);
                graphics.DrawPath(borderPen, card);
                string clock = record.CreatedAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);
                graphics.DrawString(open ? "▼" : "▶", smallFont, infoBrush, 42, y + (open ? 12 : 20));
                graphics.DrawString(clock, smallFont, secondaryBrush, 632, y + (open ? 12 : 20));
                Brush title = record.FailureCode is null ? textBrush : failedBrush;
                if (open)
                {
                    string mode = record.Mode switch
                    {
                        TranslationMode.AnswerAndTranslate => "答题并翻译",
                        TranslationMode.Translate => "翻译",
                        _ => "解释画面",
                    };
                    graphics.DrawString(mode, smallFont, infoBrush, 82, y + 12);
                    graphics.DrawString(record.Title, titleFont, title, new RectangleF(44, y + 52, 676, head - 52));
                    graphics.DrawString(record.Text, textFont, textBrush, new RectangleF(44, y + head, 676, height - head - 12));
                }
                else { graphics.DrawString(record.Title, textFont, title, new RectangleF(82, y + 18, 536, 44), collapsed); }
                int top = Math.Max(240, y);
                int bottom = Math.Min(944, y + head);
                if (bottom > top) { hits.Add(new(24, top, 720, bottom - top, TranslationPanelAction.ToggleRecord, index)); }
            }
            y += height;
        }
        graphics.ResetClip();
        PanelScrollFooter.Draw(graphics, smallFont, scroll, maximumScroll, 704, $"历史 {records.Count} 条",
            pressed == TranslationPanelAction.ScrollUp, pressed == TranslationPanelAction.ScrollDown);
        return new(VrPanelPixels.ReadRoundedRgba(bitmap), hits, revision, maximumScroll, scroll);

        void Button(string text, int x, int top, int width, TranslationPanelAction action, bool enabled = true)
        {
            using GraphicsPath shape = SurfacePanel.CreateRoundedRectangle(new Rectangle(x, top, width, 60), 10);
            graphics.FillPath(!enabled ? cardBrush : action == pressed ? primaryBrush : buttonBrush, shape);
            graphics.DrawPath(borderPen, shape);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            graphics.DrawString(text, textFont, enabled ? textBrush : secondaryBrush, new RectangleF(x, top, width, 60), format);
            if (enabled) { hits.Add(new(x, top, width, 60, action)); }
        }
    }
}
