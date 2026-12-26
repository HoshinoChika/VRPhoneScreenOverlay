using System.Diagnostics;
using System.Globalization;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Session;

// This command can only open a review window. It never conveys deletion consent.
public sealed record SoftwareDataHandoff(int ParentId, long StartTicks, string Session, SoftwareDataScope Scope, string? OldInstallation)
{
    public const string Command = "--review-software-data";

    public static void Launch(SoftwareDataPreview preview, string session)
    {
        using Process parent = Process.GetCurrentProcess();
        ProcessStartInfo start = new(Environment.ProcessPath!) { UseShellExecute = false };
        foreach (string value in new[] { Command, parent.Id.ToString(CultureInfo.InvariantCulture),
            parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture), session,
            preview.Scope.ToString(), preview.OldInstallation ?? string.Empty }) { start.ArgumentList.Add(value); }
        using Process child = Process.Start(start) ?? throw new InvalidOperationException("无法打开数据清理窗口");
    }

    public static SoftwareDataHandoff? Parse(string[] args) =>
        args.Length == 6 && args[0] == Command && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 &&
        long.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out long start) && start > 0 &&
        Guid.TryParseExact(args[3], "N", out _) && Enum.TryParse<SoftwareDataScope>(args[4], out var scope) && Enum.IsDefined(scope)
            ? new(id, start, args[3], scope, args[5]) : null;

    public async Task WaitForExitAsync(CancellationToken token)
    {
        try
        {
            using Process parent = Process.GetProcessById(ParentId);
            if (parent.StartTime.ToUniversalTime().Ticks == StartTicks)
            { await parent.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(25), token).ConfigureAwait(false); }
        }
        catch (ArgumentException) { /* Parent already exited. */ }
        catch (InvalidOperationException) { /* Parent exited while matching the handle. */ }

        string lease = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppIdentity.LocalDataFolderName,
            "diagnostics", "incidents", Session, "monitor.lock");
        long deadline = Environment.TickCount64 + 10000;
        while (File.Exists(lease))
        {
            token.ThrowIfCancellationRequested();
            try { using var probe = new FileStream(lease, FileMode.Open, FileAccess.Read, FileShare.None); break; }
            catch (FileNotFoundException) { break; }
            catch (IOException) when (Environment.TickCount64 < deadline) { await Task.Delay(100, token).ConfigureAwait(false); }
        }
    }
}
