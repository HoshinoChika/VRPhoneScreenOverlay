using System.Drawing.Drawing2D;
using VRPhoneScreenOverlay.Android;

namespace VRPhoneScreenOverlay.App.Views;

public partial class HomePageView : UserControl
{
    public HomePageView()
    {
        InitializeComponent();
        adbChip.Paint += PaintDeviceBanner;
        metricsCard.Paint += (_, e) =>
        {
            int size = UiLayoutMetrics.Pixels(this, 18);
            UiIcons.Draw(e.Graphics, UiIcons.Pulse, new Rectangle(trendWindow.Left - size + UiLayoutMetrics.Pixels(this, 8),
                trendWindow.Top + (trendWindow.Height - size) / 2, size, size), UiPalette.Info);
        };
        metricLatency.LineColor = UiPalette.Lavender;
        metricFrameRate.LineColor = UiPalette.Success;
        metricBitrate.LineColor = UiPalette.Focus;
        wirelessButton.Click += (_, _) => ShowWireless();
        wirelessPanel.BackButton.Click += (_, _) => HideWireless();
        motionButton.Click += (_, _) => ShowMotion();
        motionPanel.BackButton.Click += (_, _) => HideMotion();
        DeviceList = wirelessPanel.DeviceList;
        RefreshButton = wirelessPanel.RefreshButton;
        OperationStatus = wirelessPanel.Status;
    }

    internal void SampleMetrics(long second, double? bitrate, double? fps, double? latency)
    {
        metricBitrate.Sample(second, bitrate);
        metricFrameRate.Sample(second, fps);
        metricLatency.Sample(second, latency);
    }

    internal void ClearTrends()
    {
        metricBitrate.ClearSamples();
        metricFrameRate.ClearSamples();
        metricLatency.ClearSamples();
    }

    private void PaintDeviceBanner(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        var saved = g.Save();
        Rectangle bounds = Rectangle.Inflate(adbChip.ClientRectangle, -1, -1);
        using GraphicsPath path = SurfacePanel.CreateRoundedRectangle(bounds, UiLayoutMetrics.Pixels(this, 11));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.SetClip(path, CombineMode.Intersect);
        using LinearGradientBrush fill = new(bounds, adbChip.SurfaceColor, Color.FromArgb(38, 42, 81), 18f);
        g.FillPath(fill, path);
        g.ScaleTransform(adbChip.Width / 322f, adbChip.Height / 110f);
        using LinearGradientBrush ink = new(new Point(96, 0), new Point(327, 0),
            Color.FromArgb(0, UiPalette.Focus), Color.FromArgb(92, UiPalette.Lavender));
        using Pen stroke = new(ink, 0.8f);
        for (int i = 0; i < 21; i++)
        {
            g.DrawBezier(stroke, 100, 109, 200, 112 - i * 2, 226, 65 + i * 5, 337, 119 - i * 4);
        }
        g.Restore(saved);
    }

    internal PlayspaceMotionView MotionPanel => motionPanel;

    internal void ShowMotion()
    {
        deviceCard.Visible = false;
        metricsCard.Visible = false;
        playspaceCard.Visible = false;
        motionPanel.Visible = true;
        motionPanel.BringToFront();
    }

    private void HideMotion()
        => ShowMainContent();

    internal WirelessConnectionView WirelessPanel => wirelessPanel;

    internal void ShowWireless()
    {
        deviceCard.Visible = false;
        metricsCard.Visible = false;
        playspaceCard.Visible = false;
        wirelessPanel.Visible = true;
        wirelessPanel.BringToFront();
    }

    private void HideWireless()
        => ShowMainContent();

    internal void ShowMainContent()
    {
        // Hide first so closing the device editor cannot restart QR pairing.
        wirelessPanel.Visible = false;
        motionPanel.Visible = false;
        wirelessPanel.DeviceManager.CancelEdit();
        wirelessPanel.HideDeviceManager();
        wirelessPanel.ClearPairingCode();
        wirelessPanel.ShowQr(null);
        deviceCard.Visible = true;
        metricsCard.Visible = true;
        playspaceCard.Visible = true;
    }

    private static string ConnectionStateName(AndroidConnectionState state) => state switch
    {
        AndroidConnectionState.Ready => "已连接",
        AndroidConnectionState.Discovering => "扫描中",
        AndroidConnectionState.Connecting or AndroidConnectionState.Reconnecting => "连接中",
        AndroidConnectionState.AuthorizationRequired => "等待授权",
        AndroidConnectionState.WaitingForDevice => "等待设备",
        AndroidConnectionState.Offline => "设备离线",
        AndroidConnectionState.Faulted => "连接异常",
        _ => "未连接",
    };

    internal void ShowConnection(AndroidConnectionState state, string? name, bool harmony = false, AndroidTransport? transport = null)
    {
        bool ready = state == AndroidConnectionState.Ready;
        wirelessButton.Primary = !ready && state is not (AndroidConnectionState.AuthorizationRequired or
            AndroidConnectionState.Connecting or AndroidConnectionState.Reconnecting);
        phoneStatus.Text = (harmony ? "HDC " : "ADB ") + ConnectionStateName(state);
        adbDetail.Text = transport is AndroidTransport.Usb ? "USB" : transport is AndroidTransport.Network ? "无线" : "";
        phoneTitle.Text = ready ? name ?? "手机" : state switch
        {
            AndroidConnectionState.AuthorizationRequired => "请在手机上确认",
            AndroidConnectionState.Connecting or AndroidConnectionState.Reconnecting => "正在连接手机",
            AndroidConnectionState.Discovering => "正在查找手机",
            _ => "尚未连接手机",
        };
        if (!ready)
        {
            phoneDetails.Text = state == AndroidConnectionState.AuthorizationRequired
                ? "请解锁手机并允许这台电脑进行调试" : "请在连接管理中选择或添加设备";
        }
        (Color background, Color foreground) = state switch
        {
            AndroidConnectionState.Ready => (Color.FromArgb(20, 54, 80), UiPalette.Success),
            AndroidConnectionState.AuthorizationRequired => (UiPalette.WarningSurface, UiPalette.Warning),
            AndroidConnectionState.Offline or AndroidConnectionState.Faulted => (UiPalette.DangerSurface, UiPalette.Danger),
            _ => (UiPalette.SurfaceRaised, UiPalette.Info),
        };
        if (adbChip.SurfaceColor != background) { adbChip.SurfaceColor = background; }
        phoneStatus.ForeColor = foreground;
    }

    internal Label PhoneName => phoneTitle;
    internal Label PhoneDetails => phoneDetails;
    internal Label VideoStatus => videoStatus;
    internal Label AudioStatus => audioStatus;
    internal Label ControlStatus => controlStatus;
    internal Label SteamVrStatus => steamVrStatus;
    internal ModernButton DesktopButton => desktopButton;
    internal ModernButton OpenOverlayButton => openOverlayButton;
    internal Label MetricResolution => metricResolution;
    internal Label MetricBitrate => metricBitrate;
    internal Label MetricFrameRate => metricFrameRate;
    internal Label MetricLatency => metricLatency;
    internal Label PlayspaceStatus => playspaceStatus;
    internal Label PlayspaceCoordinates => playspaceCoordinates;
    internal ModernToggle InertiaToggle => inertiaToggle;
    internal ModernToggle PlayspaceToggle => playspaceToggle;
    internal ListBox DeviceList { get; }
    internal Button RefreshButton { get; }
    internal Label OperationStatus { get; }
}
