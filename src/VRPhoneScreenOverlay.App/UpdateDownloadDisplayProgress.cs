using VRPhoneScreenOverlay.Update;

namespace VRPhoneScreenOverlay.App;

internal sealed class UpdateDownloadDisplayProgress : IProgress<UpdateDownloadProgress>, IDisposable
{
    private readonly IProgress<(string Text, string? RestartReason)> _updates;
    private int _lastPercent = -1;
    private bool _finished;
    internal string? RestartReason { get; private set; }

    internal UpdateDownloadDisplayProgress(Action<string, string?> display)
    {
        _updates = new Progress<(string Text, string? RestartReason)>(value =>
        {
            if (!_finished) { display(value.Text, value.RestartReason); }
        });
    }

    public void Report(UpdateDownloadProgress value)
    {
        if (value.RestartReason is { } reason)
        {
            RestartReason = reason;
            _lastPercent = -1;
            _updates.Report(("连接中断，正在重新下载…", reason));
            return;
        }
        int percent = value.TotalBytes > 0 ? (int)Math.Clamp(value.ReceivedBytes * 100 / value.TotalBytes, 0, 100) : 0;
        if (percent == _lastPercent) { return; }
        _lastPercent = percent;
        _updates.Report(($"正在下载更新… {percent}%", null));
    }

    public void Dispose() => _finished = true;
}
