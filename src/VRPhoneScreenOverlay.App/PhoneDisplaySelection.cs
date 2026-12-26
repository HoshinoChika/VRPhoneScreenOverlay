using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App;

// The saved VR preference remains unchanged. An explicit desktop choice, including
// closing that window, holds both automatic VR entry points until the next explicit VR open.
internal sealed class PhoneDisplaySelection
{
    public bool DesktopOverride { get; private set; }

    public async Task SelectDesktopAsync(VrMenuService menu, Action configureAutomation, CancellationToken token)
    {
        bool previous = DesktopOverride;
        DesktopOverride = true;
        configureAutomation();
        try { await menu.SetOpenAsync(false, token, VrMenuRequestSource.MainWindow); }
        catch
        {
            DesktopOverride = previous;
            configureAutomation();
            throw;
        }
    }

    public async Task<bool> SelectVrAsync(VrMenuService menu, Func<Task> closeDesktop, Action configureAutomation, CancellationToken token)
    {
        if (!menu.RuntimeReady) { return false; }
        await closeDesktop();
        await menu.SetOpenAsync(true, token, VrMenuRequestSource.MainWindow);
        DesktopOverride = false;
        configureAutomation();
        return true;
    }
}
