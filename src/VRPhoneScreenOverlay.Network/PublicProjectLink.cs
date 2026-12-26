using System.Diagnostics;

namespace VRPhoneScreenOverlay.Network;

public static class PublicProjectLink
{
    public static bool TryOpen()
    {
        Uri? repository = ClientServiceConfiguration.LoadDefault().ProjectRepositoryUri;
        if (repository is null) { return false; }
        return TryOpen(repository);
    }

    public static bool TryOpenHdcDownload() => TryOpen(new Uri("https://developer.huawei.com/consumer/cn/download/command-line-tools-for-hmos"));

    private static bool TryOpen(Uri address)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
        catch (InvalidOperationException) { return false; }
    }
}
