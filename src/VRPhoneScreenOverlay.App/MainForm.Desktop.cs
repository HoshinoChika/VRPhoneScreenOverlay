using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.App.Views;
using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App;

internal sealed partial class MainForm
{
    private Func<nint, string, AndroidVideoOptions, DesktopPhoneSession>? _createDesktopSession;
    private DesktopPhoneWindow? _desktopWindow;
    private ModernButton _desktopButton = null!;
    private readonly PhoneDisplaySelection _displaySelection = new();

    internal void ConfigureDesktopPhone(Func<nint, string, AndroidVideoOptions, DesktopPhoneSession> start)
    {
        _createDesktopSession = start;
        UpdatePhoneOverlayButton();
    }

    private async void OnDesktopPhoneClicked(object? sender, EventArgs args)
    {
        if (_operationInProgress || _wirelessView.PlatformChanging || _createDesktopSession == null) { return; }
        bool shown = false;
        await RunUiOperationAsync("正在打开桌面投屏…", async token =>
        {
            if (_desktopWindow is { Ended: false } active)
            {
                if (active.WindowState == FormWindowState.Minimized) { active.WindowState = FormWindowState.Normal; }
                active.Activate();
                shown = true;
                return;
            }
            if (_phone.Snapshot is not { IsReady: true, SelectedDevice.DeviceKey: { } key }) { return; }
            await CloseDesktopPhoneAsync();
            await _displaySelection.SelectDesktopAsync(_vrMenu, ConfigurePhoneAutomation, token);
            token.ThrowIfCancellationRequested();
            if (_phone.Snapshot.SelectedDevice?.DeviceKey != key) { throw new InvalidOperationException("PHONE_TARGET_CHANGED"); }
            var window = new DesktopPhoneWindow();
            _homePage.ClearTrends();
            _desktopWindow = window;
            window.DisplayStateChanged += (_, _) => UpdateDesktopDashboard();
            window.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(window, _desktopWindow)) { _desktopWindow = null; _homePage.ClearTrends(); }
                if (!Disposing && !IsDisposed)
                {
                    RenderAudioStatus(_phoneAudio.Snapshot);
                    UpdatePhoneOverlayButton();
                    UpdateOverlayDashboard(_phoneOverlay.Snapshot);
                    OnPhoneControlStateChanged(this, new(_phoneControl.Snapshot));
                }
            };
            try
            {
                window.Begin(handle => _createDesktopSession(handle, key, BuildVideoOptions(_settings.Snapshot.Value)));
                shown = true;
            }
            catch { await window.StopAndCloseAsync(); throw; }
        }, resultTarget: _phoneDetails);
        if (shown && !Disposing && !IsDisposed)
        {
            _phoneDetails.ForeColor = UiPalette.TextPrimary;
            UpdatePhoneView(_phone.Snapshot);
        }
    }

    private void UpdateDesktopDashboard()
    {
        if (_desktopWindow is not { } window || IsDisposed || Disposing) { return; }
        RenderAudioStatus(window.Audio ?? _phoneAudio.Snapshot);
        var frame = window.DisplayedFrame;
        SetControlText(_videoStatus, frame != null ? "桌面投屏中" : window.Ended ? "已结束" : "等待首帧");
        SetControlForeColor(_videoStatus, frame != null ? UiPalette.Success : UiPalette.TextSecondary);
        bool controlReady = window.ControlReady;
        SetControlText(_controlStatus, controlReady ? "鼠标已就绪" : "未就绪");
        SetControlForeColor(_controlStatus, controlReady ? UiPalette.Success : UiPalette.TextSecondary);
        SetControlText(_metricResolution, frame == null ? "--" : $"{frame.Width}×{frame.Height}");
        SetControlText(_metricBitrate, "--");
        SetControlText(_metricFrameRate, frame is null ? "--" : FrameRateText(window.FramesPerSecond, window.LastFrameAt));
        SetControlText(_metricLatency, "--");
    }

    private Task CloseDesktopPhoneAsync() => _desktopWindow?.StopAndCloseAsync() ?? Task.CompletedTask;
}
