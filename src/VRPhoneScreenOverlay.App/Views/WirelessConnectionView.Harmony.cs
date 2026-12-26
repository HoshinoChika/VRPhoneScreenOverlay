using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.App.Views;

public partial class WirelessConnectionView
{
    internal event EventHandler? PlatformChangeRequested;
    internal event EventHandler? HarmonySelectionRequested;
    internal event EventHandler? TextRequested;
    internal bool PlatformChanging { get; private set; }

    internal void BindPlatformSwitch(UiOperationLifetime operations, Func<HarmonyPreferences> preferences,
        Func<Task> finishWireless, Func<HarmonyPreferences, Task<bool>> apply, Action<bool> finished, CancellationToken token)
    {
        ConfigurePlatform(preferences());
        PlatformChangeRequested += async (_, _) =>
        {
            if (PlatformChanging || operations.IsClosing) { return; }
            PlatformChanging = true;
            androidPlatform.Enabled = harmonyPlatform.Enabled = false;
            bool applied = false;
            try
            {
                await finishWireless();
                await operations.WaitForCommandsAsync(token);
                if (operations.IsClosing || token.IsCancellationRequested) { return; }
                applied = await apply(RequestedPreferences(preferences()));
                if (applied && !Disposing && !IsDisposed) { ConfigurePlatform(preferences()); }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception) { if (!IsDisposed && !Disposing) { PlatformStatus.Text = "手机平台切换失败，请检查连接设置"; } }
            finally
            {
                PlatformChanging = false;
                if (!IsDisposed && !Disposing)
                {
                    androidPlatform.Enabled = harmonyPlatform.Enabled = true;
                }
            }
            if (!IsDisposed && !Disposing && !operations.IsClosing && !token.IsCancellationRequested)
            {
                try { finished(applied); }
                catch (Exception)
                {
                    if (applied) { PlatformStatus.Text = "平台设置已保存，后续刷新未完成，请重新打开连接管理。"; }
                }
            }
        };
    }
    internal Label PlatformStatus => _wasHarmony ? harmonyStatus : status;
    internal string TakeText() { string value = harmonyText.Text; harmonyText.Clear(); return value; }
    private string? _textDevice;
    private bool _requestedHarmony;
    private bool _wasHarmony;
    private HarmonyChoice[] _deviceChoices = [];
    internal string? HarmonyDeviceKey => harmonyDevices.SelectedIndex >= 0 ? _deviceChoices[harmonyDevices.SelectedIndex].Key : null;
    private sealed record HarmonyChoice(string Key, string Name);

    internal void ConfigurePlatform(HarmonyPreferences value)
    {
        _wasHarmony = _requestedHarmony = value.Enabled;
        androidPlatform.Tone = value.Enabled ? UiButtonTone.Neutral : UiButtonTone.Selected;
        harmonyPlatform.Tone = value.Enabled ? UiButtonTone.Selected : UiButtonTone.Neutral;
        harmonyHdc.Text = value.Hdc;
        harmonyAddress.Text = value.Address;
        harmonyFps.Value = Math.Clamp(value.FramesPerSecond, 1, 120);
        methodSelector.Visible = currentDevicesPanel.Visible = historyDevicesPanel.Visible = status.Visible = !value.Enabled;
        deviceManagerHost.Visible = cancelButton.Visible = false;
        harmonyPanel.Visible = value.Enabled;
        ApplyPanels();
        harmonyText.Clear();
    }
    internal HarmonyPreferences RequestedPreferences(HarmonyPreferences saved)
    {
        bool enabled = _requestedHarmony;
        if (!_wasHarmony || !enabled) { return saved with { Enabled = enabled }; }
        harmonyFps.Commit();
        return saved with
        {
            Enabled = true,
            Address = harmonyAddress.Text.Trim(),
            Hdc = harmonyHdc.Text.Trim(),
            FramesPerSecond = (int)harmonyFps.Value,
            DeviceKey = harmonyAddress.Text.Trim() == saved.Address ? HarmonyDeviceKey ?? saved.DeviceKey : ""
        };
    }
    internal void UpdateHarmonyDevices(AndroidConnectionSnapshot snapshot)
    {
        if (!_wasHarmony) { return; }
        if (_textDevice != snapshot.SelectedDevice?.DeviceKey) { harmonyText.Clear(); _textDevice = snapshot.SelectedDevice?.DeviceKey; }
        sendHarmonyText.Enabled = snapshot.IsReady;
        harmonyStatus.Text = snapshot.Message;
        harmonyStatus.AccessibleDescription = snapshot.Message;
        var choices = snapshot.Devices.Where(d => d.Status == AndroidDeviceStatus.Ready)
            .Select(d => new HarmonyChoice(d.DeviceKey, d.DisplayName)).ToArray();
        if (!choices.SequenceEqual(_deviceChoices))
        {
            _deviceChoices = choices;
            harmonyDevices.SetItems(choices.Select(device => device.Name));
            harmonyDevices.SelectedIndex = Array.FindIndex(choices, d => d.Key == snapshot.SelectedDevice?.DeviceKey);
        }
    }
    private void SelectPlatform(bool enabled)
    {
        if (enabled == _wasHarmony) { return; }
        _requestedHarmony = enabled;
        PlatformChangeRequested?.Invoke(this, EventArgs.Empty);
    }
    private void WirePlatformControls()
    {
        harmonyFps.EnableWheelStepping();
        browseHdc.Click += (_, _) =>
        {
            using FolderBrowserDialog dialog = new()
            {
                Description = "选择 HDC 解压目录、DevEco Studio 安装目录或 toolchains 目录",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) { harmonyHdc.Text = dialog.SelectedPath; }
        };
        downloadHdc.Click += (_, _) =>
        {
            harmonyStatus.Text = Network.PublicProjectLink.TryOpenHdcDownload()
                ? "请选择 Windows x64 Command Line Tools，解压后选择目录并应用设置"
                : "浏览器未能打开，请前往华为开发者下载中心获取 Command Line Tools";
        };
        androidPlatform.Click += (_, _) => SelectPlatform(false);
        harmonyPlatform.Click += (_, _) => SelectPlatform(true);
        sendHarmonyText.Click += (_, _) => TextRequested?.Invoke(this, EventArgs.Empty);
        harmonySave.Click += (_, _) => PlatformChangeRequested?.Invoke(this, EventArgs.Empty);
        harmonySelect.Click += (_, _) => HarmonySelectionRequested?.Invoke(this, EventArgs.Empty);
    }
}
