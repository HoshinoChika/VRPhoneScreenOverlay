using VRPhoneScreenOverlay.Diagnostics;
using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App;

internal sealed partial class MainForm
{
    private readonly DiagnosticCaptureService _captureService;
    private readonly System.Windows.Forms.Timer _capturePulseTimer = new() { Interval = 1000 };
    private string? _lastCaptureStatus;

    private void InitializeCapture()
    {
        _aboutPage.CaptureButton.Click += OnCaptureClicked;
        _aboutPage.ExportCaptureButton.Click += OnExportCaptureClicked;
        _capturePulseTimer.Tick += (_, _) =>
        {
            _captureService.Pulse();
            RefreshCapture();
            long now = Environment.TickCount64;
            if (_desktopWindow is { } desktop)
            {
                if (_metricFrameRate.Visible) { UpdateDesktopDashboard(); }
                if (desktop.DisplayedFrame is null || desktop.Ended) { _homePage.ClearTrends(); }
                else { _homePage.SampleMetrics(now / 1000, null, now - desktop.LastFrameAt < 3000 ? desktop.FramesPerSecond : null, null); }
            }
            else if (_phoneOverlay.Snapshot is { State: PhoneOverlayState.Running } video)
            {
                if (_metricFrameRate.Visible)
                { SetControlText(_metricFrameRate, FrameRateText(video.FramesPerSecond, video.LastSubmissionTick)); }
                bool fresh = video.LastSubmissionTick > 0 && now - video.LastSubmissionTick < 3000;
                _homePage.SampleMetrics(now / 1000, fresh && video.AverageBitrateMbps > 0 ? video.AverageBitrateMbps : null,
                    fresh ? video.FramesPerSecond : null, fresh && video.HasLatencySamples ? video.AverageLatencyMilliseconds : null);
            }
        };
        _capturePulseTimer.Start();
    }

    private async void OnExportCaptureClicked(object? sender, EventArgs args)
    {
        if (_aboutOperationInProgress) { return; }
        _aboutPage.ExportCaptureButton.Enabled = false;
        try
        {
            await RunAboutOperationAsync(async token =>
            {
                if (_captureService.IsObserving) { await _captureService.StopAsync(token); }
                string? exported = await _captureService.ExportLatestAsync(token);
                RefreshCapture();
                _aboutPage.CaptureStatus.Text = exported is null ? "暂无故障转储；软件会在发生故障时自动保存。"
                    : "已导出到本机 captures/exports；含内存片段，未上传。";
            }, _aboutPage.CaptureStatus);
        }
        finally
        {
            if (!IsDisposed && !Disposing) { _aboutPage.ExportCaptureButton.Enabled = true; }
        }
    }

    private async void OnCaptureClicked(object? sender, EventArgs args)
    {
        if (_aboutOperationInProgress) { return; }
        _aboutPage.CaptureButton.Enabled = false;
        try
        {
            await RunAboutOperationAsync(async token =>
            {
                if (_captureService.IsObserving) { await _captureService.StopAsync(token); }
                else { _ = await _captureService.StartAutomaticAsync(token); }
                RefreshCapture();
            }, _aboutPage.CaptureStatus);
        }
        finally
        {
            if (!IsDisposed && !Disposing) { _aboutPage.CaptureButton.Enabled = true; }
        }
    }

    private void RefreshCapture()
    {
        string status = _captureService.Status;
        if (_lastCaptureStatus == status) { return; }
        _lastCaptureStatus = status;
        _aboutPage.SetCaptureStatus(status);
    }
}
