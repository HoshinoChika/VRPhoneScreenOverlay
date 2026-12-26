using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.Session;

internal sealed partial class HarmonyPhoneConnection
{
    public async Task SendAsync(string deviceKey, byte[] png, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length > 8 * 1024 * 1024 || !png.AsSpan().StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]))
        { throw new InvalidDataException("SCREENSHOT_INVALID"); }
        var destination = Resolve(deviceKey);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(destination.Epoch, token);
        using var input = new MemoryStream(png, writable: false);
        await ImportAsync(destination.Tools, destination.Target, input, "VRPSO-" + Guid.NewGuid().ToString("N") + ".png", linked.Token).ConfigureAwait(false);
    }

    public async Task SendPhotoAsync(string deviceKey, string path, CancellationToken token)
    {
        var destination = Resolve(deviceKey);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(destination.Epoch, token);
        await using var input = File.OpenRead(path);
        if (input.Length is < 20 or > 128 * 1024 * 1024) { throw new InvalidDataException("PHOTO_INVALID"); }
        byte[] signature = new byte[8];
        await input.ReadExactlyAsync(signature, linked.Token).ConfigureAwait(false);
        if (!signature.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10])) { throw new InvalidDataException("PHOTO_INVALID"); }
        input.Position = 0;
        string name = "VRPSO-" + Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input, linked.Token).ConfigureAwait(false)) + ".png";
        await ImportAsync(destination.Tools, destination.Target, input, name, linked.Token).ConfigureAwait(false);
    }
    private static async Task ImportAsync(HarmonyTools tools, string target, Stream input, string name, CancellationToken token)
    {
        // Media FUSE (API 21+) imports directly into an existing Gallery album.
        string listing = await tools.RunAsync(["-t", target, "shell", "ls -d /mnt/data/[0-9]*/media_fuse/Photo/Camera"], token).ConfigureAwait(false);
        string album = listing.Trim();
        string[] parts = album.Split('/');
        if (parts is not ["", "mnt", "data", var user, "media_fuse", "Photo", "Camera"] ||
            user.Length is 0 or > 10 || !user.All(char.IsAsciiDigit))
        { throw new IOException("HARMONY_GALLERY_UNAVAILABLE"); }
        string destination = album + "/" + name;
        string exists = await tools.RunAsync(["-t", target, "shell", "if test -f " + destination + "; then wc -c < " + destination + "; else echo missing; fi"], token).ConfigureAwait(false);
        long length = input.Length;
        if (exists.Trim() == "missing")
        {
            // HDC receives only an ASCII basename in the transfer directory.
            var local = Directory.CreateTempSubdirectory("VRPSO-image-");
            const string basename = "image.png";
            string staging = album + "/VRPSO-stage-" + Guid.NewGuid().ToString("N") + ".png";
            try
            {
                input.Position = 0;
                await using (var copy = File.Create(Path.Combine(local.FullName, basename)))
                { await input.CopyToAsync(copy, token).ConfigureAwait(false); }
                await tools.RunAsync(["-t", target, "file", "send", basename, staging], token, local.FullName).ConfigureAwait(false);
                string size = length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string commit = $"test $(wc -c < {staging}) = {size} && mv -n {staging} {destination} && test $(wc -c < {destination}) = {size} && echo VRPSO_COMMITTED";
                string result = await tools.RunAsync(["-t", target, "shell", commit], token).ConfigureAwait(false);
                if (result.Trim() != "VRPSO_COMMITTED") { throw new IOException("HARMONY_GALLERY_UNCONFIRMED"); }
            }
            finally
            {
                try { await tools.RunAsync(["-t", target, "shell", "rm -f " + staging], CancellationToken.None).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { }
                finally { local.Delete(true); }
            }
        }
        else if (!long.TryParse(exists.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long bytes)
            || bytes != length)
        { throw new IOException("HARMONY_GALLERY_CONFLICT"); }
        string confirmed = await tools.RunAsync(["-t", target, "shell", "mediatool", "query", "-u", name], token).ConfigureAwait(false);
        if (!confirmed.Contains("file://media/Photo/", StringComparison.Ordinal))
        { throw new IOException("HARMONY_GALLERY_UNCONFIRMED"); }
    }
}
