using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;

namespace VRPhoneScreenOverlay.Harmony;

// Temurin 17 for Windows still locates its VM through the system ANSI code page.
// Keep filesystem operations Unicode and adapt paths only at the legacy launcher boundary.
internal static class HarmonyJavaPaths
{
    private static readonly Encoding _ansi = CodePagesEncodingProvider.Instance.GetEncoding(0,
        EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback) ?? Encoding.UTF8;

    private static bool Representable(string path)
    {
        if (path.Any(char.IsSurrogate)) { return false; }
        try { return _ansi.GetString(_ansi.GetBytes(path)) == path; }
        catch (EncoderFallbackException) { return false; }
    }

    internal static string CreateWorkDirectory()
    {
        string root = Path.GetTempPath();
        // URLClassPath canonicalizes the working directory, including 8.3 aliases.
        // Java 17 cannot decode a canonical file: URL containing a surrogate pair.
        if (!Representable(root))
        { root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        string name = "VRPSO-hos-" + Guid.NewGuid().ToString("N");
        if (Representable(root))
        { return Directory.CreateDirectory(Path.Combine(root, name)).FullName; }

        var directory = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", name));
        using var identity = WindowsIdentity.GetCurrent();
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        directory.Create(security);
        return directory.FullName;
    }

    internal static string Launcher(string java, string bundle, string work, CancellationToken token)
    {
        if (Representable(java)) { return java; }
        // Even an 8.3 alias is expanded when the VM loads net.dll. Stage only the bundled runtime.
        string bundled = Path.GetFullPath(Path.Combine(bundle, "java"));
        if (!java.Equals(Path.Combine(bundled, "bin", "java.exe"), StringComparison.OrdinalIgnoreCase))
        { throw new IOException("HARMONY_JAVA_PATH"); }
        string staged = Path.Combine(work, "java");
        foreach (string file in Directory.EnumerateFiles(bundled, "*", SearchOption.AllDirectories))
        {
            token.ThrowIfCancellationRequested();
            string target = Path.Combine(staged, Path.GetRelativePath(bundled, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        return Path.Combine(staged, "bin", "java.exe");
    }
}
