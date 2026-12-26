using System.Collections.Frozen;
using System.Text;

namespace VRPhoneScreenOverlay.SteamVR;

// Compiled source of truth. Exported JSON is disposable input for SteamVR,
// never the only copy of defaults and never a source of user preferences.
internal static class OpenVrBuiltInBindings
{
    internal static string ManifestJson { get; } = ReadResource("action_manifest.json");
    internal static FrozenDictionary<string, string> Bindings { get; } = ReadBindings();

    private static FrozenDictionary<string, string> ReadBindings()
    {
        using System.Text.Json.JsonDocument manifest = System.Text.Json.JsonDocument.Parse(ManifestJson);
        return manifest.RootElement.GetProperty("default_bindings").EnumerateArray().ToFrozenDictionary(
            entry => entry.GetProperty("controller_type").GetString()!,
            entry => ReadResource(Path.GetFileName(entry.GetProperty("binding_url").GetString()!)), StringComparer.Ordinal);
    }

    private static string ReadResource(string name)
    {
        using Stream stream = typeof(OpenVrBuiltInBindings).Assembly.GetManifestResourceStream("ControllerDefaults." + name)
            ?? throw new InvalidDataException("Missing built-in SteamVR profile: " + name);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    internal static string SourceDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VRPhoneScreenOverlay", "steamvr", "default-source");

    internal static string EnsureSourceFiles(string directory)
    {
        using System.Text.Json.JsonDocument manifest = System.Text.Json.JsonDocument.Parse(ManifestJson);
        foreach (System.Text.Json.JsonElement entry in manifest.RootElement.GetProperty("default_bindings").EnumerateArray())
        {
            string type = entry.GetProperty("controller_type").GetString()!;
            WriteIfChanged(Path.Combine(directory, entry.GetProperty("binding_url").GetString()!), Bindings[type]);
        }
        string path = Path.Combine(directory, "action_manifest.json");
        WriteIfChanged(path, ManifestJson);
        return path;
    }

    private static void WriteIfChanged(string path, string json)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            { throw new InvalidDataException("Default export path contains a reparse point."); }
        }
        if (File.Exists(path) && new FileInfo(path).Length <= 1_048_576 && File.ReadAllText(path) == json) { return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".new";
        try
        {
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
