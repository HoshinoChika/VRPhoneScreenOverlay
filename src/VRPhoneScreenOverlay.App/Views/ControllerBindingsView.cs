using VRPhoneScreenOverlay.SteamVR;

namespace VRPhoneScreenOverlay.App.Views;

public partial class ControllerBindingsView : UserControl
{
    private readonly List<ControllerBindingChoice> _choices = [.. OpenVrBindingGuide.Choices];
    public ControllerBindingsView()
    {
        InitializeComponent();
    }
    internal BindingGuideSelectorControl ControllerSelector => controllerSelector;
    internal ModernButton RestoreBindingsButton => restoreBindingsButton;
    internal ControllerShortcutEditor KeyEditor => instructions;
    internal ModernButton SaveKeysButton => saveKeysButton;
    internal Label OperationStatus => status;
    internal ModernButton RefreshButton => refreshButton;
    internal SteamVrBindingNotice BindingNotice => bindingNotice;

    internal void BeginGuideRead()
    {
        status.Text = "正在读取绑定…";
        status.ForeColor = UiPalette.TextSecondary;
    }

    internal void FailGuideRead()
    {
        status.Text = "绑定读取失败，请刷新重试。";
        status.ForeColor = UiPalette.Danger;
    }

    internal void SetGuide(ControllerBindingGuide guide)
    {
        if (guide.SelectionKey is { } selectionKey)
        {
            controllerSelector.SetNodes(_choices.Select(value => new FixedChoiceNode<string>(value.Key,
                value.Key == OpenVrBindingGuide.GenericKey && guide.Unrecognized ? "通用（无法识别）" : value.Label)), selectionKey);
        }
        else if (guide.ControllerType.Length > 0)
        {
            controllerSelector.TryGetSelectedValue(out string selectedKey);
            ControllerBindingChoice? choice = _choices.FirstOrDefault(value => value.Key == selectedKey && value.ControllerType == guide.ControllerType);
            if (choice is null)
            {
                ControllerBindingChoice[] products = OpenVrBindingGuide.Choices.Where(value => value.ControllerType == guide.ControllerType).ToArray();
                if (products.Length == 1) { choice = products[0]; }
                else
                {
                    // A shared driver identifier alone cannot identify a retail brand.
                    string currentKey = OpenVrBindingGuide.CurrentBindingKey(guide.ControllerType);
                    choice = _choices.FirstOrDefault(value => value.Key == currentKey);
                    if (choice is null)
                    {
                        choice = new(guide.ControllerType, "当前绑定", currentKey);
                        _choices.Add(choice);
                    }
                }
            }
            controllerSelector.SetNodes(_choices.Select(value => new FixedChoiceNode<string>(value.Key, value.Label)), choice.Key);
        }
        if (guide.Entries.Count == 0 && !string.IsNullOrWhiteSpace(guide.Message))
        {
            status.Text = guide.Message;
            status.ForeColor = UiPalette.Danger;
        }
        else if (status.Text is "正在读取绑定…" or "绑定读取失败，请刷新重试。")
        { status.Text = ""; }
        instructions.SetControllerType(guide.ControllerType);
    }
}
