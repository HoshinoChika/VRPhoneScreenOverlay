namespace VRPhoneScreenOverlay.App;

internal static class PhoneOverlayButtonPolicy
{
    internal static void ApplyDesktop(ModernButton button, bool ready, bool vrReady, bool busy)
    {
        button.Primary = ready && !vrReady;
        button.Enabled = ready && !busy;
    }

    internal static void ApplyVrMenu(ModernButton button, bool opened, bool runtimeReady, bool busy, bool phoneReady)
    {
        button.Text = opened ? "关闭 VR 浮窗" : "打开 VR 浮窗";
        button.Icon = opened ? UiIcons.Close : UiIcons.Vr;
        button.Primary = !opened && runtimeReady && phoneReady;
        button.Enabled = !busy && (opened || runtimeReady);
    }
}
