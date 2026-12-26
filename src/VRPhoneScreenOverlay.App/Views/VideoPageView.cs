using VRPhoneScreenOverlay.Media;
using VRPhoneScreenOverlay.Settings;

namespace VRPhoneScreenOverlay.App.Views;

public partial class VideoPageView : UserControl
{
    public VideoPageView()
    {
        InitializeComponent();
        card.Paint += (_, e) =>
        {
            int size = UiLayoutMetrics.Pixels(this, 20);
            int x = UiLayoutMetrics.Pixels(this, 18);
            Draw(qualityTitle, UiIcons.Video);
            Draw(uploadTitle, UiIcons.Bolt);
            Draw(backendTitle, UiIcons.Vr);
            Draw(shellTitle, UiIcons.Phone);
            Draw(audioTitle, UiIcons.Audio);
            using Pen divider = new(UiPalette.BorderSoft);
            int y = (resolutionSelector.Bottom + uploadSelector.Top) / 2;
            e.Graphics.DrawLine(divider, x, y, card.Width - x, y);

            void Draw(Label label, UiIcon icon) => UiIcons.Draw(e.Graphics, icon,
                new Rectangle(x, label.Top + (label.Height - size) / 2, size, size), UiPalette.TextSecondary);
        };
    }

    private ((bool Android, int Width, int Height, int Percent) Input, VideoResolutionProfile Selected)? _resolution;

    internal void SetResolutionChoices(bool android, int width, int height, int percent)
    {
        bool known = android && width > 0 && height > 0;
        var input = (android, known ? width : 0, known ? height : 0, percent);
        if (_resolution is { } last && last.Input == input)
        {
            if (resolutionSelector.TryGetSelectedValue(out var current) && current == last.Selected) { return; }
            if (resolutionSelector.SelectValue(last.Selected)) { return; }
        }

        VideoResolutionProfile selected;
        if (known)
        {
            var profiles = VideoResolutionProfiles.Create(width, height);
            selected = VideoResolutionProfiles.Resolve(profiles, percent);
            resolutionSelector.SetNodes(profiles.Reverse().Select(profile =>
                new FixedChoiceNode<VideoResolutionProfile>(profile, VideoResolutionSelectorControl.FormatChoice(profile))), selected);
        }
        else
        {
            selected = new(percent, 1, 1, 0, false);
            resolutionSelector.SetNodes([new(selected, android ? "等待手机" : "鸿蒙原生尺寸")], selected);
        }
        _resolution = (input, selected);
    }

    internal void SetQualityChoices(int bitrate, int frameRate)
    {
        bitrateSelector.SetNodes(
            AppSettingsPolicy.VideoBitratesMbps.Order().Select(
                value => new FixedChoiceNode<int>(value, $"{value} Mbps")),
            bitrate);
        frameRateSelector.SetNodes(
            AppSettingsPolicy.VideoMaximumFrameRates.Order().Select(
                value => new FixedChoiceNode<int>(value, $"{value} FPS")),
            frameRate);
    }

    internal VideoUploadModeSelectorControl UploadSelector => uploadSelector;
    internal void ConfigureVideoUpload(VRPhoneScreenOverlay.Session.VideoUploadPreferences preferences) => ShowUploadOverride(preferences.Selection);
    internal void ShowUploadOverride(VRPhoneScreenOverlay.Contracts.VideoUploadSelection selected)
    {
        uploadOverride.Text = !selected.IsValid ? "诊断启动参数无效" : selected.Source == "environment"
            ? "本次诊断指定：" + (selected.RequestedMode switch { "staging" => "缓冲中转", "direct" => "直接提交", _ => "自动（推荐）" }) : string.Empty;
    }
    internal VideoResolutionSelectorControl ResolutionSelector => resolutionSelector;
    internal VideoBitrateSelectorControl BitrateSelector => bitrateSelector;
    internal VideoFrameRateSelectorControl FrameRateSelector => frameRateSelector;
    internal ModernButton DiscardButton => discardButton;
    internal ModernButton ApplyButton => applyButton;
    internal Label QualityStatus => qualityStatus;
    internal PhoneShellSelectorControl ShellSelector => shellSelector;
    internal DxBackendSelectorControl Backend => backendSelector;
    internal ModernDropDown Audio => audioSelector;
    private IReadOnlyList<PhonePlaybackDevice>? _catalog;
    private string? _savedOutput;
    private List<PhonePlaybackDevice> _choices = [];
    private int _savedOutputIndex;

    internal string? SelectedAudioOutput
    {
        get
        {
            int index = audioSelector.SelectedIndex;
            return index >= 0 && index < _choices.Count ? _choices[index].Id : null;
        }
    }

    internal void SetAudioChoices(IReadOnlyList<PhonePlaybackDevice>? catalog, string selected)
    {
        // The catalog publishes a new list only when device IDs, names or ordering change.
        if (!ReferenceEquals(catalog, _catalog) || _savedOutput != selected)
        {
            RebuildAudioChoices(catalog, selected);
            _catalog = catalog;
            _savedOutput = selected;
        }
        if (audioSelector.SelectedIndex != _savedOutputIndex) { audioSelector.SelectedIndex = _savedOutputIndex; }
    }

    private void RebuildAudioChoices(IReadOnlyList<PhonePlaybackDevice>? catalog, string selected)
    {
        List<PhonePlaybackDevice> choices = [];
        if (catalog is not null)
        {
            choices.Add(new("", "跟随 Windows 默认设备"));
            foreach (var group in catalog.GroupBy(device => device.Name))
            {
                int index = 0;
                foreach (var device in group)
                {
                    index++;
                    choices.Add(group.Count() > 1 ? device with { Name = $"{device.Name}（{index}）" } : device);
                }
            }
            if (selected.Length > 0 && selected != PhonePlaybackDevices.Phone && choices.All(x => x.Id != selected))
            { choices.Add(new(selected, "所选设备离线，当前由手机播放")); }
        }
        choices.Add(new(PhonePlaybackDevices.Phone, "仅手机播放"));
        if (!choices.SequenceEqual(_choices))
        {
            audioSelector.SetItems(choices.Select(x => x.Name));
            _choices = choices;
        }
        _savedOutputIndex = _choices.FindIndex(x => x.Id == selected);
    }

    internal Label AudioStatus => audioStatus;
    internal Label Status => status;
}
