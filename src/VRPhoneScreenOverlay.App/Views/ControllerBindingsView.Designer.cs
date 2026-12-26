#nullable disable

namespace VRPhoneScreenOverlay.App.Views;

partial class ControllerBindingsView
{
    private System.ComponentModel.IContainer components = null;
    private SurfacePanel card;
    private Label status;
    private BindingGuideSelectorControl controllerSelector;
    private ModernButton restoreBindingsButton;
    private ModernButton refreshButton;
    private ControllerShortcutEditor instructions;
    private ModernButton saveKeysButton;
    private TableLayoutPanel guideLayout;
    private SteamVrBindingNotice bindingNotice;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { components?.Dispose(); }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        card = new SurfacePanel();
        status = new Label();
        controllerSelector = new BindingGuideSelectorControl();
        restoreBindingsButton = new ModernButton();
        refreshButton = new ModernButton();
        instructions = new ControllerShortcutEditor();
        saveKeysButton = new ModernButton();
        guideLayout = new TableLayoutPanel();
        bindingNotice = new SteamVrBindingNotice();
        card.SuspendLayout();
        guideLayout.SuspendLayout();
        SuspendLayout();
        // card
        card.Location = Point.Empty;
        card.Size = new Size(596, 424);
        card.SurfaceColor = UiPalette.Surface;
        card.BorderColor = UiPalette.BorderSoft;
        card.CornerRadius = 14;
        card.Name = "card";
        // restoreBindingsButton
        restoreBindingsButton.Location = new Point(12, 374);
        restoreBindingsButton.Size = new Size(134, 38);
        restoreBindingsButton.Text = "恢复默认按键";
        restoreBindingsButton.Name = "restoreBindingsButton";
        saveKeysButton.Location = new Point(446, 374);
        saveKeysButton.Primary = true;
        saveKeysButton.Size = new Size(136, 38);
        saveKeysButton.Name = "saveKeysButton";
        saveKeysButton.Text = "保存按键";
        // refreshButton
        refreshButton.Location = new Point(504, 15);
        refreshButton.Size = new Size(78, 30);
        refreshButton.Text = "刷新";
        refreshButton.Name = "refreshButton";
        // controllerSelector
        controllerSelector.Location = new Point(12, 12);
        controllerSelector.Size = new Size(480, 36);
        controllerSelector.Name = "controllerSelector";
        // instructions
        instructions.Dock = DockStyle.Fill;
        instructions.Margin = Padding.Empty;
        instructions.Size = new Size(596, 310);
        instructions.Name = "instructions";
        // bindingNotice
        bindingNotice.Dock = DockStyle.Top;
        bindingNotice.Margin = Padding.Empty;
        bindingNotice.Name = "bindingNotice";
        bindingNotice.Visible = false;
        // guideLayout
        guideLayout.Location = new Point(12, 58);
        guideLayout.Size = new Size(572, 300);
        guideLayout.BackColor = UiPalette.Surface;
        guideLayout.ColumnCount = 1;
        guideLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        guideLayout.RowCount = 2;
        guideLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        guideLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        guideLayout.Controls.Add(bindingNotice, 0, 0);
        guideLayout.Controls.Add(instructions, 0, 1);
        guideLayout.Name = "guideLayout";
        // status
        status.Location = new Point(152, 370);
        status.TextAlign = ContentAlignment.MiddleCenter;
        status.Size = new Size(288, 46);
        status.ForeColor = UiPalette.TextSecondary;
        status.Name = "status";
        // ControllerBindingsView
        AutoScaleMode = AutoScaleMode.None;
        BackColor = UiPalette.Window;
        Size = new Size(596, 424);
        Name = "ControllerBindingsView";
        card.Controls.Add(restoreBindingsButton);
        card.Controls.Add(saveKeysButton);
        card.Controls.Add(refreshButton);
        card.Controls.Add(controllerSelector);
        card.Controls.Add(guideLayout);
        card.Controls.Add(status);
        Controls.Add(card);
        card.ResumeLayout(false);
        guideLayout.ResumeLayout(false);
        ResumeLayout(false);
        PerformLayout();
    }
}
