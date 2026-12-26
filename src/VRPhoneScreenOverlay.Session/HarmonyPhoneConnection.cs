using System.ComponentModel;
using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.Session;

internal sealed partial class HarmonyPhoneConnection(HarmonyPreferences preferences, IPhoneClipboardSink clipboard, Action<string> observePhotoTarget) :
    IAndroidConnectionService, IAndroidConnectionInspectionService, IAndroidVideoSessionFactory, IAndroidControlSessionFactory, IAndroidImageTransfer
{
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _scan = new(1, 1);
    private readonly object _gate = new();
    private Task? _loop;
    private HarmonyTools? _tools;
    private string _preferred = preferences.DeviceKey;
    private string? _target;
    private CancellationTokenSource _epoch = new();
    private Dictionary<string, string> _targets = new(StringComparer.Ordinal);
    private HarmonyPhoneVideo? _video;
    private TaskCompletionSource? _videoOpening;
    private AndroidConnectionSnapshot _snapshot = new(0, AndroidConnectionState.Created, "HARMONY_CREATED",
        "等待鸿蒙设备", [], null, DateTimeOffset.UtcNow, null);
    public AndroidConnectionSnapshot Snapshot { get { lock (_gate) { return _snapshot; } } }
    public event EventHandler<AndroidConnectionChangedEventArgs>? StateChanged;
    public ValueTask StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) { _loop ??= Task.Run(DiscoverAsync, CancellationToken.None); }
        return ValueTask.CompletedTask;
    }
    private async Task DiscoverAsync()
    {
        try
        {
            do
            {
                await RefreshAsync(_stop.Token).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(3), _stop.Token).ConfigureAwait(false);
            } while (!_stop.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }

    public async ValueTask RefreshAsync(CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, cancellationToken);
        await _scan.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            _tools ??= await HarmonyTools.ResolveAsync(preferences, deadline.Token).ConfigureAwait(false);
            string listing = await _tools.RunAsync(["list", "targets", "-v"], deadline.Token).ConfigureAwait(false);
            if (preferences.Address.Length != 0 && !listing.Split('\n').Any(line => line.Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries) is [var address, "TCP", "Connected" or "Ready", ..] && address == preferences.Address))
            {
                if (!HarmonyTools.IsAddress(preferences.Address)) { throw new IOException("HARMONY_INVALID_ADDRESS"); }
                await _tools.RunAsync(["tconn", preferences.Address], deadline.Token).ConfigureAwait(false);
                listing = await _tools.RunAsync(["list", "targets", "-v"], deadline.Token).ConfigureAwait(false);
            }
            var (devices, targets) = ReadTargets(listing, preferences.Address);
            AndroidDeviceView? active;
            lock (_gate)
            {
                active = ChooseDevice(devices, _preferred);
                if (active != null) { _preferred = active.DeviceKey; }
            }
            AndroidDeviceDetails? details = null;
            if (active != null)
            {
                devices[devices.IndexOf(active)] = active with { IsSelected = true };
                details = new(active.DeviceKey, "", "", active.Model, "", "", null, "", active.Transport)
                {
                    IsHarmony = true,
                    Capabilities = new(new(AndroidCapabilityState.Available, "HARMONY_VIDEO", "H.264"),
                    new(AndroidCapabilityState.Available, "HARMONY_CONTROL", "单指触控"),
                    new(AndroidCapabilityState.Unavailable, "HARMONY_NO_AUDIO", "鸿蒙桥接未提供内部音频"))
                };
            }
            string message = details != null ? "鸿蒙设备已连接" :
                devices.Exists(d => d.Status == AndroidDeviceStatus.Unauthorized) ? "请在鸿蒙手机上确认调试授权" :
                devices.Count == 0 ? "没有发现设备，请检查 USB 或无线调试地址" : "请选择已授权的鸿蒙设备";
            Publish(devices, targets, details, message);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or Win32Exception or UnauthorizedAccessException)
        { Publish([], new(), null, HarmonyTools.Describe(e), false); }
        finally { _scan.Release(); }
    }

    public async Task<AndroidConnectionInspection> InspectConnectionAsync(CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, token);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        AndroidConnectionInspectionStage stage;
        try
        {
            var tools = await HarmonyTools.ResolveAsync(preferences, linked.Token).ConfigureAwait(false);
            string listing = await tools.RunAsync(["list", "targets", "-v"], linked.Token).ConfigureAwait(false);
            var (devices, _) = ReadTargets(listing, preferences.Address);
            stage = new("hdc_targets", true, false, null, "none", 0,
                (long)System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, devices.Count)
            {
                ReadyDevices = devices.Count(d => d.Status == AndroidDeviceStatus.Ready),
                UnauthorizedDevices = devices.Count(d => d.Status == AndroidDeviceStatus.Unauthorized),
                OfflineDevices = devices.Count(d => d.Status == AndroidDeviceStatus.Offline)
            };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or Win32Exception or UnauthorizedAccessException)
        {
            bool timeout = e.Message == "HARMONY_HDC_TIMEOUT";
            stage = new("hdc_targets", false, timeout, timeout ? "command" : null, "hdc_unavailable", -1,
                (long)System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, null);
        }
        return new("HDC", 0, 0, "unknown", [stage]);
    }

    internal static (List<AndroidDeviceView> Devices, Dictionary<string, string> Targets) ReadTargets(string listing, string address)
    {
        var devices = new List<AndroidDeviceView>();
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in listing.Split('\n'))
        {
            string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 || !HarmonyTools.SafeTarget(fields[0])) { continue; }
            bool usb = address.Length == 0;
            if (usb ? fields[1] != "USB" : fields[1] != "TCP" || fields[0] != address) { continue; }
            string key = HarmonyTools.Key(fields[0]);
            if (!targets.TryAdd(key, fields[0])) { continue; }
            AndroidDeviceStatus status = fields[2] switch
            {
                "Ready" or "Connected" => AndroidDeviceStatus.Ready,
                "Unauthorized" => AndroidDeviceStatus.Unauthorized,
                _ => AndroidDeviceStatus.Offline
            };
            string model = "HarmonyOS · " + key[^4..];
            devices.Add(new(key, model, model, status, usb ? AndroidTransport.Usb : AndroidTransport.Network, false));
        }
        return (devices, targets);
    }

    internal static AndroidDeviceView? ChooseDevice(List<AndroidDeviceView> devices, string preferred)
    {
        if (preferred.Length == 0 && devices.Count == 1) { preferred = devices[0].DeviceKey; }
        return devices.Find(d => d.DeviceKey == preferred && d.Status == AndroidDeviceStatus.Ready);
    }

    internal void Publish(List<AndroidDeviceView> devices, Dictionary<string, string> targets, AndroidDeviceDetails? details, string message, bool successfulScan = true)
    {
        AndroidConnectionSnapshot snapshot;
        CancellationTokenSource? previous = null;
        lock (_gate)
        {
            if (_stop.IsCancellationRequested) { return; }
            string? next = details == null ? null : targets[details.DeviceKey];
            // Publish the cutoff under the same lock as the selected endpoint, before observers can send to it.
            if (next != null && next != _target) { observePhotoTarget(details!.DeviceKey); }
            if (_target != next) { previous = _epoch; _epoch = new(); _target = next; }
            _targets = targets;
            snapshot = _snapshot = new(_snapshot.Revision + 1, next == null ? AndroidConnectionState.WaitingForDevice : AndroidConnectionState.Ready,
                next == null ? "HARMONY_WAITING" : "HARMONY_READY", message, devices.ToArray(), details, DateTimeOffset.UtcNow, successfulScan ? DateTimeOffset.UtcNow : _snapshot.LastSuccessfulScanAt);
        }
        if (previous != null) { previous.Cancel(); previous.Dispose(); }
        StateChanged?.Invoke(this, new(snapshot));
    }

    public async ValueTask SelectDeviceAsync(string deviceKey, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_targets.ContainsKey(deviceKey)) { throw new IOException("HARMONY_DEVICE_CHANGED"); }
            _preferred = deviceKey;
        }
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }
    private (HarmonyTools Tools, string Target, CancellationToken Epoch) Resolve(string? key)
    {
        lock (_gate)
        {
            if (_target == null || _tools == null || _stop.IsCancellationRequested || key != _snapshot.SelectedDevice?.DeviceKey)
            { throw new AndroidConnectionException("HARMONY_DEVICE_CHANGED", "所选鸿蒙设备已断开"); }
            return (_tools, _target, _epoch.Token);
        }
    }
    public async ValueTask<IAndroidVideoSession> OpenAsync(string? deviceKey, AndroidVideoOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var requested = Resolve(deviceKey);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(requested.Epoch, cancellationToken);
        string forwards = await requested.Tools.RunAsync(["-t", requested.Target, "fport", "ls"], linked.Token).ConfigureAwait(false);
        if (forwards.Split('\n').Any(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is [var owner, ..] &&
            owner == requested.Target && (line.Contains("scrcpy_grpc_socket", StringComparison.Ordinal) || line.Contains("uitest_socket", StringComparison.Ordinal))))
        {
            // A host forwarding entry survives a dead device socket. Inspect the device without removing another tool's rules.
            string sockets = await requested.Tools.RunAsync(["-t", requested.Target, "shell", "cat /proc/net/unix"], linked.Token).ConfigureAwait(false);
            if (!CanReuseWithStaleForwards(sockets))
            { throw new AndroidConnectionException("HARMONY_DEVICE_BUSY", "此设备的调试通道仍在使用，或无法确认是否已释放"); }
        }
        TaskCompletionSource opening = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (Resolve(deviceKey).Epoch != requested.Epoch) { throw new IOException("HARMONY_DEVICE_CHANGED"); }
            if (_video != null || _videoOpening != null) { throw new AndroidConnectionException("HARMONY_VIDEO_BUSY", "鸿蒙视频会话已被占用"); }
            _videoOpening = opening;
        }
        HarmonyVideo? bridge = null;
        try
        {
            bridge = await Task.Run(() => HarmonyVideo.Start(requested.Tools, requested.Target, preferences.FramesPerSecond, linked.Token),
                linked.Token).ConfigureAwait(false);
            lock (_gate)
            {
                linked.Token.ThrowIfCancellationRequested();
                if (Resolve(deviceKey).Epoch != requested.Epoch) { throw new IOException("HARMONY_DEVICE_CHANGED"); }
                _video = new(deviceKey!, bridge, v => { lock (_gate) { if (ReferenceEquals(v, _video)) { _video = null; } } }, requested.Epoch);
                bridge = null;
                return _video;
            }
        }
        finally
        {
            try { if (bridge != null) { await bridge.DisposeAsync().ConfigureAwait(false); } }
            finally { lock (_gate) { _videoOpening = null; opening.TrySetResult(); } }
        }
    }
    internal static bool CanReuseWithStaleForwards(string listing)
    {
        string[] lines = listing.Trim().Split('\n');
        if (lines.Length < 2 || !lines[0].StartsWith("Num", StringComparison.Ordinal) ||
            !lines[0].Contains("Inode", StringComparison.Ordinal)) { return false; }
        bool sawNamedSocket = false;
        foreach (string line in lines.Skip(1))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 7 || !fields[0].EndsWith(':')) { return false; }
            if (line.Contains("scrcpy_grpc_socket", StringComparison.Ordinal) || line.Contains("uitest_socket", StringComparison.Ordinal)) { return false; }
            sawNamedSocket |= fields.Length >= 8;
        }
        return sawNamedSocket;
    }

    public ValueTask<IAndroidControlSession> OpenAsync(string? deviceKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var target = Resolve(deviceKey);
            if (_video?.DeviceKey != deviceKey || _video == null) { throw new IOException("HARMONY_VIDEO_NOT_READY"); }
#pragma warning disable CA2000 // Ownership transfers to PhoneControlService through the factory result.
            return ValueTask.FromResult<IAndroidControlSession>(new HarmonyPhoneControl(_video, target.Tools, target.Target, clipboard, SendKeyboardAsync, target.Epoch));
#pragma warning restore CA2000
        }
    }

    private async Task SendKeyboardAsync(string key, DesktopKeyboardInput input, CancellationToken token)
    {
        if (input.Key is not { } edit)
        {
            await SendTextAsync(key, input.Text!, token).ConfigureAwait(false);
            return;
        }
        string code = edit switch
        {
            DesktopEditKey.Backspace => "2055",
            DesktopEditKey.Delete => "2071",
            DesktopEditKey.Enter => "2054",
            DesktopEditKey.Left => "2014",
            DesktopEditKey.Right => "2015",
            DesktopEditKey.Up => "2012",
            DesktopEditKey.Down => "2013",
            DesktopEditKey.Home => "2081",
            DesktopEditKey.End => "2082",
            _ => throw new ArgumentOutOfRangeException(nameof(input))
        };
        var target = Resolve(key);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, target.Epoch);
        string result = await target.Tools.RunAsync(["-t", target.Target, "shell",
            $"uitest uiInput keyEvent {code} && echo VRPSO_KEY_OK"], linked.Token).ConfigureAwait(false);
        if (!result.TrimEnd().EndsWith("VRPSO_KEY_OK", StringComparison.Ordinal)) { throw new IOException("HARMONY_KEY_FAILED"); }
    }

    public async Task SendTextAsync(string key, string text, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length is 0 or > 1024 || text.Any(char.IsControl)) { throw new InvalidDataException("HARMONY_INVALID_TEXT"); }
        var target = Resolve(key);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, target.Epoch);
        // ASCII arguments survive Windows code pages. Only the encoded file crosses HDC.
        var work = Directory.CreateTempSubdirectory("VRPSO-text-");
        const string name = "input.txt";
        string remote = "/data/local/tmp/vrpso-" + Guid.NewGuid().ToString("N") + ".txt";
        try
        {
            await File.WriteAllTextAsync(Path.Combine(work.FullName, name), text, new System.Text.UTF8Encoding(false, true), linked.Token).ConfigureAwait(false);
            await target.Tools.RunAsync(["-t", target.Target, "file", "send", name, remote], linked.Token, work.FullName).ConfigureAwait(false);
            string result = await target.Tools.RunAsync(["-t", target.Target, "shell",
                $"t=$(cat {remote}) && uitest uiInput text \"$t\" && echo VRPSO_TEXT_OK"], linked.Token).ConfigureAwait(false);
            if (!result.TrimEnd().EndsWith("VRPSO_TEXT_OK", StringComparison.Ordinal)) { throw new IOException("HARMONY_TEXT_FAILED"); }
        }
        finally
        {
            try { await target.Tools.RunAsync(["-t", target.Target, "shell", "rm -f " + remote], CancellationToken.None).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or Win32Exception) { }
            finally { work.Delete(true); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        Task opening;
        CancellationTokenSource epoch;
        lock (_gate) { epoch = _epoch; opening = _videoOpening?.Task ?? Task.CompletedTask; }
        await epoch.CancelAsync().ConfigureAwait(false);
        await opening.ConfigureAwait(false);
        if (_loop != null) { await _loop.ConfigureAwait(false); }
        await _scan.WaitAsync().ConfigureAwait(false);
        try { if (_video != null) { await _video.DisposeAsync().ConfigureAwait(false); } }
        finally { _scan.Release(); _scan.Dispose(); _epoch.Dispose(); _stop.Dispose(); }
    }
}
