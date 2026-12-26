using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.Session;

// The composition root supplies the existing Android graph only while Android is selected.
// Each published graph is immutable; operations capture it once and never redirect on failure.
public sealed record PhonePlatformServices(IAndroidConnectionService Connection, IAndroidVideoSessionFactory Video,
    IAndroidControlSessionFactory Control, IAndroidAudioSessionFactory? Audio, IAndroidKeyguardStateService? Keyguard,
    IAndroidMediaPlaybackControl? Playback, IAndroidImageTransfer Transfer, Func<string, string, CancellationToken, Task> SendPhoto);

public sealed class PhonePlatformConnection : IAndroidConnectionService, IAndroidConnectionManagementService,
    IAndroidConnectionInspectionService, IAndroidWirelessConnectionService, IAndroidVideoSessionFactory, IAndroidControlSessionFactory,
    IAndroidAudioSessionFactory, IAndroidKeyguardStateService, IAndroidMediaPlaybackControl, IAndroidImageTransfer
{
    private readonly Func<PhonePlatformServices> _android;
    private readonly IPhoneClipboardSink _clipboard;
    private readonly SemaphoreSlim _change = new(1, 1);
    private volatile PhonePlatformServices? _active;
    private volatile PhonePlatformServices? _stopping;
    private readonly object _transferGate = new();
    // At most one operation per existing screenshot/photo producer. Switching cancels and drains the old generation.
    private CancellationTokenSource _transfers = new();
    private int _transferCount;
    private TaskCompletionSource? _drained;
    private long _photoTargetSince;
    private string? _lastHarmonyPhotoTarget;
    internal void ObserveHarmonyPhotoTarget(string key)
    {
        var previous = Interlocked.Exchange(ref _lastHarmonyPhotoTarget, key);
        if (previous != null && previous != key) { Interlocked.Exchange(ref _photoTargetSince, DateTime.Now.Ticks); }
    }

    public DateTime PhotoTargetSince => new(Interlocked.Read(ref _photoTargetSince), DateTimeKind.Local);
    private bool _started;
    private bool _disposed;
    private static readonly AndroidConnectionSnapshot _switching = new(0, AndroidConnectionState.Discovering,
        "PHONE_PLATFORM_CHANGING", "正在切换手机平台", [], null, DateTimeOffset.MinValue, null);
    public HarmonyPreferences Preferences { get; private set; }
    private readonly Func<HarmonyPreferences, CancellationToken, Task> _save;
    public PhonePlatformConnection(Func<PhonePlatformServices> android, IPhoneClipboardSink clipboard)
        : this(android, clipboard, HarmonyPreferences.Load(), (settings, token) => settings.SaveAsync(token)) { }
    internal PhonePlatformConnection(Func<PhonePlatformServices> android, IPhoneClipboardSink clipboard, HarmonyPreferences initial,
        Func<HarmonyPreferences, CancellationToken, Task> save)
    {
        _save = save;
        _android = android;
        _clipboard = clipboard;
        Preferences = initial;
        Activate(Preferences);
    }
    private void Activate(HarmonyPreferences settings)
    {
        if (settings.Enabled)
        {
#pragma warning disable CA2000 // Connection ownership is held by _active until switch or disposal.
            var hos = new HarmonyPhoneConnection(settings, _clipboard, ObserveHarmonyPhotoTarget);
            _active = new(hos, hos, hos, null, null, null, hos, hos.SendPhotoAsync);
#pragma warning restore CA2000
        }
        else { _active = _android(); }
        _active.Connection.StateChanged += Forward;
    }
    private void Forward(object? sender, AndroidConnectionChangedEventArgs args)
    { if (ReferenceEquals(sender, _active?.Connection)) { StateChanged?.Invoke(this, args); } }
    public event EventHandler<AndroidConnectionChangedEventArgs>? StateChanged;
    public AndroidConnectionSnapshot Snapshot => _active?.Connection.Snapshot ?? _switching;
    private PhonePlatformServices Current => _active ?? throw new AndroidConnectionException("PHONE_PLATFORM_CHANGING", "正在切换手机平台");
    private PhonePlatformServices ForDevice(string? key)
    {
        var active = Current;
        if (key != null && active.Connection.Snapshot.SelectedDevice?.DeviceKey != key)
        { throw new AndroidConnectionException("CONNECTION_DEVICE_NOT_READY", "手机连接已变更"); }
        return active;
    }
    public async Task ChangeAsync(HarmonyPreferences settings, Func<CancellationToken, ValueTask> stopMedia, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(stopMedia);
        await _change.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (settings.Enabled && settings.Address.Length != 0 && !HarmonyTools.IsAddress(settings.Address))
            { throw new AndroidConnectionException("HARMONY_INVALID_ADDRESS", "请输入无线调试 IP 和端口"); }
            var old = Current;
            _stopping = old;
            Task draining = FreezeTransfers();
            old.Connection.StateChanged -= Forward;
            StateChanged?.Invoke(this, new(_switching));
            try
            {
                try { await stopMedia(CancellationToken.None).ConfigureAwait(false); }
                finally
                {
                    await draining.ConfigureAwait(false);
                    await old.Connection.DisposeAsync().ConfigureAwait(false);
                    if (_clipboard is PhoneClipboardStore store) { store.ClearSource(); }
                }
                await _save(settings, token).ConfigureAwait(false);
                if (settings.Enabled != Preferences.Enabled || settings.DeviceKey != Preferences.DeviceKey || settings.Address != Preferences.Address)
                { Interlocked.Exchange(ref _photoTargetSince, DateTime.Now.Ticks); }
                Preferences = settings;
            }
            finally
            {
                _stopping = null;
                _transfers.Dispose();
                _transfers = new();
                Activate(Preferences);
                if (_started) { await Current.Connection.StartAsync(CancellationToken.None).ConfigureAwait(false); }
                StateChanged?.Invoke(this, new(Snapshot));
            }
        }
        finally { _change.Release(); }
    }
    public async ValueTask StartAsync(CancellationToken cancellationToken)
    {
        await _change.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { _started = true; await Current.Connection.StartAsync(cancellationToken).ConfigureAwait(false); }
        finally { _change.Release(); }
    }
    public ValueTask RefreshAsync(CancellationToken cancellationToken) => Current.Connection.RefreshAsync(cancellationToken);
    public async ValueTask SelectDeviceAsync(string deviceKey, CancellationToken cancellationToken)
    {
        // The caller may already hold the media lifecycle gate. Never wait on a platform
        // switch that is draining media under that same gate.
        if (!await _change.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        { throw new AndroidConnectionException("PHONE_PLATFORM_CHANGING", "正在切换手机平台"); }
        try
        {
            await Current.Connection.SelectDeviceAsync(deviceKey, cancellationToken).ConfigureAwait(false);
            if (Preferences.Enabled)
            {
                var updated = Preferences with { DeviceKey = deviceKey };
                await _save(updated, cancellationToken).ConfigureAwait(false);
                if (Preferences.DeviceKey != deviceKey)
                {
                    if (_clipboard is PhoneClipboardStore store) { store.ClearSource(); }
                }
                Preferences = updated;
            }
        }
        finally { _change.Release(); }
    }
    public ConnectionManagementSnapshot ManagementSnapshot => _active?.Connection is IAndroidConnectionManagementService management ?
        management.ManagementSnapshot : new(Preferences.Address.Length == 0 ? PhoneConnectionMethod.Usb : PhoneConnectionMethod.WirelessManual,
        Snapshot.Devices.Select(d => new ManagedAndroidDevice(d.DeviceKey, d.DisplayName, d.Model, d.Transport, true, d.Status, d.IsSelected, false, null)).ToArray());
    private IAndroidConnectionManagementService Management => Current.Connection as IAndroidConnectionManagementService ??
        throw new AndroidConnectionException("HARMONY_MANAGEMENT", "请使用鸿蒙连接设置");
    public ValueTask SetConnectionMethodAsync(PhoneConnectionMethod method, CancellationToken cancellationToken) => Management.SetConnectionMethodAsync(method, cancellationToken);
    public ValueTask SetConnectionMethodAsync(PhoneConnectionMethod method, bool preserveCurrentConnection, CancellationToken cancellationToken) =>
        Management.SetConnectionMethodAsync(method, preserveCurrentConnection, cancellationToken);
    public ValueTask SetDeviceAutoConnectAsync(string deviceKey, bool enabled, CancellationToken cancellationToken) => Management.SetDeviceAutoConnectAsync(deviceKey, enabled, cancellationToken);
    public ValueTask ForgetDeviceAsync(string deviceKey, CancellationToken cancellationToken) => Management.ForgetDeviceAsync(deviceKey, cancellationToken);
    public ValueTask DisconnectSelectionAsync(CancellationToken cancellationToken) => Management.DisconnectSelectionAsync(cancellationToken);
    public ValueTask ConnectKnownDeviceAsync(string deviceKey, CancellationToken cancellationToken) => Management.ConnectKnownDeviceAsync(deviceKey, cancellationToken);
    public ValueTask RenameDeviceAsync(string deviceKey, string name, CancellationToken cancellationToken) => Management.RenameDeviceAsync(deviceKey, name, cancellationToken);
    public ValueTask SaveDevicePreferencesAsync(string deviceKey, string? customName, bool autoConnect, CancellationToken cancellationToken) =>
        Management.SaveDevicePreferencesAsync(deviceKey, customName, autoConnect, cancellationToken);
    public bool IsSelectedDevice(string deviceKey) => Current.Connection is IAndroidConnectionManagementService management ?
        management.IsSelectedDevice(deviceKey) : Snapshot.SelectedDevice?.DeviceKey == deviceKey;
    public ValueTask<AndroidOperationResult> ExecuteWirelessAsync(WirelessAdbOperation operation, string endpoint, string pairingCode, CancellationToken cancellationToken) =>
        Current.Connection is IAndroidWirelessConnectionService wireless ? wireless.ExecuteWirelessAsync(operation, endpoint, pairingCode, cancellationToken) :
        ValueTask.FromResult(new AndroidOperationResult(false, "HARMONY_MANAGEMENT", "请使用鸿蒙无线地址"));
    public Task<AndroidConnectionInspection> InspectConnectionAsync(CancellationToken token) => Current.Connection is IAndroidConnectionInspectionService inspector ?
        inspector.InspectConnectionAsync(token) : Task.FromResult(new AndroidConnectionInspection("HDC", 0, 0, "unknown", []));
    public ValueTask<(int Width, int Height)?> ReadDisplaySizeAsync(string? deviceKey, CancellationToken token) =>
        ForDevice(deviceKey).Video.ReadDisplaySizeAsync(deviceKey, token);
    public ValueTask<IAndroidVideoSession> OpenAsync(string? deviceKey, AndroidVideoOptions options, CancellationToken cancellationToken) =>
        ForDevice(deviceKey).Video.OpenAsync(deviceKey, options, cancellationToken);
    public ValueTask<IAndroidControlSession> OpenAsync(string? deviceKey, CancellationToken cancellationToken) =>
        ForDevice(deviceKey).Control.OpenAsync(deviceKey, cancellationToken);
    public ValueTask<IAndroidControlSession> OpenDesktopAsync(string? deviceKey, CancellationToken cancellationToken) =>
        ForDevice(deviceKey).Control.OpenDesktopAsync(deviceKey, cancellationToken);
    public ValueTask<IAndroidAudioSession> OpenAsync(string? deviceKey, AndroidAudioOptions options, CancellationToken cancellationToken) =>
        (ForDevice(deviceKey).Audio ?? throw new AndroidConnectionException("HARMONY_NO_AUDIO", "鸿蒙桥接未提供手机内部音频")).OpenAsync(deviceKey, options, cancellationToken);
    public ValueTask<AndroidKeyguardSnapshot> ProbeAsync(string? deviceKey, CancellationToken cancellationToken) =>
        ForDevice(deviceKey).Keyguard?.ProbeAsync(deviceKey, cancellationToken) ?? ValueTask.FromResult(new AndroidKeyguardSnapshot(AndroidKeyguardState.Unknown, "HARMONY_NO_KEYGUARD", "鸿蒙锁屏状态不可用"));
    public ValueTask<AndroidMediaPauseLease> PauseForVrInterruptionAsync(string? deviceKey, CancellationToken cancellationToken)
    {
        var graph = _active ?? _stopping;
        // During teardown the selected graph is already frozen. Pause only the pinned old endpoint.
        if (graph?.Playback != null && deviceKey != null && graph.Connection.Snapshot.SelectedDevice?.DeviceKey == deviceKey)
        { return graph.Playback.PauseForVrInterruptionAsync(deviceKey, cancellationToken); }
        return ValueTask.FromResult(new AndroidMediaPauseLease(deviceKey, false, "PHONE_MEDIA_PAUSE_UNAVAILABLE", "手机媒体播放控制不可用"));
    }
    public ValueTask ResumeAfterVrReadyAsync(AndroidMediaPauseLease lease, CancellationToken cancellationToken) =>
        lease.ResumeRequired ? ForDevice(lease.DeviceKey).Playback?.ResumeAfterVrReadyAsync(lease, cancellationToken) ?? ValueTask.CompletedTask : ValueTask.CompletedTask;
    private Task FreezeTransfers()
    {
        Task drain;
        lock (_transferGate)
        {
            _active = null;
            drain = _transferCount == 0 ? Task.CompletedTask :
                (_drained ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
        return Task.WhenAll(_transfers.CancelAsync(), drain);
    }
    private async Task TransferAsync(string key, Func<PhonePlatformServices, CancellationToken, Task> operation, CancellationToken token)
    {
        PhonePlatformServices graph;
        CancellationTokenSource lifetime;
        lock (_transferGate)
        {
            graph = ForDevice(key);
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, _transfers.Token);
            _transferCount++;
        }
        try
        {
            await operation(graph, lifetime.Token).ConfigureAwait(false);
            lifetime.Token.ThrowIfCancellationRequested();
        }
        finally
        {
            lifetime.Dispose();
            lock (_transferGate)
            {
                if (--_transferCount == 0) { _drained?.TrySetResult(); _drained = null; }
            }
        }
    }
    public Task SendAsync(string deviceKey, byte[] png, CancellationToken token) =>
        TransferAsync(deviceKey, (g, t) => g.Transfer.SendAsync(deviceKey, png, t), token);
    public Task SendPhotoAsync(string deviceKey, string path, CancellationToken token) =>
        TransferAsync(deviceKey, (g, t) =>
        {
            var since = PhotoTargetSince;
            return since.Ticks != 0 && !VrcPhotoSyncService.IsNewPhoto(path, since)
                ? Task.FromException(new InvalidOperationException("PHOTO_TARGET_CHANGED"))
                : g.SendPhoto(deviceKey, path, t);
        }, token);
    public Task SendHarmonyTextAsync(string deviceKey, string text, CancellationToken token) =>
        TransferAsync(deviceKey, (g, t) => g.Connection is HarmonyPhoneConnection hos ? hos.SendTextAsync(deviceKey, text, t) :
            Task.FromException(new InvalidOperationException("HARMONY_DEVICE_CHANGED")), token);
    public async ValueTask DisposeAsync()
    {
        await _change.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) { return; }
            _disposed = true;
            var old = _active;
            await FreezeTransfers().ConfigureAwait(false);
            _transfers.Dispose();
            if (old != null) { old.Connection.StateChanged -= Forward; await old.Connection.DisposeAsync().ConfigureAwait(false); }
        }
        finally { _change.Release(); }
    }
}
