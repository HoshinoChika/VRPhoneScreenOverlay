#nullable enable

namespace VRPhoneScreenOverlay.App.Views;

partial class DesktopPhoneWindow
{
    private System.ComponentModel.IContainer? components;
    private Panel viewport = null!;
    private Panel surface = null!;
    private DesktopImeBox keyboard = null!;
    private Label status = null!;
    private System.Windows.Forms.Timer refresh = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { components?.Dispose(); }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        viewport = new Panel();
        surface = new Panel();
        keyboard = new DesktopImeBox();
        status = new Label();
        refresh = new System.Windows.Forms.Timer(components);
        SuspendLayout();
        surface.Name = "phoneSurface";
        viewport.BackColor = Color.Black;
        viewport.Controls.Add(surface);
        viewport.Controls.Add(keyboard);
        keyboard.Name = "phoneKeyboard";
        keyboard.AutoSize = false;
        keyboard.BorderStyle = BorderStyle.None;
        keyboard.Size = new Size(1, 1);
        keyboard.MaxLength = 1024;
        keyboard.TabStop = false;
        keyboard.Visible = false;
        viewport.Dock = DockStyle.Fill;
        surface.BackColor = Color.Black;
        status.Name = "phoneNotice";
        status.BackColor = UiPalette.SurfaceRaised;
        status.ForeColor = UiPalette.Info;
        status.Font = new Font("Microsoft YaHei UI", 10F);
        status.UseMnemonic = false;
        status.TextAlign = ContentAlignment.MiddleCenter;
        status.Text = "手机已连接，等待首帧";
        status.Dock = DockStyle.Bottom;
        status.Height = 42;
        refresh.Interval = 80;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(420, 640);
        MinimumSize = new Size(220, 200);
        Controls.Add(viewport);
        Controls.Add(status);
        StartPosition = FormStartPosition.CenterScreen;
        Text = "桌面投屏";
        ResumeLayout(false);
    }
}
