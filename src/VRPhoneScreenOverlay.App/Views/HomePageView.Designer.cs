#nullable disable

namespace VRPhoneScreenOverlay.App.Views;

partial class HomePageView
{
    private System.ComponentModel.IContainer components = null;
    private ModernButton motionButton;
    private ModernToggle inertiaToggle;
    private PlayspaceMotionView motionPanel;
    private ModernButton wirelessButton;
    private WirelessConnectionView wirelessPanel;
    private SurfacePanel deviceCard = null!;
    private Label deviceTitle = null!;
    private SurfacePanel adbChip = null!;
    private SignalLabel phoneStatus = null!;
    private Label adbDetail = null!;
    private Label phoneTitle = null!;
    private Label phoneDetails = null!;
    private Panel phoneDivider = null!;
    private SurfacePanel videoChip = null!;
    private ModernIconView videoIcon = null!;
    private Label videoTitle = null!;
    private SignalLabel videoStatus = null!;
    private Panel videoDivider = null!;
    private SurfacePanel audioChip = null!;
    private ModernIconView audioIcon = null!;
    private Label audioTitle = null!;
    private SignalLabel audioStatus = null!;
    private Panel audioDivider = null!;
    private SurfacePanel controlChip = null!;
    private ModernIconView controlIcon = null!;
    private Label controlTitle = null!;
    private SignalLabel controlStatus = null!;
    private Panel controlDivider = null!;
    private SurfacePanel steamVrChip = null!;
    private ModernIconView steamVrIcon = null!;
    private Label steamVrTitle = null!;
    private SignalLabel steamVrStatus = null!;
    private ModernButton desktopButton = null!;
    private ModernButton openOverlayButton = null!;
    private SurfacePanel metricsCard = null!;
    private Label metricsTitle = null!;
    private Label trendWindow = null!;
    private SurfacePanel resolutionCard = null!;
    private Label resolutionTitle = null!;
    private MetricLabel metricResolution = null!;
    private SurfacePanel bitrateCard = null!;
    private Label bitrateTitle = null!;
    private MetricLabel metricBitrate = null!;
    private SurfacePanel frameRateCard = null!;
    private Label frameRateTitle = null!;
    private MetricLabel metricFrameRate = null!;
    private SurfacePanel latencyCard = null!;
    private Label latencyTitle = null!;
    private MetricLabel metricLatency = null!;
    private SurfacePanel playspaceCard = null!;
    private Label playspaceTitle = null!;
    private Label playspaceStatusTitle = null!;
    private Label playspaceStatus = null!;
    private ModernToggle playspaceToggle = null!;
    private Panel playspaceDivider = null!;
    private Label coordinateTitle = null!;
    private Label playspaceCoordinates = null!;
    private Label inertiaTitle = null!;

    private ContextHelpIcon playspaceStatusTitleHelp;
    private ContextHelpIcon inertiaTitleHelp;
    private ContextHelpIcon coordinateTitleHelp;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        playspaceStatusTitleHelp = new ContextHelpIcon();
        inertiaTitleHelp = new ContextHelpIcon();
        coordinateTitleHelp = new ContextHelpIcon();

        motionButton = new ModernButton();
        inertiaToggle = new ModernToggle();
        motionPanel = new PlayspaceMotionView();
        wirelessButton = new ModernButton();
        wirelessPanel = new WirelessConnectionView();
        deviceCard = new SurfacePanel();
        deviceTitle = new Label();
        adbChip = new SurfacePanel();
        phoneStatus = new SignalLabel();
        adbDetail = new Label();
        phoneTitle = new Label();
        phoneDetails = new Label();
        phoneDivider = new Panel();
        videoChip = new SurfacePanel();
        videoIcon = new ModernIconView();
        videoTitle = new Label();
        videoStatus = new SignalLabel();
        videoDivider = new Panel();
        audioChip = new SurfacePanel();
        audioIcon = new ModernIconView();
        audioTitle = new Label();
        audioStatus = new SignalLabel();
        audioDivider = new Panel();
        controlChip = new SurfacePanel();
        controlIcon = new ModernIconView();
        controlTitle = new Label();
        controlStatus = new SignalLabel();
        controlDivider = new Panel();
        steamVrChip = new SurfacePanel();
        steamVrIcon = new ModernIconView();
        steamVrTitle = new Label();
        steamVrStatus = new SignalLabel();
        desktopButton = new ModernButton();
        openOverlayButton = new ModernButton();
        metricsCard = new SurfacePanel();
        metricsTitle = new Label();
        trendWindow = new Label();
        resolutionCard = new SurfacePanel();
        resolutionTitle = new Label();
        metricResolution = new MetricLabel();
        bitrateCard = new SurfacePanel();
        bitrateTitle = new Label();
        metricBitrate = new MetricLabel();
        frameRateCard = new SurfacePanel();
        frameRateTitle = new Label();
        metricFrameRate = new MetricLabel();
        latencyCard = new SurfacePanel();
        latencyTitle = new Label();
        metricLatency = new MetricLabel();
        playspaceCard = new SurfacePanel();
        playspaceTitle = new Label();
        playspaceStatusTitle = new Label();
        playspaceStatus = new Label();
        playspaceToggle = new ModernToggle();
        playspaceDivider = new Panel();
        coordinateTitle = new Label();
        playspaceCoordinates = new Label();
        inertiaTitle = new Label();
        deviceCard.SuspendLayout();
        adbChip.SuspendLayout();
        videoChip.SuspendLayout();
        audioChip.SuspendLayout();
        controlChip.SuspendLayout();
        steamVrChip.SuspendLayout();
        metricsCard.SuspendLayout();
        resolutionCard.SuspendLayout();
        bitrateCard.SuspendLayout();
        frameRateCard.SuspendLayout();
        latencyCard.SuspendLayout();
        playspaceCard.SuspendLayout();
        SuspendLayout();
        // playspaceStatusTitleHelp
        playspaceStatusTitleHelp.Name = "playspaceStatusTitleHelp";
        playspaceStatusTitleHelp.Location = new Point(76, 45);
        playspaceStatusTitleHelp.Size = new Size(22, 22);
        playspaceStatusTitleHelp.HelpText = UiHelpContent.Drag;
        playspaceStatusTitleHelp.TargetLabel = playspaceStatusTitle;
        playspaceStatusTitleHelp.AccessibleName = "空间拖拽说明";
        // inertiaTitleHelp
        inertiaTitleHelp.Name = "inertiaTitleHelp";
        inertiaTitleHelp.Location = new Point(128, 85);
        inertiaTitleHelp.Size = new Size(22, 22);
        inertiaTitleHelp.HelpText = UiHelpContent.Inertia;
        inertiaTitleHelp.TargetLabel = inertiaTitle;
        inertiaTitleHelp.AccessibleName = "惯性与重力说明";
        // coordinateTitleHelp
        coordinateTitleHelp.Name = "coordinateTitleHelp";
        coordinateTitleHelp.Location = new Point(82, 120);
        coordinateTitleHelp.Size = new Size(22, 22);
        coordinateTitleHelp.HelpText = UiHelpContent.Coordinates;
        coordinateTitleHelp.TargetLabel = coordinateTitle;
        coordinateTitleHelp.AccessibleName = "空间坐标说明";

        // deviceCard
        deviceCard.BorderColor = UiPalette.BorderSoft;
        deviceCard.Controls.Add(deviceTitle);
        deviceCard.Controls.Add(adbChip);
        deviceCard.Controls.Add(phoneDivider);
        deviceCard.Controls.Add(videoChip);
        deviceCard.Controls.Add(videoTitle);
        deviceCard.Controls.Add(videoStatus);
        deviceCard.Controls.Add(videoDivider);
        deviceCard.Controls.Add(audioChip);
        deviceCard.Controls.Add(audioTitle);
        deviceCard.Controls.Add(audioStatus);
        deviceCard.Controls.Add(audioDivider);
        deviceCard.Controls.Add(controlChip);
        deviceCard.Controls.Add(controlTitle);
        deviceCard.Controls.Add(controlStatus);
        deviceCard.Controls.Add(controlDivider);
        deviceCard.Controls.Add(steamVrChip);
        deviceCard.Controls.Add(steamVrTitle);
        deviceCard.Controls.Add(steamVrStatus);
        deviceCard.Controls.Add(openOverlayButton);
        deviceCard.CornerRadius = 14;
        deviceCard.Location = new Point(0, 0);
        deviceCard.Name = "deviceCard";
        deviceCard.Size = new Size(354, 424);
        deviceCard.SurfaceColor = UiPalette.Surface;
        deviceCard.Controls.Add(wirelessButton);
        wirelessButton.Location = new Point(220, 8);
        wirelessButton.Size = new Size(120, 36);
        wirelessButton.Text = "连接管理";
        wirelessButton.Icon = UiIcons.Link;
        wirelessButton.Name = "wirelessButton";
        wirelessPanel.Location = Point.Empty;
        wirelessPanel.Visible = false;
        wirelessPanel.Name = "wirelessPanel";
        Controls.Add(wirelessPanel);
        // deviceTitle
        deviceTitle.AutoSize = false;
        deviceTitle.BackColor = Color.Transparent;
        deviceTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        deviceTitle.ForeColor = UiPalette.TextPrimary;
        deviceTitle.Location = new Point(16, 15);
        deviceTitle.Name = "deviceTitle";
        deviceTitle.Size = new Size(196, 26);
        deviceTitle.Text = "设备与链路";
        deviceTitle.UseMnemonic = false;
        // adbChip
        adbChip.Controls.Add(phoneDetails);
        adbChip.Controls.Add(phoneTitle);
        adbChip.Controls.Add(desktopButton);
        adbChip.Controls.Add(phoneStatus);
        adbChip.Controls.Add(adbDetail);
        adbChip.BorderColor = UiPalette.Border;
        adbChip.CornerRadius = 12;
        adbChip.Location = new Point(16, 52);
        adbChip.Name = "adbChip";
        adbChip.Size = new Size(322, 110);
        adbChip.SurfaceColor = UiPalette.SurfaceRaised;
        // phoneStatus
        phoneStatus.AutoSize = false;
        phoneStatus.BackColor = Color.Transparent;
        phoneStatus.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        phoneStatus.ForeColor = UiPalette.Info;
        phoneStatus.Location = new Point(12, 6);
        phoneStatus.Name = "phoneStatus";
        phoneStatus.Size = new Size(179, 22);
        phoneStatus.Text = "ADB 等待设备";
        phoneStatus.TextAlign = ContentAlignment.MiddleLeft;
        phoneStatus.UseMnemonic = false;
        // adbDetail
        adbDetail.AutoEllipsis = true;
        adbDetail.BackColor = Color.Transparent;
        adbDetail.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        adbDetail.ForeColor = UiPalette.Info;
        adbDetail.Location = new Point(214, 6);
        adbDetail.Name = "adbDetail";
        adbDetail.Size = new Size(95, 22);
        adbDetail.Text = "";
        adbDetail.TextAlign = ContentAlignment.MiddleRight;
        adbDetail.UseMnemonic = false;
        // phoneTitle
        phoneTitle.AutoSize = false;
        phoneTitle.BackColor = Color.Transparent;
        phoneTitle.Font = new Font("Microsoft YaHei UI", 13.5F, FontStyle.Bold, GraphicsUnit.Point);
        phoneTitle.ForeColor = UiPalette.TextPrimary;
        phoneTitle.Location = new Point(10, 34);
        phoneTitle.Name = "phoneTitle";
        phoneTitle.AutoEllipsis = true;
        phoneTitle.Size = new Size(184, 30);
        phoneTitle.Text = "手机";
        phoneTitle.UseMnemonic = false;
        // phoneDetails
        phoneDetails.AutoSize = false;
        phoneDetails.BackColor = Color.Transparent;
        phoneDetails.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        phoneDetails.ForeColor = UiPalette.TextSecondary;
        phoneDetails.Location = new Point(10, 70);
        phoneDetails.Name = "phoneDetails";
        phoneDetails.AutoEllipsis = true;
        phoneDetails.Size = new Size(302, 36);
        phoneDetails.Text = "未选择手机";
        phoneDetails.UseMnemonic = false;
        // phoneDivider
        phoneDivider.BackColor = UiPalette.BorderSoft;
        phoneDivider.Location = new Point(16, 169);
        phoneDivider.Name = "phoneDivider";
        phoneDivider.Size = new Size(322, 1);
        // videoChip
        videoChip.BorderColor = UiPalette.Border;
        videoChip.Controls.Add(videoIcon);
        videoChip.CornerRadius = 10;
        videoChip.Location = new Point(16, 180);
        videoChip.Name = "videoChip";
        videoChip.Size = new Size(32, 32);
        videoChip.SurfaceColor = UiPalette.SurfaceRaised;
        // videoIcon
        videoIcon.BackColor = Color.Transparent;
        videoIcon.Icon = UiIcons.Video;
        videoIcon.IconColor = UiPalette.Focus;
        videoIcon.Location = new Point(5, 5);
        videoIcon.Name = "videoIcon";
        videoIcon.Size = new Size(22, 22);
        // videoTitle
        videoTitle.AutoSize = false;
        videoTitle.BackColor = Color.Transparent;
        videoTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        videoTitle.ForeColor = UiPalette.TextPrimary;
        videoTitle.Location = new Point(58, 185);
        videoTitle.Name = "videoTitle";
        videoTitle.Size = new Size(126, 24);
        videoTitle.Text = "视频流";
        videoTitle.UseMnemonic = false;
        // videoStatus
        videoStatus.AutoSize = false;
        videoStatus.BackColor = Color.Transparent;
        videoStatus.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        videoStatus.ForeColor = UiPalette.TextPrimary;
        videoStatus.Location = new Point(186, 184);
        videoStatus.Name = "videoStatus";
        videoStatus.Size = new Size(149, 24);
        videoStatus.Text = "未运行";
        videoStatus.TextAlign = ContentAlignment.MiddleRight;
        videoStatus.UseMnemonic = false;
        // videoDivider
        videoDivider.BackColor = UiPalette.BorderSoft;
        videoDivider.Location = new Point(16, 221);
        videoDivider.Name = "videoDivider";
        videoDivider.Size = new Size(322, 1);
        // audioChip
        audioChip.BorderColor = UiPalette.Border;
        audioChip.Controls.Add(audioIcon);
        audioChip.CornerRadius = 10;
        audioChip.Location = new Point(16, 231);
        audioChip.Name = "audioChip";
        audioChip.Size = new Size(32, 32);
        audioChip.SurfaceColor = UiPalette.SurfaceRaised;
        // audioIcon
        audioIcon.BackColor = Color.Transparent;
        audioIcon.Icon = UiIcons.Audio;
        audioIcon.IconColor = UiPalette.Focus;
        audioIcon.Location = new Point(5, 5);
        audioIcon.Name = "audioIcon";
        audioIcon.Size = new Size(22, 22);
        // audioTitle
        audioTitle.AutoSize = false;
        audioTitle.BackColor = Color.Transparent;
        audioTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        audioTitle.ForeColor = UiPalette.TextPrimary;
        audioTitle.Location = new Point(58, 236);
        audioTitle.Name = "audioTitle";
        audioTitle.Size = new Size(126, 24);
        audioTitle.Text = "音频流";
        audioTitle.UseMnemonic = false;
        // audioStatus
        audioStatus.AutoSize = false;
        audioStatus.BackColor = Color.Transparent;
        audioStatus.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        audioStatus.ForeColor = UiPalette.TextPrimary;
        audioStatus.Location = new Point(186, 235);
        audioStatus.Name = "audioStatus";
        audioStatus.Size = new Size(149, 24);
        audioStatus.Text = "未运行";
        audioStatus.TextAlign = ContentAlignment.MiddleRight;
        audioStatus.UseMnemonic = false;
        // audioDivider
        audioDivider.BackColor = UiPalette.BorderSoft;
        audioDivider.Location = new Point(16, 272);
        audioDivider.Name = "audioDivider";
        audioDivider.Size = new Size(322, 1);
        // controlChip
        controlChip.BorderColor = UiPalette.Border;
        controlChip.Controls.Add(controlIcon);
        controlChip.CornerRadius = 10;
        controlChip.Location = new Point(16, 282);
        controlChip.Name = "controlChip";
        controlChip.Size = new Size(32, 32);
        controlChip.SurfaceColor = UiPalette.SurfaceRaised;
        // controlIcon
        controlIcon.BackColor = Color.Transparent;
        controlIcon.Icon = UiIcons.Control;
        controlIcon.IconColor = UiPalette.Focus;
        controlIcon.Location = new Point(5, 5);
        controlIcon.Name = "controlIcon";
        controlIcon.Size = new Size(22, 22);
        // controlTitle
        controlTitle.AutoSize = false;
        controlTitle.BackColor = Color.Transparent;
        controlTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        controlTitle.ForeColor = UiPalette.TextPrimary;
        controlTitle.Location = new Point(58, 287);
        controlTitle.Name = "controlTitle";
        controlTitle.Size = new Size(126, 24);
        controlTitle.Text = "控制流";
        controlTitle.UseMnemonic = false;
        // controlStatus
        controlStatus.AutoSize = false;
        controlStatus.BackColor = Color.Transparent;
        controlStatus.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        controlStatus.ForeColor = UiPalette.TextPrimary;
        controlStatus.Location = new Point(186, 286);
        controlStatus.Name = "controlStatus";
        controlStatus.Size = new Size(149, 24);
        controlStatus.Text = "未运行";
        controlStatus.TextAlign = ContentAlignment.MiddleRight;
        controlStatus.UseMnemonic = false;
        // controlDivider
        controlDivider.BackColor = UiPalette.BorderSoft;
        controlDivider.Location = new Point(16, 323);
        controlDivider.Name = "controlDivider";
        controlDivider.Size = new Size(322, 1);
        // steamVrChip
        steamVrChip.BorderColor = UiPalette.Border;
        steamVrChip.Controls.Add(steamVrIcon);
        steamVrChip.CornerRadius = 10;
        steamVrChip.Location = new Point(16, 352);
        steamVrChip.Name = "steamVrChip";
        steamVrChip.Size = new Size(32, 32);
        steamVrChip.SurfaceColor = UiPalette.VioletSurface;
        // steamVrIcon
        steamVrIcon.BackColor = Color.Transparent;
        steamVrIcon.Icon = UiIcons.SteamVr;
        steamVrIcon.IconColor = UiPalette.Lavender;
        steamVrIcon.Location = new Point(5, 5);
        steamVrIcon.Name = "steamVrIcon";
        steamVrIcon.Size = new Size(22, 22);
        // steamVrTitle
        steamVrTitle.AutoSize = false;
        steamVrTitle.BackColor = Color.Transparent;
        steamVrTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
        steamVrTitle.ForeColor = UiPalette.TextPrimary;
        steamVrTitle.Location = new Point(58, 344);
        steamVrTitle.Name = "steamVrTitle";
        steamVrTitle.Size = new Size(137, 22);
        steamVrTitle.Text = "SteamVR";
        steamVrTitle.UseMnemonic = false;
        // steamVrStatus
        steamVrStatus.AutoSize = false;
        steamVrStatus.BackColor = Color.Transparent;
        steamVrStatus.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        steamVrStatus.ForeColor = UiPalette.TextPrimary;
        steamVrStatus.Location = new Point(58, 367);
        steamVrStatus.Name = "steamVrStatus";
        steamVrStatus.Size = new Size(137, 21);
        steamVrStatus.Text = "等待连接";
        steamVrStatus.TextAlign = ContentAlignment.MiddleLeft;
        steamVrStatus.UseMnemonic = false;
        // desktopButton
        desktopButton.Icon = UiIcons.Desktop;
        desktopButton.Location = new Point(198, 29);
        desktopButton.Name = "desktopButton";
        desktopButton.Size = new Size(114, 37);
        desktopButton.Text = "桌面投屏";
        desktopButton.Enabled = false;
        // openOverlayButton
        openOverlayButton.Icon = UiIcons.Vr;
        openOverlayButton.Location = new Point(200, 341);
        openOverlayButton.Name = "openOverlayButton";
        openOverlayButton.Size = new Size(140, 48);
        openOverlayButton.Text = "打开 VR 浮窗";
        // metricsCard
        metricsCard.BorderColor = UiPalette.BorderSoft;
        metricsCard.Controls.Add(metricsTitle);
        metricsCard.Controls.Add(trendWindow);
        trendWindow.Location = new Point(145, 11);
        trendWindow.Size = new Size(70, 24);
        trendWindow.Name = "trendWindow";
        trendWindow.Text = "近 30 秒";
        trendWindow.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        trendWindow.TextAlign = ContentAlignment.MiddleRight;
        trendWindow.BackColor = Color.Transparent;
        trendWindow.ForeColor = UiPalette.Info;
        metricsCard.Controls.Add(resolutionCard);
        metricsCard.Controls.Add(bitrateCard);
        metricsCard.Controls.Add(frameRateCard);
        metricsCard.Controls.Add(latencyCard);
        metricsCard.CornerRadius = 14;
        metricsCard.Location = new Point(366, 0);
        metricsCard.Name = "metricsCard";
        metricsCard.Size = new Size(230, 196);
        metricsCard.SurfaceColor = UiPalette.Surface;
        // metricsTitle
        metricsTitle.AutoSize = false;
        metricsTitle.BackColor = Color.Transparent;
        metricsTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        metricsTitle.ForeColor = UiPalette.TextPrimary;
        metricsTitle.Location = new Point(14, 12);
        metricsTitle.Name = "metricsTitle";
        metricsTitle.Size = new Size(128, 25);
        metricsTitle.Text = "运行数据";
        // resolutionCard
        resolutionCard.BorderColor = Color.Transparent;
        resolutionCard.Controls.Add(resolutionTitle);
        resolutionCard.Controls.Add(metricResolution);
        resolutionCard.CornerRadius = 10;
        resolutionCard.Location = new Point(14, 41);
        resolutionCard.Name = "resolutionCard";
        resolutionCard.Size = new Size(97, 70);
        resolutionCard.SurfaceColor = Color.Transparent;
        // resolutionTitle
        resolutionTitle.AutoSize = false;
        resolutionTitle.BackColor = Color.Transparent;
        resolutionTitle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        resolutionTitle.ForeColor = UiPalette.TextSecondary;
        resolutionTitle.Location = new Point(2, 0);
        resolutionTitle.Name = "resolutionTitle";
        resolutionTitle.Size = new Size(95, 20);
        resolutionTitle.Text = "分辨率";
        // metricResolution
        metricResolution.AutoSize = false;
        metricResolution.BackColor = Color.Transparent;
        metricResolution.Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        metricResolution.ForeColor = UiPalette.TextPrimary;
        metricResolution.Location = new Point(2, 20);
        metricResolution.Name = "metricResolution";
        metricResolution.Size = new Size(95, 48);
        metricResolution.Text = "--";
        metricResolution.TextAlign = ContentAlignment.MiddleLeft;
        // bitrateCard
        bitrateCard.BorderColor = Color.Transparent;
        bitrateCard.Controls.Add(bitrateTitle);
        bitrateCard.Controls.Add(metricBitrate);
        bitrateCard.CornerRadius = 10;
        bitrateCard.Location = new Point(119, 41);
        bitrateCard.Name = "bitrateCard";
        bitrateCard.Size = new Size(97, 70);
        bitrateCard.SurfaceColor = Color.Transparent;
        // bitrateTitle
        bitrateTitle.AutoSize = false;
        bitrateTitle.BackColor = Color.Transparent;
        bitrateTitle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        bitrateTitle.ForeColor = UiPalette.TextSecondary;
        bitrateTitle.Location = new Point(2, 0);
        bitrateTitle.Name = "bitrateTitle";
        bitrateTitle.Size = new Size(95, 20);
        bitrateTitle.Text = "平均码率";
        // metricBitrate
        metricBitrate.AutoSize = false;
        metricBitrate.BackColor = Color.Transparent;
        metricBitrate.Font = new Font("Microsoft YaHei UI", 11.5F, FontStyle.Bold, GraphicsUnit.Point);
        metricBitrate.ForeColor = UiPalette.TextPrimary;
        metricBitrate.Location = new Point(2, 20);
        metricBitrate.Name = "metricBitrate";
        metricBitrate.Size = new Size(95, 48);
        metricBitrate.Text = "--";
        metricBitrate.TextAlign = ContentAlignment.MiddleLeft;
        // frameRateCard
        frameRateCard.BorderColor = Color.Transparent;
        frameRateCard.Controls.Add(frameRateTitle);
        frameRateCard.Controls.Add(metricFrameRate);
        frameRateCard.CornerRadius = 10;
        frameRateCard.Location = new Point(14, 117);
        frameRateCard.Name = "frameRateCard";
        frameRateCard.Size = new Size(97, 70);
        frameRateCard.SurfaceColor = Color.Transparent;
        // frameRateTitle
        frameRateTitle.AutoSize = false;
        frameRateTitle.BackColor = Color.Transparent;
        frameRateTitle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        frameRateTitle.ForeColor = UiPalette.TextSecondary;
        frameRateTitle.Location = new Point(2, 0);
        frameRateTitle.Name = "frameRateTitle";
        frameRateTitle.Size = new Size(95, 20);
        frameRateTitle.Text = "近期帧率";
        // metricFrameRate
        metricFrameRate.AutoSize = false;
        metricFrameRate.BackColor = Color.Transparent;
        metricFrameRate.Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
        metricFrameRate.ForeColor = UiPalette.TextPrimary;
        metricFrameRate.Location = new Point(2, 20);
        metricFrameRate.Name = "metricFrameRate";
        metricFrameRate.Size = new Size(95, 48);
        metricFrameRate.Text = "--";
        metricFrameRate.TextAlign = ContentAlignment.MiddleLeft;
        // latencyCard
        latencyCard.BorderColor = Color.Transparent;
        latencyCard.Controls.Add(latencyTitle);
        latencyCard.Controls.Add(metricLatency);
        latencyCard.CornerRadius = 10;
        latencyCard.Location = new Point(119, 117);
        latencyCard.Name = "latencyCard";
        latencyCard.Size = new Size(97, 70);
        latencyCard.SurfaceColor = Color.Transparent;
        // latencyTitle
        latencyTitle.AutoSize = false;
        latencyTitle.BackColor = Color.Transparent;
        latencyTitle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        latencyTitle.ForeColor = UiPalette.TextSecondary;
        latencyTitle.Location = new Point(2, 0);
        latencyTitle.Name = "latencyTitle";
        latencyTitle.Size = new Size(95, 20);
        latencyTitle.Text = "平均提交延迟";
        // metricLatency
        metricLatency.AutoSize = false;
        metricLatency.BackColor = Color.Transparent;
        metricLatency.Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
        metricLatency.ForeColor = UiPalette.TextPrimary;
        metricLatency.Location = new Point(2, 20);
        metricLatency.Name = "metricLatency";
        metricLatency.Size = new Size(95, 48);
        metricLatency.Text = "--";
        metricLatency.TextAlign = ContentAlignment.MiddleLeft;
        motionButton.Location = new Point(16, 174);
        motionButton.Name = "motionButton";
        motionButton.Size = new Size(198, 30);
        motionButton.Text = "拖拽设置";
        motionButton.Icon = UiIcons.Tune;
        motionPanel.Location = Point.Empty;
        motionPanel.Name = "motionPanel";
        motionPanel.Size = new Size(596, 424);
        motionPanel.Visible = false;
        Controls.Add(motionPanel);
        playspaceCard.Controls.Add(playspaceStatusTitleHelp);
        playspaceCard.Controls.Add(inertiaTitleHelp);
        playspaceCard.Controls.Add(coordinateTitleHelp);
        playspaceCard.Controls.Add(motionButton);
        inertiaToggle.Location = new Point(158, 79);
        inertiaToggle.Size = new Size(56, 32);
        inertiaToggle.Name = "inertiaToggle";
        inertiaToggle.Text = "关闭";
        playspaceCard.Controls.Add(inertiaToggle);
        // playspaceCard
        playspaceCard.BorderColor = UiPalette.BorderSoft;
        playspaceCard.Controls.Add(playspaceTitle);
        playspaceCard.Controls.Add(playspaceStatusTitle);
        playspaceCard.Controls.Add(playspaceStatus);
        playspaceCard.Controls.Add(playspaceToggle);
        playspaceCard.Controls.Add(playspaceDivider);
        playspaceCard.Controls.Add(coordinateTitle);
        playspaceCard.Controls.Add(playspaceCoordinates);
        playspaceCard.Controls.Add(inertiaTitle);
        playspaceCard.CornerRadius = 14;
        playspaceCard.Location = new Point(366, 208);
        playspaceCard.Name = "playspaceCard";
        playspaceCard.Size = new Size(230, 216);
        playspaceCard.SurfaceColor = UiPalette.Surface;
        // playspaceTitle
        playspaceTitle.AutoSize = false;
        playspaceTitle.BackColor = Color.Transparent;
        playspaceTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        playspaceTitle.ForeColor = UiPalette.TextPrimary;
        playspaceTitle.Location = new Point(14, 10);
        playspaceTitle.Name = "playspaceTitle";
        playspaceTitle.Size = new Size(128, 24);
        playspaceTitle.Text = "空间拖拽";
        // playspaceStatusTitle
        playspaceStatusTitle.AutoSize = false;
        playspaceStatusTitle.BackColor = Color.Transparent;
        playspaceStatusTitle.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        playspaceStatusTitle.ForeColor = UiPalette.TextPrimary;
        playspaceStatusTitle.Location = new Point(16, 44);
        playspaceStatusTitle.Name = "playspaceStatusTitle";
        playspaceStatusTitle.Size = new Size(44, 24);
        playspaceStatusTitle.Text = "总开关";
        // playspaceStatus
        playspaceStatus.AutoSize = false;
        playspaceStatus.BackColor = Color.Transparent;
        playspaceStatus.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        playspaceStatus.ForeColor = UiPalette.TextPrimary;
        playspaceStatus.Location = new Point(16, 120);
        playspaceStatus.Name = "playspaceStatus";
        playspaceStatus.Size = new Size(86, 24);
        playspaceStatus.Text = "已关闭";
        playspaceStatus.Visible = false;
        // playspaceToggle
        playspaceToggle.Location = new Point(158, 39);
        playspaceToggle.Name = "playspaceToggle";
        playspaceToggle.Size = new Size(56, 32);
        playspaceToggle.Text = "关闭";
        // playspaceDivider
        playspaceDivider.BackColor = UiPalette.BorderSoft;
        playspaceDivider.Location = new Point(16, 116);
        playspaceDivider.Name = "playspaceDivider";
        playspaceDivider.Size = new Size(198, 1);
        // coordinateTitle
        coordinateTitle.AutoSize = false;
        coordinateTitle.BackColor = Color.Transparent;
        coordinateTitle.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
        coordinateTitle.ForeColor = UiPalette.TextPrimary;
        coordinateTitle.Location = new Point(16, 122);
        coordinateTitle.Name = "coordinateTitle";
        coordinateTitle.Size = new Size(60, 18);
        coordinateTitle.Text = "坐标";
        // playspaceCoordinates
        playspaceCoordinates.AutoSize = false;
        playspaceCoordinates.BackColor = Color.Transparent;
        playspaceCoordinates.Font = new Font("Microsoft YaHei UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        playspaceCoordinates.ForeColor = UiPalette.TextPrimary;
        playspaceCoordinates.Location = new Point(16, 146);
        playspaceCoordinates.Name = "playspaceCoordinates";
        playspaceCoordinates.Size = new Size(198, 24);
        playspaceCoordinates.Text = "X --   Y --   Z --";
        playspaceCoordinates.TextAlign = ContentAlignment.MiddleLeft;
        // inertiaTitle
        inertiaTitle.AutoSize = false;
        inertiaTitle.BackColor = Color.Transparent;
        inertiaTitle.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        inertiaTitle.ForeColor = UiPalette.TextPrimary;
        inertiaTitle.Location = new Point(16, 84);
        inertiaTitle.Name = "inertiaTitle";
        inertiaTitle.Size = new Size(104, 28);
        inertiaTitle.Text = "惯性与重力";
        // HomePageView
        AutoScaleMode = AutoScaleMode.None;
        AutoSize = false;
        BackColor = UiPalette.Window;
        Controls.Add(deviceCard);
        Controls.Add(metricsCard);
        Controls.Add(playspaceCard);
        Name = "HomePageView";
        Size = new Size(596, 424);
        deviceCard.ResumeLayout(false);
        adbChip.ResumeLayout(false);
        videoChip.ResumeLayout(false);
        audioChip.ResumeLayout(false);
        controlChip.ResumeLayout(false);
        steamVrChip.ResumeLayout(false);
        metricsCard.ResumeLayout(false);
        resolutionCard.ResumeLayout(false);
        bitrateCard.ResumeLayout(false);
        frameRateCard.ResumeLayout(false);
        latencyCard.ResumeLayout(false);
        playspaceCard.ResumeLayout(false);
        ResumeLayout(false);
    }
}
