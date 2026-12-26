using System.Security.Cryptography;

namespace VRPhoneScreenOverlay.Harmony;

// HDC can leave its host server running after our client exits. Its executable and USB
// library must both live outside the installation that the updater is going to rotate.
internal static class HarmonyHdcRuntime
{
    private const string HdcHash = "80e34de548e0aaa87919a258ca7a5877ae740d4ad94abd6e744a3278db16a25c";
    private const string UsbHash = "e58e48e59b6b178e62cd8fa16e441b42d957d9a6721cb484cb34e54ceadf167e";
    private static readonly (string Name, string Hash)[] _files = [("hdc.exe", HdcHash), ("libusb_shared.dll", UsbHash)];

    internal static async Task<string> PrepareAsync(string source, string root, CancellationToken token)
    {
        string version = Path.Combine(root, HdcHash[..16] + "-" + UsbHash[..16]);
        if (!Directory.Exists(version))
        {
            Directory.CreateDirectory(root);
            string stage = Directory.CreateDirectory(Path.Combine(root, ".stage-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                foreach (var (name, _) in _files)
                {
                    await using var input = File.OpenRead(Path.Combine(source, name));
                    await using var output = File.Create(Path.Combine(stage, name));
                    await input.CopyToAsync(output, token).ConfigureAwait(false);
                }
                await ValidateAsync(stage, token).ConfigureAwait(false);
                try
                {
                    Directory.Move(stage, version);
                    return Path.Combine(version, "hdc.exe");
                }
                catch (IOException) when (Directory.Exists(version)) { /* Concurrent prepared version wins. */ }
            }
            finally
            {
                if (Directory.Exists(stage))
                {
                    foreach (var (name, _) in _files) { File.Delete(Path.Combine(stage, name)); }
                    Directory.Delete(stage);
                }
            }
        }
        await ValidateAsync(version, token).ConfigureAwait(false);
        return Path.Combine(version, "hdc.exe");
    }

    private static async Task ValidateAsync(string directory, CancellationToken token)
    {
        foreach (var (name, expected) in _files)
        {
            await using var file = File.OpenRead(Path.Combine(directory, name));
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token).ConfigureAwait(false)) != expected)
            { throw new InvalidDataException("HARMONY_HDC_HASH"); }
        }
    }
}
