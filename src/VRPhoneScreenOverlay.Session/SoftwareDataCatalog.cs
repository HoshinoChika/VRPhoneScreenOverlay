using System.Text.RegularExpressions;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Session;

public enum SoftwareDataScope { Settings, History, Legacy, All }

internal static partial class SoftwareDataCatalog
{
    // Paths are relative to the product's local data directory. Add the previous
    // location as a legacy rule whenever a public release moves its writer.
    internal static SoftwareDataScope? Classify(string path)
    {
        string name = Path.GetFileName(path);
        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && name.Length > 37 && name[^37] == '.' &&
            Guid.TryParseExact(name.AsSpan(name.Length - 36, 32), "N", out _) && path.StartsWith("diagnostics/", StringComparison.OrdinalIgnoreCase))
        { path = path[..^37]; }
        if (SettingsFiles().IsMatch(path)) { return SoftwareDataScope.Settings; }
        if (HistoryFiles().IsMatch(path) || IncidentFiles().IsMatch(path) || CaptureFiles().IsMatch(path)) { return SoftwareDataScope.History; }
        if (PrivateFiles().IsMatch(path) || RuntimeFiles().IsMatch(path)) { return SoftwareDataScope.All; }
        return null;
    }

    private const string Id = "[0-9a-f]{32}";
    private const string Flags = "(?i)";
    [GeneratedRegex(Flags + @"^(?:(?:settings|input|connections|harmony|phone-overlay-placement|clipboard-settings|video-trials)\.json|wireless-endpoint\.txt|translation/(?:translation\.json|deepseek\.key))(?:\.new|\.tmp)?$")]
    private static partial Regex SettingsFiles();

    [GeneratedRegex(Flags + @"^(?:logs/(?:startup-failure\.json|android-(?:events|\d{8})(?:\.\d{8}T\d{13}-" + Id + @")?\.jsonl)|diagnostics/资料说明\.txt|diagnostics/(?:local|outgoing)/(?:diagnostic-|VRPhoneScreenOverlay-Diagnostics-)" + Id + @"\.zip|diagnostics/component-recovery/(?:installation|runtime|binding-tool)\.json|troubleshooting/[0-9a-f]{64}/(?:outbox|investigations)/" + Id + @"\.json|video-resolver-usage\.json(?:\.tmp)?|translation/capture-preview\.(?:png|request))$")]
    private static partial Regex HistoryFiles();

    [GeneratedRegex(Flags + @"^diagnostics/incidents/" + Id + @"/(?:(?:state|exit|shutdown-intent|failure|failures|health|monitor-ready|crash-events|observer|flight-failure|flight-record|capture-status)\.json|(?:monitor|owner)\.lock|monitor\.exe|timeline-\d{10}(?:-" + Id + @")?\.jsonl|stop)(?:\.tmp)?$")]
    private static partial Regex IncidentFiles();

    [GeneratedRegex(Flags + @"^diagnostics/captures/(?:startup\.request|" + Id + @"\.request\.tmp|store\.lock|exports/(?:window-)?" + Id + @"\.zip|" + Id + @"/(?:state\.json|flight-record\.json|capture(?:-status\.json|-ready\.json|\.lock|\.exe|-heartbeat|-stop|-safe|-request)|private-dumps/\d+-(?:first-chance|unhandled|termination|unresponsive|functional-failure|pipeline-stall|user-report)\.dmp(?:\.json)?))$")]
    private static partial Regex CaptureFiles();

    [GeneratedRegex(Flags + @"^(?:identity/troubleshooting\.key|usage-installation-id\.txt|translation-installation\.key|steamvr/(?:physical-keys-v1\.applied|action_manifest\.json|default-source/action_manifest\.json))(\.new)?$")]
    private static partial Regex PrivateFiles();

    [GeneratedRegex(Flags + @"^(?:hdc-runtime/(?:[a-f0-9]{16}-[a-f0-9]{16}|\.stage-" + Id + @")/(?:hdc\.exe|libusb_shared\.dll)|adb-runtime/(?:prepare\.lock|(?:[a-f0-9]{64}|\.stage-" + Id + @")/(?:adb\.exe|AdbWin(?:Usb)?Api\.dll|\.vrpso-adb-repair\.lock))|steamvr/(?:default-source/bindings/|bindings/|user-bindings/|applied-bindings/" + Id + @"/|\.saved-snapshot-" + Id + @"/)[a-z0-9_.-]+\.json(?:\.new|\.capture-new)?)$")]
    private static partial Regex RuntimeFiles();

    [GeneratedRegex(Flags + @"^VRPhoneScreenOverlay-Diagnostics-" + Id + @"\.zip$")]
    internal static partial Regex OldInstallBundle();

    [GeneratedRegex(Flags + @"^(?:\.settings\.json\." + Id + @"|phone-overlay-placement\.json\." + Id + @")\.tmp$")]
    internal static partial Regex SettingsTemporary();

    [GeneratedRegex(Flags + @"^(?:identity/troubleshooting\.key|translation-installation\.key)\." + Id + @"\.tmp$")]
    internal static partial Regex KeyTemporary();

    [GeneratedRegex(Flags + @"^VRPSO-\d{8}-\d{6}-[0-9a-f]{8}\.png$")]
    internal static partial Regex TransferTemporary();

    internal static bool IsTranslationRecord(string name) => TranslationHistoryLimits.IsRecordName(name);
}
