namespace VRPhoneScreenOverlay.Android;

public interface IAndroidImageTransfer
{
    public Task SendAsync(string deviceKey, byte[] png, CancellationToken token);
}

public sealed class AndroidImageTransfer(IAndroidConnectionService connection) : IAndroidImageTransfer
{
    private static ReadOnlySpan<byte> PngHeader => [137, 80, 78, 71, 13, 10, 26, 10];
    private static ReadOnlySpan<byte> PngEnd => [0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130];

    public async Task SendAsync(string deviceKey, byte[] png, CancellationToken token)
    {
        if (png.Length > 8 * 1024 * 1024 || !png.AsSpan().StartsWith(PngHeader))
        { throw new InvalidDataException("SCREENSHOT_INVALID"); }
        var target = ResolveTarget(deviceKey);
        await TransferAsync(target.Runner, target.Serial, target.IsCurrent, png, token).ConfigureAwait(false);
    }

    public Task SendPhotoAsync(string deviceKey, string path, CancellationToken token) =>
        TransferPhotoAsync(path, () => ResolveTarget(deviceKey), token);

    private (IAdbCommandRunner Runner, string Serial, Func<bool> IsCurrent) ResolveTarget(string deviceKey)
    {
        if (connection is not AndroidConnectionService service || !service.TryResolveReadyDevice(deviceKey, out var target))
        { throw new InvalidOperationException("SCREENSHOT_PHONE_UNAVAILABLE"); }
        return (service.CreateCommandRunner(), target.Serial, () => service.TryResolveReadyDevice(deviceKey, out var current) &&
            current.Serial == target.Serial && current.SessionEpoch == target.SessionEpoch && connection.Snapshot.SelectedDevice?.DeviceKey == deviceKey);
    }

    internal static async Task TransferPhotoAsync(string path,
        Func<(IAdbCommandRunner Runner, string Serial, Func<bool> IsCurrent)> resolveTarget, CancellationToken token)
    {
        await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            4096, FileOptions.Asynchronous);
        if (source.Length is < 20 or > 128 * 1024 * 1024)
        { throw new InvalidDataException("PHOTO_INVALID"); }
        byte[] markers = new byte[PngHeader.Length + PngEnd.Length];
        await source.ReadExactlyAsync(markers.AsMemory(0, PngHeader.Length), token).ConfigureAwait(false);
        source.Seek(-PngEnd.Length, SeekOrigin.End);
        await source.ReadExactlyAsync(markers.AsMemory(PngHeader.Length), token).ConfigureAwait(false);
        if (!markers.AsSpan().StartsWith(PngHeader) || !markers.AsSpan().EndsWith(PngEnd))
        { throw new InvalidDataException("PHOTO_INVALID"); }

        var target = resolveTarget();
        using var deadline = TransferDeadline(token);
        await PushFileAsync(target.Runner, target.Serial, target.IsCurrent, source.Name, Path.GetFileNameWithoutExtension(path), deadline.Token).ConfigureAwait(false);
    }

    internal static async Task TransferAsync(IAdbCommandRunner runner, string serial, Func<bool> isCurrent, byte[] png, CancellationToken token)
    {
        string name = "VRPSO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        string local = Path.Combine(Path.GetTempPath(), name + ".png");
        using var deadline = TransferDeadline(token);
        FileStream output = new(local, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        try
        {
            await using (output) { await output.WriteAsync(png, deadline.Token).ConfigureAwait(false); }
            await PushFileAsync(runner, serial, isCurrent, local, name, deadline.Token).ConfigureAwait(false);
        }
        finally { try { File.Delete(local); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    private static CancellationTokenSource TransferDeadline(CancellationToken token)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        return deadline;
    }

    private static async Task PushFileAsync(IAdbCommandRunner runner, string serial, Func<bool> isCurrent, string local, string name, CancellationToken token)
    {
        string remote = "/sdcard/Pictures/VRPSO/" + name + ".png";
        string temporary = "/sdcard/Pictures/VRPSO/." + name + ".part";
        try
        {
            await Run(["shell", "mkdir", "-p", "/sdcard/Pictures/VRPSO"]);
            await Run(["push", local, temporary]);
            await Run(["shell", "mv", ShellPath(temporary), ShellPath(remote)]);
            await Run(["shell", "am", "broadcast", "-a", "android.intent.action.MEDIA_SCANNER_SCAN_FILE", "-d",
                "file:///sdcard/Pictures/VRPSO/" + Uri.EscapeDataString(name) + ".png"]);
        }
        finally
        {
            // Only the generated partial path on the pinned endpoint is removed.
            try { await runner.RunAsync(["-s", serial, "shell", "rm", "-f", ShellPath(temporary)], TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or InvalidOperationException or AndroidConnectionException) { }
        }

        async Task Run(string[] arguments)
        {
            token.ThrowIfCancellationRequested();
            if (!isCurrent())
            { throw new InvalidOperationException("SCREENSHOT_PHONE_CHANGED"); }
            var result = await runner.RunAsync(["-s", serial, .. arguments], TimeSpan.FromSeconds(20), token).ConfigureAwait(false);
            if (!result.Succeeded) { throw new IOException("SCREENSHOT_TRANSFER_FAILED"); }
            if (arguments.Contains("broadcast") && !result.StandardOutput.Contains("Broadcast completed", StringComparison.Ordinal))
            { throw new IOException("SCREENSHOT_SCAN_FAILED"); }
        }

        static string ShellPath(string path) => "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }
}
