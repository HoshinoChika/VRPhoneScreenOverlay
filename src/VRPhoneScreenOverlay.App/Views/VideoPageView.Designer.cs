#nullable disable

namespace VRPhoneScreenOverlay.App.Views;

partial class VideoPageView
{
    private System.ComponentModel.IContainer components = null;
    private SurfacePanel card;
    private Label title;
    private Label shellTitle;
    private ContextHelpIcon shellTitleHelp;
    private PhoneShellSelectorControl shellSelector;
    private Label backendTitle;
    private ContextHelpIcon backendTitleHelp;
    private DxBackendSelectorControl backendSelector;
    private Label audioTitle;
    private ModernDropDown audioSelector;
    private Label qualityStatus;
    private Label status;
    private ModernButton applyButton;
    private ModernButton discardButton;
    private Label resolutionTitle;
    private VideoResolutionSelectorControl resolutionSelector;
    private Label bitrateTitle;
    private VideoBitrateSelectorControl bitrateSelector;
    private Label frameRateTitle;
    private VideoFrameRateSelectorControl frameRateSelector;
    private ContextHelpIcon resolutionTitleHelp;
    private ContextHelpIcon bitrateTitleHelp;
    private ContextHelpIcon frameRateTitleHelp;
    private Label uploadTitle;
    private VideoUploadModeSelectorControl uploadSelector;
    private Label qualityTitle;
    private Label audioStatus;
    private Label uploadOverride;
    private Panel videoDivider;
    private ContextHelpIcon uploadTitleHelp;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { components?.Dispose(); }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        resolutionTitleHelp = new ContextHelpIcon();
        bitrateTitleHelp = new ContextHelpIcon();
        frameRateTitleHelp = new ContextHelpIcon();
        uploadTitle = new Label();
        uploadSelector = new VideoUploadModeSelectorControl();
        qualityTitle = new Label();
        audioStatus = new Label();
        uploadOverride = new Label();
        videoDivider = new Panel();
        uploadTitleHelp = new ContextHelpIcon();

        card = new SurfacePanel();
        title = new Label();
        shellTitle = new Label();
        shellTitleHelp = new ContextHelpIcon();
        shellSelector = new PhoneShellSelectorControl();
        backendTitle = new Label();
        backendTitleHelp = new ContextHelpIcon();
        backendSelector = new DxBackendSelectorControl();
        audioTitle = new Label();
        audioSelector = new ModernDropDown();
        qualityStatus = new Label();
        status = new Label();
        applyButton = new ModernButton();
        discardButton = new ModernButton();
        resolutionTitle = new Label();
        resolutionSelector = new VideoResolutionSelectorControl();
        bitrateTitle = new Label();
        bitrateSelector = new VideoBitrateSelectorControl();
        frameRateTitle = new Label();
        frameRateSelector = new VideoFrameRateSelectorControl();
        card.SuspendLayout();
        SuspendLayout();
        // resolutionTitleHelp
        resolutionTitleHelp.Name = "resolutionTitleHelp";
        resolutionTitleHelp.Location = new Point(224, 30);
        resolutionTitleHelp.Size = new Size(22, 22);
        resolutionTitleHelp.HelpText = UiHelpContent.Resolution;
        resolutionTitleHelp.TargetLabel = resolutionTitle;
        resolutionTitleHelp.AccessibleName = "分辨率说明";
        // bitrateTitleHelp
        bitrateTitleHelp.Name = "bitrateTitleHelp";
        bitrateTitleHelp.Location = new Point(406, 30);
        bitrateTitleHelp.Size = new Size(22, 22);
        bitrateTitleHelp.HelpText = UiHelpContent.Bitrate;
        bitrateTitleHelp.TargetLabel = bitrateTitle;
        bitrateTitleHelp.AccessibleName = "码率说明";
        // frameRateTitleHelp
        frameRateTitleHelp.Name = "frameRateTitleHelp";
        frameRateTitleHelp.Location = new Point(526, 30);
        frameRateTitleHelp.Size = new Size(22, 22);
        frameRateTitleHelp.HelpText = UiHelpContent.FrameRate;
        frameRateTitleHelp.TargetLabel = frameRateTitle;
        frameRateTitleHelp.AccessibleName = "帧率说明";

        // card
        card.Location = new Point(0, 0);
        card.Size = new Size(596, 424);
        card.SurfaceColor = UiPalette.Surface;
        card.BorderColor = UiPalette.BorderSoft;
        card.CornerRadius = 14;
        card.Name = "card";
        // title
        title.Location = new Point(18, 14);
        title.Size = new Size(150, 25);
        title.Text = "媒体";
        title.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
        title.ForeColor = UiPalette.TextPrimary;
        title.BackColor = Color.Transparent;
        title.Name = "title";
        // qualityTitle
        qualityTitle.Name = "qualityTitle";
        qualityTitle.Text = "视频画质";
        qualityTitle.Location = new Point(43, 57);
        qualityTitle.Size = new Size(130, 32);
        qualityTitle.TextAlign = ContentAlignment.MiddleLeft;
        qualityTitle.ForeColor = UiPalette.TextPrimary;
        qualityTitle.BackColor = Color.Transparent;
        // resolutionTitle
        resolutionTitle.Location = new Point(174, 29);
        resolutionTitle.Size = new Size(80, 24);
        resolutionTitle.Text = "分辨率";
        resolutionTitle.ForeColor = UiPalette.TextSecondary;
        resolutionTitle.BackColor = Color.Transparent;
        resolutionTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
        resolutionTitle.Name = "resolutionTitle";
        // resolutionSelector
        resolutionSelector.Location = new Point(174, 56);
        resolutionSelector.Size = new Size(178, 34);
        resolutionSelector.Name = "resolutionSelector";
        resolutionSelector.AccessibleName = "分辨率";
        // bitrateTitle
        bitrateTitle.Location = new Point(370, 29);
        bitrateTitle.Size = new Size(64, 24);
        bitrateTitle.Text = "码率";
        bitrateTitle.ForeColor = UiPalette.TextSecondary;
        bitrateTitle.BackColor = Color.Transparent;
        bitrateTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
        bitrateTitle.Name = "bitrateTitle";
        // bitrateSelector
        bitrateSelector.Location = new Point(370, 56);
        bitrateSelector.Size = new Size(102, 34);
        bitrateSelector.Name = "bitrateSelector";
        bitrateSelector.AccessibleName = "码率";
        // frameRateTitle
        frameRateTitle.Location = new Point(490, 29);
        frameRateTitle.Size = new Size(64, 24);
        frameRateTitle.Text = "帧率";
        frameRateTitle.ForeColor = UiPalette.TextSecondary;
        frameRateTitle.BackColor = Color.Transparent;
        frameRateTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
        frameRateTitle.Name = "frameRateTitle";
        // frameRateSelector
        frameRateSelector.Location = new Point(490, 56);
        frameRateSelector.Size = new Size(90, 34);
        frameRateSelector.Name = "frameRateSelector";
        frameRateSelector.AccessibleName = "帧率";
        // qualityStatus
        qualityStatus.Location = new Point(174, 263);
        qualityStatus.Size = new Size(150, 40);
        qualityStatus.ForeColor = UiPalette.TextSecondary;
        qualityStatus.TextAlign = ContentAlignment.MiddleLeft;
        qualityStatus.BackColor = Color.Transparent;
        qualityStatus.Name = "qualityStatus";
        // status
        status.Location = new Point(18, 306);
        status.Size = new Size(562, 32);
        status.ForeColor = UiPalette.TextSecondary;
        status.BackColor = Color.Transparent;
        status.Name = "status";
        // discardButton
        discardButton.Location = new Point(333, 264);
        discardButton.Size = new Size(88, 38);
        discardButton.Text = "放弃";
        discardButton.Icon = UiIcons.Undo;
        discardButton.Name = "discardButton";
        // applyButton
        applyButton.Location = new Point(432, 264);
        applyButton.Size = new Size(148, 38);
        applyButton.Text = "应用";
        applyButton.Icon = UiIcons.CheckMark;
        applyButton.Primary = true;
        applyButton.Name = "applyButton";
        videoDivider.Name = "videoDivider";
        videoDivider.Location = new Point(18, 340);
        videoDivider.Size = new Size(562, 1);
        videoDivider.BackColor = UiPalette.BorderSoft;
        uploadTitle.Name = "uploadTitle";
        uploadTitle.Text = "显卡处理方式";
        uploadTitle.Location = new Point(43, 110);
        uploadTitle.Size = new Size(130, 36);
        uploadTitle.ForeColor = UiPalette.TextPrimary;
        uploadTitle.BackColor = Color.Transparent;
        uploadTitleHelp.Name = "uploadTitleHelp";
        uploadTitleHelp.Size = new Size(22, 22);
        uploadTitleHelp.HelpText = "调整手机画面送入显卡的方式。浮窗闪退或软件崩溃时，可以尝试切换。";
        uploadTitleHelp.TargetLabel = uploadTitle;
        uploadTitleHelp.AccessibleName = "显卡处理方式说明";
        uploadSelector.Name = "uploadSelector";
        uploadSelector.Location = new Point(174, 110);
        uploadSelector.Size = new Size(406, 36);
        uploadOverride.Name = "uploadOverride";
        uploadOverride.Location = new Point(174, 148);
        uploadOverride.Size = new Size(406, 20);
        uploadOverride.TextAlign = ContentAlignment.MiddleLeft;
        uploadOverride.ForeColor = UiPalette.Warning;
        uploadOverride.BackColor = Color.Transparent;
        backendTitle.Location = new Point(43, 170);
        backendTitle.Size = new Size(130, 36);
        backendTitle.Text = "SteamVR 输出";
        backendTitle.ForeColor = UiPalette.TextPrimary;
        backendTitle.TextAlign = ContentAlignment.MiddleLeft;
        backendTitle.BackColor = Color.Transparent;
        backendTitleHelp.Name = "backendTitleHelp";
        backendTitleHelp.Size = new Size(22, 22);
        backendTitleHelp.HelpText = "默认使用 DX11。如果 VR 浮窗显示异常，可尝试 DX12。DX12 不可用或首帧提交失败时，软件会自动切回 DX11。此设置不影响桌面投屏。";
        backendTitleHelp.TargetLabel = backendTitle;
        backendTitleHelp.AccessibleName = "SteamVR 输出说明";
        backendSelector.Name = "backendSelector";
        backendSelector.Location = new Point(174, 170);
        backendSelector.Size = new Size(406, 36);
        audioTitle.Location = new Point(43, 345);
        audioTitle.Size = new Size(130, 34);
        audioTitle.Text = "手机音频输出";
        audioTitle.ForeColor = UiPalette.TextPrimary;
        audioTitle.TextAlign = ContentAlignment.MiddleLeft;
        audioTitle.BackColor = Color.Transparent;
        audioSelector.Name = "audioSelector";
        audioSelector.AccessibleName = "手机音频输出";
        audioSelector.FlatStyle = FlatStyle.Flat;
        audioSelector.BackColor = UiPalette.Surface;
        audioSelector.ForeColor = UiPalette.TextPrimary;
        audioSelector.Location = new Point(174, 345);
        audioSelector.Size = new Size(406, 34);
        audioStatus.Name = "audioStatus";
        audioStatus.Location = new Point(174, 383);
        audioStatus.Size = new Size(406, 38);
        audioStatus.ForeColor = UiPalette.TextSecondary;
        audioStatus.BackColor = Color.Transparent;
        shellTitle.Name = "shellTitle";
        shellTitle.Location = new Point(43, 218);
        shellTitle.Size = new Size(130, 36);
        shellTitle.Text = "手机外壳";
        shellTitle.ForeColor = UiPalette.TextPrimary;
        shellTitle.TextAlign = ContentAlignment.MiddleLeft;
        shellTitle.BackColor = Color.Transparent;
        shellTitleHelp.Name = "shellTitleHelp";
        shellTitleHelp.Size = new Size(22, 22);
        shellTitleHelp.HelpText = "简约为窄边框，华丽为金属边框并带有侧键。点击应用后，正在投屏的 VR 画面会自动重启。";
        shellTitleHelp.TargetLabel = shellTitle;
        shellTitleHelp.AccessibleName = "手机外壳说明";
        shellSelector.Name = "shellSelector";
        shellSelector.AccessibleName = "手机外壳";
        shellSelector.Location = new Point(174, 218);
        shellSelector.Size = new Size(406, 36);
        card.Controls.Add(shellTitle);
        card.Controls.Add(shellTitleHelp);
        card.Controls.Add(shellSelector);
        card.Controls.Add(backendTitle);
        card.Controls.Add(backendTitleHelp);
        card.Controls.Add(backendSelector);
        card.Controls.Add(audioTitle);
        card.Controls.Add(audioSelector);
        card.Controls.Add(videoDivider);
        card.Controls.Add(uploadTitle);
        card.Controls.Add(uploadTitleHelp);
        card.Controls.Add(uploadSelector);
        card.Controls.Add(qualityTitle);
        card.Controls.Add(audioStatus);
        card.Controls.Add(uploadOverride);
        card.Controls.Add(resolutionTitleHelp);
        card.Controls.Add(bitrateTitleHelp);
        card.Controls.Add(frameRateTitleHelp);
        card.Controls.Add(title);
        card.Controls.Add(qualityStatus);
        card.Controls.Add(status);
        card.Controls.Add(discardButton);
        card.Controls.Add(applyButton);
        card.Controls.Add(resolutionTitle);
        card.Controls.Add(resolutionSelector);
        card.Controls.Add(bitrateTitle);
        card.Controls.Add(bitrateSelector);
        card.Controls.Add(frameRateTitle);
        card.Controls.Add(frameRateSelector);
        // VideoPageView
        AutoScaleMode = AutoScaleMode.None;
        BackColor = UiPalette.Window;
        Size = new Size(596, 424);
        Name = "VideoPageView";
        Controls.Add(card);
        card.ResumeLayout(false);
        ResumeLayout(false);
    }
}
