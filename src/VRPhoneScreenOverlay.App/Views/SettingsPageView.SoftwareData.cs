using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App.Views;

public partial class SettingsPageView
{
    private SoftwareDataCleanup? _cleanup;
    private Func<SoftwareDataPreview, bool>? _confirmCleanup;
    private CancellationTokenSource? _scan;
    private SoftwareDataPreview? _preview;

    internal void ConfigureSoftwareData(SoftwareDataCleanup cleanup, Func<SoftwareDataPreview, bool> confirm)
    { _cleanup = cleanup; _confirmCleanup = confirm; }

    private void BindSoftwareData()
    {
        clearSettings.Tag = SoftwareDataScope.Settings;
        clearHistory.Tag = SoftwareDataScope.History;
        clearLegacy.Tag = SoftwareDataScope.Legacy;
        clearAll.Tag = SoftwareDataScope.All;
        foreach (var button in new[] { clearSettings, clearHistory, clearLegacy, clearAll }) { button.Click += OnPreviewData; }
        oldFolder.TextChanged += (_, _) => CancelPreview();
        cancelData.Click += (_, _) => CancelPreview();
        confirmData.Click += (_, _) =>
        {
            if (_preview is null) { return; }
            if (_confirmCleanup?.Invoke(_preview) != true) { dataPreview.Text = "请等待当前操作完成，再重新预览。"; }
            confirmData.Enabled = false;
        };
        Disposed += (_, _) => _scan?.Cancel();
    }

    private void CancelPreview()
    {
        _scan?.Cancel();
        _preview = null;
        confirmData.Enabled = cancelData.Enabled = false;
        dataPreview.Text = "选择清理范围，先查看文件清单。";
    }

    private async void OnPreviewData(object? sender, EventArgs args)
    {
        if (sender is not Control { Tag: SoftwareDataScope scope } || _cleanup is null) { return; }
        CancelPreview();
        using CancellationTokenSource scan = new();
        _scan = scan;
        try
        {
            dataPreview.Text = "正在核对本软件的文件…";
            cancelData.Enabled = true;
            SoftwareDataPreview preview = await _cleanup.PreviewAsync(scope, oldFolder.Text.Trim(), scan.Token);
            if (scan.IsCancellationRequested || IsDisposed) { return; }
            _preview = preview;
            dataPreview.Text = SoftwareDataPresentation.Describe(preview);
            confirmData.Enabled = !preview.Blocked && preview.Files.Count > 0;
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested) { }
        catch (Exception) { if (!IsDisposed && !scan.IsCancellationRequested) { dataPreview.Text = "扫描失败，请核对目录和读取权限。"; } }
        finally { if (ReferenceEquals(_scan, scan)) { _scan = null; } }
    }
}
