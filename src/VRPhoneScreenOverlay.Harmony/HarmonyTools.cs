using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VRPhoneScreenOverlay.Harmony;

public sealed record HarmonyPreferences(bool Enabled = false, string Hdc = "", string Java = "", string Sdk = "",
    string Address = "", string DeviceKey = "", int FramesPerSecond = 60)
{
    private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VRPhoneScreenOverlay", "harmony.json");
    public static HarmonyPreferences Load()
    {
        try
        {
            using var file = File.OpenRead(SettingsPath);
            if (file.Length > 65536) { return new(); }
            byte[] bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            var saved = JsonSerializer.Deserialize<HarmonyPreferences>(DecodeSettings(bytes));
            if (saved == null) { return new(); }
            return saved with
            {
                Address = saved.Address ?? "",
                Hdc = saved.Hdc ?? "",
                Java = saved.Java ?? "",
                Sdk = saved.Sdk ?? "",
                DeviceKey = saved.DeviceKey ?? "",
                FramesPerSecond = Math.Clamp(saved.FramesPerSecond, 1, 120)
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or DecoderFallbackException) { return new(); }
    }
    internal static string DecodeSettings(byte[] bytes, Encoding? legacy = null)
    {
        // Preserve BOM-based Unicode detection. Only BOM-less local settings may use the Windows ANSI code page.
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        try { return reader.ReadToEnd(); }
        catch (DecoderFallbackException) when (!bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            var encoding = legacy ?? CodePagesEncodingProvider.Instance.GetEncoding(0,
                EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback) ?? Encoding.UTF8;
            return encoding.GetString(bytes);
        }
    }

    public async Task SaveAsync(CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(this), token).ConfigureAwait(false);
            File.Move(temporary, SettingsPath, true);
        }
        finally { File.Delete(temporary); }
    }
}

public sealed record HarmonyTools(string Hdc, string Java, string Sdk)
{
    public const string SdkHash = "2CE60B1893CC2BE471A8CD7EAB7E4127E41921F1F89A32A134C730BA15C8C0FD";
    public static async Task<HarmonyTools> ResolveAsync(HarmonyPreferences settings, CancellationToken token)
    {
        string devEco = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Huawei", "DevEco Studio");
        string hdc = ResolveHdc(settings.Hdc);
        string bundle = Path.Combine(AppContext.BaseDirectory, "resources/harmony");
        string java = Path.GetFullPath(Path.Combine(bundle, "java/bin/java.exe"));
        if (!File.Exists(java))
        {
            java = Resolve(settings.Java, "java.exe", Path.Combine(devEco, "jbr/bin"),
                Path.Combine(Environment.GetEnvironmentVariable("JAVA_HOME") ?? devEco, "bin"));
        }
        const string sdkFile = "hosScrcpy-1.0.18-beta.jar";
        string sdk = Path.Combine(bundle, sdkFile);
        if (!File.Exists(sdk)) { sdk = Resolve(settings.Sdk, sdkFile, Environment.GetEnvironmentVariable("HOSCRCPY_HOME") ?? devEco); }
        await using FileStream file = File.OpenRead(sdk);
        if (!Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false)).Equals(SdkHash, StringComparison.Ordinal))
        { throw new InvalidDataException("HARMONY_SDK_HASH"); }
        if (hdc.Equals(Path.GetFullPath(Path.Combine(bundle, "hdc/hdc.exe")), StringComparison.OrdinalIgnoreCase))
        {
            string runtime = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VRPhoneScreenOverlay", "hdc-runtime");
            hdc = await HarmonyHdcRuntime.PrepareAsync(Path.GetDirectoryName(hdc)!, runtime, token).ConfigureAwait(false);
        }
        return new(hdc, java, sdk);
    }

    public static string ResolveHdc(string configured)
    {
        ArgumentNullException.ThrowIfNull(configured);
        string root = configured.Trim().Trim('"');
        if (root.Length == 0) { root = Path.Combine(AppContext.BaseDirectory, "resources/harmony/hdc"); }
        if (Path.IsPathFullyQualified(root))
        {
            if (string.Equals(Path.GetFileName(root), "hdc.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(root))
            { return root; } // Previously saved executable path.
            foreach (string suffix in new[] { "hdc.exe", "toolchains/hdc.exe", "openharmony/toolchains/hdc.exe",
                "default/openharmony/toolchains/hdc.exe", "sdk/default/openharmony/toolchains/hdc.exe",
                "sdk/default/HarmonyOS/toolchains/hdc.exe", "command-line-tools/sdk/default/openharmony/toolchains/hdc.exe",
                "command-line-tools/sdk/default/HarmonyOS/toolchains/hdc.exe", "DevEco Studio/sdk/default/openharmony/toolchains/hdc.exe" })
            {
                string exe = Path.GetFullPath(Path.Combine(root, suffix));
                if (File.Exists(exe)) { return exe; }
            }
        }
        throw new FileNotFoundException("HARMONY_HDC_MISSING");
    }

    private static string Resolve(string configured, string name, params string[] locations)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Path.IsPathFullyQualified(configured) && File.Exists(configured)) { return configured; }
        }
        else
        {
            foreach (string dir in locations.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)))
            {
                if (!Path.IsPathFullyQualified(dir)) { continue; }
                string candidate = Path.Combine(dir, name);
                if (File.Exists(candidate)) { return candidate; }
            }
        }
        throw new FileNotFoundException(name switch { "hdc.exe" => "HARMONY_HDC_MISSING", "java.exe" => "HARMONY_JAVA_MISSING", _ => "HARMONY_SDK_MISSING" });
    }
    public static bool IsAddress(string value) => !string.IsNullOrWhiteSpace(value) && SafeTarget(value) &&
        value.Contains(':', StringComparison.Ordinal) && IPEndPoint.TryParse(value, out var endpoint) && endpoint.Port > 0;
    public static string Key(string target) => "hos-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(target)))[..24];
    public static bool SafeTarget(string value) => value.Length is > 0 and <= 128 && value[0] != '-' &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or ':' or '-' or '_' or '[' or ']');

    public async Task<string> RunAsync(IReadOnlyList<string> args, CancellationToken token, string? workingDirectory = null, int outputLimit = 131072)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputLimit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(outputLimit, 288 * 1024);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        var info = new ProcessStartInfo(Hdc)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            // The background HDC server may inherit this directory and outlive the app.
            WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(Hdc)!,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            RedirectStandardError = true
        };
        foreach (string argument in args) { info.ArgumentList.Add(argument); }
        using Process process = Process.Start(info) ?? throw new IOException("HARMONY_HDC_FAILED");
        try
        {
            Task<string> output = ReadBoundedAsync(process.StandardOutput, outputLimit, deadline.Token);
            Task<string> error = ReadBoundedAsync(process.StandardError, 131072, deadline.Token);
            await Task.WhenAll(output, error, process.WaitForExitAsync(deadline.Token)).ConfigureAwait(false);
            string result = await output.ConfigureAwait(false);
            if (process.ExitCode != 0 || result.TrimStart().StartsWith("[Fail]", StringComparison.OrdinalIgnoreCase))
            { throw new IOException("HARMONY_HDC_FAILED"); }
            return result;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("HARMONY_HDC_TIMEOUT"); }
        finally { if (!process.HasExited) { try { process.Kill(); } catch (InvalidOperationException) { } } }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int limit, CancellationToken token)
    {
        char[] buffer = new char[2048];
        var result = new System.Text.StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
        {
            if (result.Length + read > limit) { throw new IOException("HARMONY_OUTPUT_LIMIT"); }
            result.Append(buffer, 0, read);
        }
        return result.ToString();
    }
    public static string Describe(Exception error) => error.Message switch
    {
        "HARMONY_HDC_MISSING" => "未找到 HDC，请清空自定义目录以使用内置工具，或重新选择工具目录",
        "HARMONY_HDC_HASH" => "鸿蒙 HDC 运行文件校验失败，请检查软件安装与运行副本",
        "HARMONY_JAVA_MISSING" => "内置 Java 缺失，请重新解压完整软件包",
        "HARMONY_SDK_MISSING" => "内置鸿蒙投屏 SDK 缺失，请重新解压完整软件包",
        "HARMONY_SDK_HASH" => "HOScrcpy SDK 文件与支持版本的 SHA-256 不符",
        "HARMONY_HDC_TIMEOUT" => "HDC 超时，请检查手机授权与连接",
        _ => "鸿蒙连接失败，请检查工具、设备授权及地址",
    };
}
