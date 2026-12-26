using VRPhoneScreenOverlay.Media;
using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App;

internal sealed partial class MainForm
{
    private PhoneAudioRouting? _audioRouting;

    internal void ConfigureAudioRouting(PhoneAudioRouting routing)
    {
        _audioRouting = routing;
        routing.Changed += OnAudioChoicesChanged;
        _videoView.Audio.SelectionCommitted += OnAudioChoice;
        RefreshAudioChoices();
    }

    private void OnAudioChoicesChanged(object? sender, EventArgs args)
    {
        if (IsDisposed || Disposing) { return; }
        if (_notifications.Dispatch(nameof(OnAudioChoicesChanged), RefreshAudioChoices)) { return; }
        RefreshAudioChoices();
    }

    private void RefreshAudioChoices()
    {
        if (_audioRouting is null) { return; }
        bool android = AndroidControlsAvailable;
        _videoView.SetAudioChoices(android ? _audioRouting.Devices : null,
            android ? _settings.Snapshot.Value.PhoneAudioOutput : PhonePlaybackDevices.Phone);
        _videoView.Audio.Enabled = android && CanUseImmediateSettings;
    }

    private async void OnAudioChoice(object? sender, EventArgs args)
    {
        if (!AndroidControlsAvailable || _videoView.SelectedAudioOutput is not { } output) { return; }
        await RunUiOperationAsync("正在切换手机音频输出…", async token =>
        {
            await _settings.SavePhoneAudioOutputAsync(output, token);
            _operationStatus.Text = "手机音频输出已保存";
        }, immediateControlsOnly: true, resultTarget: _videoView.AudioStatus).ConfigureAwait(true);
        if (!IsDisposed && !Disposing) { RefreshAudioChoices(); }
    }
}
