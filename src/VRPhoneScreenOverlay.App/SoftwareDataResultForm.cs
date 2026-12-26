using System.Text;
using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App;

internal static class SoftwareDataPresentation
{
    public static string Describe(SoftwareDataPreview plan)
    {
        string title = plan.Scope switch
        {
            SoftwareDataScope.All => "全部本地数据（含个人密钥及本应用的个人绑定）",
            SoftwareDataScope.Settings => "软件设置（含连接偏好和个人密钥）",
            SoftwareDataScope.Legacy => "0.2.7 起的旧版本残留",
            _ => "历史与缓存",
        };
        StringBuilder text = new();
        text.AppendLine(title).AppendLine(System.Globalization.CultureInfo.CurrentCulture, $"待清理 {plan.Files.Count} 个文件，共 {plan.Files.Sum(f => f.Bytes):N0} 字节。");
        if (plan.Scope is SoftwareDataScope.Settings or SoftwareDataScope.All)
        { text.AppendLine("清理本机文件。SteamVR 启动登记、共享 ADB 密钥、云端和手机端数据保留。"); }
        if (plan.Blocked) { text.AppendLine("扫描未完成，本次不能清理。"); }
        foreach (var file in plan.Files) { text.AppendLine(System.Globalization.CultureInfo.CurrentCulture, $"{file.Description} · {file.Bytes:N0} 字节 · {file.Path}"); }
        foreach (string item in plan.Retained) { text.AppendLine(item); }
        return text.ToString();
    }
}

// The normal window and its services have closed. The single-instance lease
// is reacquired by the maintenance window through revalidation, deletion and the final report.
internal sealed class SoftwareDataResultForm : Form
{
    private readonly SoftwareDataCleanup _cleanup;
    private SoftwareDataPreview _plan;
    private readonly TextBox _details = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _confirm = new() { Text = "确认清理", Dock = DockStyle.Bottom, Height = 40, Visible = false };
    private bool _busy;
    internal SoftwareDataResultForm(SoftwareDataCleanup cleanup, SoftwareDataScope scope, string? oldInstallation, bool cleanExit)
    {
        _cleanup = cleanup;
        _plan = new(scope, oldInstallation, [], [], false);
        Text = "软件数据";
        Size = new Size(680, 440);
        StartPosition = FormStartPosition.CenterScreen;
        _details.BackColor = UiPalette.Surface;
        _details.ForeColor = UiPalette.TextPrimary;
        Controls.Add(_details);
        Controls.Add(_confirm);
        _confirm.Click += async (_, _) => await FinishAsync(false);
        if (cleanExit) { Shown += async (_, _) => await FinishAsync(true); }
        else { _details.Text = "软件或监视器仍在运行，或退出未完成。本次没有清理，请稍后重试。"; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    { if (_busy) { e.Cancel = true; } base.OnFormClosing(e); }

    private async Task FinishAsync(bool revalidate)
    {
        if (_busy) { return; }
        _busy = true;
        _confirm.Visible = false;
        try
        {
            _details.Text = "正在核对清理清单…";
            if (revalidate)
            {
                var current = await _cleanup.PreviewAsync(_plan.Scope, _plan.OldInstallation, CancellationToken.None);
                _plan = current;
                _details.Text = "最终清单。点击确认清理，或关闭窗口取消。" + Environment.NewLine + SoftwareDataPresentation.Describe(current);
                _confirm.Visible = !current.Blocked && current.Files.Count > 0;
                return;
            }
            SoftwareDataResult result = await _cleanup.ExecuteAsync(_plan, CancellationToken.None);
            _details.Text = $"已清理 {result.Deleted} 个文件。关闭窗口即可退出。" + Environment.NewLine + string.Join(Environment.NewLine, result.Retained);
        }
        catch (Exception) { _details.Text = "清理未完成。请重新打开软件并扫描剩余项目。"; }
        finally { _busy = false; }
    }
}
