using System.Diagnostics;
using System.Text.Json;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Session;

public sealed record SoftwareDataFile(string Path, long Bytes, DateTime ModifiedUtc, string Description);
public sealed record SoftwareDataPreview(SoftwareDataScope Scope, string? OldInstallation,
    IReadOnlyList<SoftwareDataFile> Files, IReadOnlyList<string> Retained, bool Blocked);
public sealed record SoftwareDataResult(int Deleted, IReadOnlyList<string> Retained);

public sealed class SoftwareDataCleanup
{
    private readonly string _local, _install;
    private readonly string? _bindings;
    private readonly string? _temp;
    internal SoftwareDataCleanup(string local, string install, string? bindings, string? temp = null)
    {
        _local = Path.GetFullPath(local);
        _install = Path.GetFullPath(install);
        _bindings = bindings is null ? null : Path.GetFullPath(bindings);
        _temp = temp;
    }

    public static SoftwareDataCleanup CreateDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), AppIdentity.LocalDataFolderName),
        Path.GetDirectoryName(Environment.ProcessPath!)!,
        null, Path.GetTempPath());

    public Task<SoftwareDataPreview> PreviewAsync(SoftwareDataScope scope, string? oldInstallation, CancellationToken token) =>
        Task.Run(() => Scan(scope, oldInstallation, token), token);

    // Only called after the normal application's writers have closed, with the
    // application's single-instance mutex held by the maintenance UI thread.
    public Task<SoftwareDataResult> ExecuteAsync(SoftwareDataPreview approved, CancellationToken token) =>
        Task.Run(() =>
        {
            SoftwareDataPreview current = Scan(approved.Scope, approved.OldInstallation, token);
            if (current.Blocked) { return new SoftwareDataResult(0, current.Retained); }
            HashSet<SoftwareDataFile> eligible = [.. current.Files];
            List<string> retained = [.. current.Retained];
            int deleted = 0;
            HashSet<string> parents = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> incompleteUpdates = new(StringComparer.OrdinalIgnoreCase);
            foreach (SoftwareDataFile file in approved.Files.OrderBy(item =>
                item.Path.Contains(Path.Combine("updates", "health") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? 2 :
                item.Path.EndsWith("update-recovery.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            {
                token.ThrowIfCancellationRequested();
                string[] relative = Path.GetRelativePath(_local, file.Path).Split(Path.DirectorySeparatorChar);
                string? updateId = relative.Length == 4 && relative[0] == "updates" && relative[1] == "runner" ? relative[2] :
                    relative.Length == 3 && relative[0] == "updates" && relative[1] == "health" ? Path.GetFileNameWithoutExtension(file.Path) : null;
                if (!eligible.Remove(file)) { Preserve("已变化或移走："); continue; }
                if (updateId is not null && incompleteUpdates.Contains(updateId)) { Preserve("保留未清完的更新凭据："); continue; }
                try
                {
                    CheckAncestors(file.Path);
                    FileInfo info = new(file.Path);
                    if (!info.Exists || info.Length != file.Bytes || info.LastWriteTimeUtc != file.ModifiedUtc)
                    { Preserve("已变化："); continue; }
                    File.Delete(file.Path);
                    deleted++;
                    string? parent = Path.GetDirectoryName(file.Path);
                    while (parent is not null && (parent.StartsWith(_local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                        parent.Equals(_local, StringComparison.OrdinalIgnoreCase) ||
                        parent.EndsWith(Path.Combine("app", "data", "translation-history"), StringComparison.OrdinalIgnoreCase)))
                    { parents.Add(parent); parent = Path.GetDirectoryName(parent); }
                }
                catch (Exception e) when (IsFileError(e)) { Preserve("占用或无法删除："); }

                void Preserve(string reason)
                {
                    if (updateId is not null) { incompleteUpdates.Add(updateId); }
                    retained.Add(reason + file.Path);
                }
            }
            foreach (string parent in parents.OrderByDescending(path => path.Length))
            {
                try
                {
                    CheckAncestors(parent);
                    if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) { Directory.Delete(parent, false); }
                }
                catch (Exception e) when (IsFileError(e)) { retained.Add("未移除目录：" + parent); }
            }
            retained.AddRange(eligible.Select(file => "预览后新增：" + file.Path));
            return new SoftwareDataResult(deleted, retained);
        }, token);

    private SoftwareDataPreview Scan(SoftwareDataScope scope, string? oldInstallation, CancellationToken token)
    {
        Dictionary<string, SoftwareDataFile> files = new(StringComparer.OrdinalIgnoreCase);
        List<string> retained = [];
        bool blocked = false;
        int inspected = 0;
        try
        {
            var installs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _install };
            if (VerifiedInstallation(_install + "-previous")) { installs.Add(_install + "-previous"); }
            if (!string.IsNullOrWhiteSpace(oldInstallation))
            {
                if (!Path.IsPathFullyQualified(oldInstallation) || !VerifiedInstallation(oldInstallation))
                { throw new InvalidDataException("旧安装目录需包含 0.2.7 起的本软件和 app 文件夹"); }
                installs.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldInstallation)));
            }

            bool unresolvedRollback = false;
            HashSet<string> completedCopies = new(StringComparer.OrdinalIgnoreCase);
            foreach (string installed in installs.ToArray())
            {
                string? parent = Path.GetDirectoryName(installed);
                if (parent is null || !Directory.Exists(parent)) { continue; }
                CheckAncestors(parent);
                foreach (var copy in Directory.EnumerateDirectories(parent, "." + AppIdentity.LocalDataFolderName + "-*"))
                {
                    token.ThrowIfCancellationRequested();
                    if (++inspected > 50000) { throw new InvalidDataException("更新目录数量超出扫描上限"); }
                    string suffix = Path.GetFileName(copy)[(AppIdentity.LocalDataFolderName.Length + 2)..];
                    string[] parts = suffix.Split('-');
                    if (parts.Length != 2 || parts[0] is not ("backup" or "failed" or "stage") || !Guid.TryParseExact(parts[1], "N", out _)) { continue; }
                    if (parts[0] != "stage" && IsFinishedUpdate(parts[1]) && VerifiedInstallation(copy))
                    { completedCopies.Add(copy); }
                    else
                    {
                        unresolvedRollback = true;
                        retained.Add("保留更新事务目录：" + copy);
                    }
                }
            }
            bool keepOldTroubleshooting = unresolvedRollback || installs.Any(root =>
            {
                string exe = Path.Combine(root, AppIdentity.ExecutableName);
                if (!File.Exists(exe)) { return false; }
                var version = FileVersionInfo.GetVersionInfo(exe);
                return version.FileMajorPart == 0 && version.FileMinorPart == 2 && version.FileBuildPart == 8;
            });
            foreach (string root in installs.Concat(completedCopies).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                // Staging/backup directories still owned by the updater are never cleanup roots.
                if (!completedCopies.Contains(root) && Path.GetFileName(root).StartsWith("." + AppIdentity.LocalDataFolderName + "-", StringComparison.OrdinalIgnoreCase))
                { throw new InvalidDataException("所选目录属于更新事务"); }
                Walk(root, false, path => OldBundle(path));
                Walk(Path.Combine(root, "app"), false, path =>
                {
                    if (Path.GetFileName(path).StartsWith("update-", StringComparison.OrdinalIgnoreCase) &&
                        path.EndsWith(".marker", StringComparison.OrdinalIgnoreCase))
                    { blocked = true; retained.Add("更新恢复标记：" + path); }
                    OldBundle(path);
                });
                Walk(Path.Combine(root, "app", "data", "translation-history"), false, path =>
                {
                    string name = Path.GetFileName(path);
                    if (SoftwareDataCatalog.IsTranslationRecord(name) || TranslationHistoryLimits.IsTemporaryName(name) || name is "capture-preview.png" or "capture-preview.request")
                    { Add(path, completedCopies.Contains(root) ? SoftwareDataScope.Legacy : SoftwareDataScope.History, "翻译历史", history: true); }
                    else { retained.Add("未识别：" + path); }
                });
            }

            Walk(_local, true, path =>
            {
                string relative = Path.GetRelativePath(_local, path).Replace('\\', '/');
                if (relative.StartsWith("updates/", StringComparison.OrdinalIgnoreCase))
                {
                    HandleUpdate(relative, path);
                    return;
                }
                var kind = SoftwareDataCatalog.Classify(relative);
                if (scope == SoftwareDataScope.Legacy && kind.HasValue &&
                    (relative.StartsWith("troubleshooting/", StringComparison.OrdinalIgnoreCase) ||
                     relative.Equals("identity/troubleshooting.key", StringComparison.OrdinalIgnoreCase)))
                {
                    if (keepOldTroubleshooting) { retained.Add("保留给旧安装或待恢复事务：" + path); }
                    else { Add(path, scope, "0.2.8 旧问题排查记录或本地恢复凭据"); }
                }
                else if (relative.Equals("input.json", StringComparison.OrdinalIgnoreCase) && scope == SoftwareDataScope.Legacy)
                {
                    // The settings reader still falls back to this file when settings.json is absent.
                    if (UnifiedSettingsExist() && KnownControllerPreference(path)) { Add(path, scope, "已迁移的兼容输入设置"); }
                    else { retained.Add("未确认完成迁移：" + path); }
                }
                else if (kind == SoftwareDataScope.All && relative.StartsWith("steamvr/", StringComparison.OrdinalIgnoreCase) &&
                    relative.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !relative.EndsWith("/action_manifest.json", StringComparison.OrdinalIgnoreCase) && !OwnedBinding(path))
                { retained.Add("无法确认绑定归属：" + path); }
                else if (kind.HasValue)
                {
                    string description = relative.EndsWith("deepseek.key", StringComparison.OrdinalIgnoreCase) ? "个人 DeepSeek API Key" :
                        kind == SoftwareDataScope.Settings ? "软件设置与连接偏好" : kind == SoftwareDataScope.History ? "历史、日志与诊断" : "本地标识或运行副本";
                    Add(path, kind.Value, description);
                }
                else if (SoftwareDataCatalog.SettingsTemporary().IsMatch(relative) || SoftwareDataCatalog.KeyTemporary().IsMatch(relative) || relative == "video-trials.json.rejected")
                { Add(path, scope == SoftwareDataScope.Settings ? scope : SoftwareDataScope.Legacy, "设置写入或迁移遗留文件"); }
                else { retained.Add("未识别：" + path); }
            });

            if (scope == SoftwareDataScope.All)
            {
                Walk(_bindings ?? SteamVR.OpenVrBindingDirectoryRoot.ResolveUserDocumentsInput(), false, path =>
                {
                    if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { return; }
                    bool owned;
                    try { owned = OwnedBinding(path); }
                    catch (Exception e) when (IsFileError(e)) { retained.Add("绑定文件无法读取：" + path); return; }
                    if (owned) { Add(path, scope, "SteamVR 个人硬件绑定"); }
                    else if (Path.GetFileName(path).StartsWith(AppIdentity.SteamVrApplicationKey, StringComparison.OrdinalIgnoreCase))
                    { retained.Add("无法确认绑定归属：" + path); }
                });
            }
            if (_temp is not null && scope is SoftwareDataScope.All or SoftwareDataScope.History)
            {
                Walk(_temp, false, path =>
                {
                    if (SoftwareDataCatalog.TransferTemporary().IsMatch(Path.GetFileName(path)))
                    { Add(path, SoftwareDataScope.History, "图片传输临时文件"); }
                }, "VRPSO-*.png");
            }
        }
        catch (Exception e) when (IsFileError(e) || e is ArgumentException or NotSupportedException)
        {
            blocked = true;
            retained.Add(e is InvalidDataException ? e.Message : "无法安全完成扫描，请检查路径和读取权限。");
        }
        return new(scope, oldInstallation, files.Values.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray(), retained, blocked);

        void OldBundle(string path)
        {
            if (SoftwareDataCatalog.OldInstallBundle().IsMatch(Path.GetFileName(path)))
            { Add(path, SoftwareDataScope.Legacy, "0.2.7 安装目录诊断包", history: true); }
        }
        void Add(string path, SoftwareDataScope kind, string description, bool history = false)
        {
            if (scope != SoftwareDataScope.All && scope != kind && !(scope == SoftwareDataScope.History && history)) { return; }
            FileInfo info = new(path);
            files.TryAdd(path, new(path, info.Length, info.LastWriteTimeUtc, description));
        }
        void Walk(string directory, bool descend, Action<string> visit, string pattern = "*", int depth = 0)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 12) { throw new InvalidDataException("目录层级超出扫描范围"); }
            CheckAncestors(directory);
            if (!Directory.Exists(directory)) { return; }
            foreach (string path in Directory.EnumerateFileSystemEntries(directory, pattern))
            {
                token.ThrowIfCancellationRequested();
                if (++inspected > 50000) { throw new InvalidDataException("文件数量超过单次安全扫描上限"); }
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) { retained.Add("跳过链接：" + path); continue; }
                if ((attributes & FileAttributes.Directory) == 0) { visit(path); }
                else if (descend)
                {
                    if (depth == 0 && Path.GetFileName(path).ToLowerInvariant() is not
                        ("adb-runtime" or "hdc-runtime" or "identity" or "steamvr" or "logs" or "translation" or "diagnostics" or "troubleshooting" or "updates"))
                    { retained.Add("未识别的目录：" + path); continue; }
                    Walk(path, true, visit, depth: depth + 1);
                }
            }
        }
        void HandleUpdate(string relative, string path)
        {
            string[] parts = relative.Split('/');
            if (parts.Length == 4 && parts[1] == "runner" && Guid.TryParseExact(parts[2], "N", out _))
            {
                string journal = Path.Combine(Path.GetDirectoryName(path)!, "update-recovery.json");
                bool finished = IsFinishedUpdate(parts[2]);
                if (!finished)
                {
                    retained.Add("保留更新恢复文件：" + path);
                    if (File.Exists(journal)) { blocked = true; }
                }
                else if (parts[3] is "update-recovery.json" or "update-recovery.lock" or AppIdentity.MaintenanceExecutableName)
                { Add(path, File.Exists(journal) ? SoftwareDataScope.History : SoftwareDataScope.Legacy, "已完成的更新", history: true); }
                else { retained.Add("未识别的更新文件：" + path); }
                return;
            }
            if (parts.Length == 3 && parts[1] is "downloads" or "health")
            {
                string name = parts[2];
                string tokenName = name.Split('.')[0];
                if (!Guid.TryParseExact(tokenName, "N", out _) ||
                    (parts[1] == "health" ? name != tokenName + ".json" : name != tokenName + ".zip" && name != tokenName + ".zip.tmp")) { return; }
                string runner = Path.Combine(_local, "updates", "runner", tokenName);
                string stage = Path.Combine(Path.GetDirectoryName(_install)!, "." + AppIdentity.LocalDataFolderName + "-stage-" + tokenName);
                if (Directory.Exists(stage) || (Directory.Exists(runner) && !IsFinishedUpdate(tokenName)))
                { retained.Add("保留更新事务文件：" + path); return; }
                bool legacy = Directory.Exists(runner) && !File.Exists(Path.Combine(runner, "update-recovery.json"));
                Add(path, legacy ? SoftwareDataScope.Legacy : SoftwareDataScope.History, "更新下载与健康记录", history: true);
                return;
            }
            retained.Add("未识别的更新文件：" + path);
        }
    }

    private bool IsFinishedUpdate(string id)
    {
        string journal = Path.Combine(_local, "updates", "runner", id, "update-recovery.json");
        if (File.Exists(journal))
        {
            return TryJson(journal, json => json.TryGetProperty("finished", out var done) && done.ValueKind == JsonValueKind.True &&
                json.TryGetProperty("token", out var token) && token.GetString() == id);
        }
        // Early public updaters had no journal. Only a matching health receipt
        // beyond the entire handoff window can identify a completed old runner.
        string receipt = Path.Combine(_local, "updates", "health", id + ".json");
        return TryJson(receipt, json => json.TryGetProperty("token", out var token) && token.GetString() == id &&
            json.TryGetProperty("healthyAt", out var time) && time.TryGetDateTimeOffset(out var healthyAt) &&
            healthyAt < DateTimeOffset.UtcNow.AddDays(-1));
    }

    private bool UnifiedSettingsExist() => TryJson(Path.Combine(_local, "settings.json"), json =>
        json.TryGetProperty("schemaVersion", out var schema) && schema.TryGetInt32(out int version) && version is >= 1 and <= Settings.AppSettings.CurrentSchemaVersion &&
        json.TryGetProperty("controllerHand", out var hand) && hand.ValueKind == JsonValueKind.String);
    private static bool KnownControllerPreference(string file) => TryJson(file, json =>
        json.TryGetProperty("controllerHand", out var hand) && hand.ValueKind == JsonValueKind.String && hand.GetString() is "Left" or "Right");

    private static bool OwnedBinding(string file) => TryJson(file, json =>
        json.TryGetProperty("app_key", out var key) && key.ValueKind == JsonValueKind.String && key.GetString() == AppIdentity.SteamVrApplicationKey &&
        json.TryGetProperty("controller_type", out var type) && type.ValueKind == JsonValueKind.String &&
        json.TryGetProperty("bindings", out var sets) && sets.ValueKind == JsonValueKind.Object);

    private static bool TryJson(string file, Func<JsonElement, bool> match)
    {
        CheckAncestors(file);
        if (!File.Exists(file)) { return false; }
        using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 1024 * 1024) { return false; }
        try
        {
            using var doc = JsonDocument.Parse(stream);
            return doc.RootElement.ValueKind == JsonValueKind.Object && match(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return false; }
    }

    private static bool VerifiedInstallation(string root)
    {
        string exe = Path.Combine(Path.GetFullPath(root), AppIdentity.ExecutableName);
        CheckAncestors(exe);
        if (!File.Exists(exe) || !File.Exists(Path.Combine(root, "app", "VRPhoneScreenOverlay.dll"))) { return false; }
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(exe);
        return info.ProductName == AppIdentity.ProductName && new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) >= new Version(0, 2, 7) &&
            TryJson(Path.Combine(root, "app", "manifest.vrmanifest"), json =>
                json.TryGetProperty("applications", out var apps) && apps.ValueKind == JsonValueKind.Array &&
                apps.EnumerateArray().Any(app => app.TryGetProperty("app_key", out var key) && key.GetString() == AppIdentity.SteamVrApplicationKey));
    }

    private static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException;
    private static void CheckAncestors(string file)
    {
        for (string? path = Path.GetFullPath(file); path is not null; path = Path.GetDirectoryName(path))
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                { throw new InvalidDataException("跳过链接路径：" + path); }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
