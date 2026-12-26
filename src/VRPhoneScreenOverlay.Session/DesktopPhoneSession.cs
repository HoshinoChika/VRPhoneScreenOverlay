using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.Media;
using VRPhoneScreenOverlay.SteamVR;

namespace VRPhoneScreenOverlay.Session;

public sealed record DesktopPhoneFrame(int Width, int Height, int SourceWidth, int SourceHeight, int Generation);

/// <summary>Owns one pinned phone stream and its control channel until the desktop surface is released.</summary>
public sealed class DesktopPhoneSession : IAsyncDisposable
{
    private readonly IAndroidConnectionService _phone;
    private readonly string _key;
    private readonly IPhoneAudioService? _audio;
    private readonly Func<string, CancellationToken, ValueTask>? _resume;
    private readonly IAndroidConnectionLogSink _log;
    private bool _controlConnected;
    private string _playbackNotice = string.Empty;
    public PhoneAudioSnapshot? Audio => _audio?.Snapshot;
    private readonly PhoneControlService _input;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private readonly object _gate = new();
    private Task? _closing;
    private DesktopPhoneFrame? _frame;
    private DesktopPhoneFrame? _pressed;
    private float _x, _y;
    private string _status = "手机已连接，等待首帧";
    private long _lastFrameAt;
    private double _fps;
    public long LastFrameAt => Volatile.Read(ref _lastFrameAt);
    public double FramesPerSecond => Volatile.Read(ref _fps);
    public DesktopPhoneFrame? Frame => Volatile.Read(ref _frame);
    public string Status => ReadDisplayState().Status;

    public (DesktopPhoneFrame? Frame, string Status, PhoneAudioState? AudioState, bool ControlReady, bool Ended) ReadDisplayState()
    {
        var frame = Frame;
        var control = _input.Snapshot;
        bool connected = Volatile.Read(ref _controlConnected);
        bool ended = Ended;
        var audio = Audio;
        string status = Volatile.Read(ref _status);
        if (frame is not null && (connected && control.State == PhoneControlState.Faulted ||
            control.ReasonCode == "PHONE_CONTROL_INPUT_PERMISSION_DENIED")) { status = control.Message; }
        else if (status.Length == 0)
        {
            status = audio is { State: PhoneAudioState.Faulted or PhoneAudioState.Degraded }
                ? audio.Message : Volatile.Read(ref _playbackNotice);
        }
        return (frame, status, audio?.State, CanControl(control, connected, ended), ended);
    }

    private bool CanControl(PhoneControlSnapshot control, bool connected, bool ended) =>
        connected && !_stop.IsCancellationRequested && control.State == PhoneControlState.Ready &&
        control.ReasonCode != "PHONE_CONTROL_INPUT_PERMISSION_DENIED" && !ended;

    public bool ControlReady => CanControl(_input.Snapshot, Volatile.Read(ref _controlConnected), Ended);
    public CancellationToken Lifetime { get; }
    public bool Ended => _worker.IsCompleted;

    public DesktopPhoneSession(IAndroidConnectionService phone, IAndroidVideoSessionFactory video, IAndroidControlSessionFactory controls,
        IAndroidConnectionLogSink log, string key, AndroidVideoOptions options, Func<IGpuVideoFramePresenter> createPresenter, VideoDecoderPreference decoder,
        IPhoneAudioService? audio = null, Func<string, CancellationToken, ValueTask>? resume = null)
    {
        _log = log;
        Lifetime = _stop.Token;
        _audio = audio;
        _resume = resume;
        _phone = phone;
        _key = key;
        _input = new PhoneControlService(controls, log, desktopKeyboard: true);
        _phone.StateChanged += OnConnectionChanged;
        _worker = Task.Run(() => RunAsync(video, options, createPresenter, decoder));
    }

    private void OnConnectionChanged(object? sender, AndroidConnectionChangedEventArgs args)
    {
        if (!args.Snapshot.IsReady || args.Snapshot.SelectedDevice?.DeviceKey != _key)
        { lock (_gate) { if (_closing is null) { _stop.Cancel(); } } }
    }

    public void SubmitTouch(PhoneInputCommandKind kind, DesktopPhoneFrame? displayed, float x, float y, float scrollDelta = 0)
    {
        lock (_gate)
        {
            if (kind == PhoneInputCommandKind.PointerCancel) { ReleasePointer(); return; }
            if (_stop.IsCancellationRequested || !ControlReady || displayed == null || displayed != Frame) { ReleasePointer(); return; }
            if (kind == PhoneInputCommandKind.Scroll)
            {
                if (_pressed == null && _phone.Snapshot.SelectedDevice is { IsHarmony: false } device && device.DeviceKey == _key)
                {
                    _input.QueueFromSteamVr(kind, x, y, displayed.SourceWidth, displayed.SourceHeight, scrollDelta);
                }
                return;
            }
            if (kind == PhoneInputCommandKind.PointerDown && _pressed == null) { _pressed = displayed; }
            else if (_pressed != displayed || kind == PhoneInputCommandKind.PointerDown) { return; }
            _x = x;
            _y = y;
            _input.QueueFromSteamVr(kind, x, y, displayed.SourceWidth, displayed.SourceHeight);
            if (kind == PhoneInputCommandKind.PointerUp) { _pressed = null; }
        }
    }

    public ValueTask SendKeyboardAsync(DesktopKeyboardInput input)
    {
        lock (_gate)
        {
            if (_closing != null || _stop.IsCancellationRequested || !ControlReady || Frame == null ||
                _phone.Snapshot.SelectedDevice?.DeviceKey != _key || input.Focus.IsCancellationRequested)
            { return ValueTask.CompletedTask; }
            return _input.SendKeyboardAsync(input, _stop.Token);
        }
    }

    private async Task StartPlaybackAsync(CancellationToken token)
    {
        if (_audio == null) { return; }
        if (_resume != null)
        {
            try { await _resume(_key, token).ConfigureAwait(false); }
            catch (Exception) when (!token.IsCancellationRequested)
            { Volatile.Write(ref _playbackNotice, "请在手机上继续播放"); }
        }
        try { await _audio.StartAsync(_key, token).ConfigureAwait(false); }
        catch (Exception) when (!token.IsCancellationRequested)
        { Volatile.Write(ref _playbackNotice, "手机音频未能启动"); }
    }

    private async Task ConnectControlAsync(CancellationToken token)
    {
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (!_phone.Snapshot.IsReady || _phone.Snapshot.SelectedDevice?.DeviceKey != _key) { return; }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                await _input.StartAsync(_key, deadline.Token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (_phone.Snapshot.SelectedDevice?.DeviceKey != _key) { return; }
                Volatile.Write(ref _controlConnected, true);
                Volatile.Write(ref _status, string.Empty);
                if (attempt > 1) { _log.TryWrite(new(DateTimeOffset.UtcNow, "desktop_control", "DESKTOP_CONTROL_RECOVERED", $"控制通道已恢复（{attempt}/3）")); }
                return;
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                Exception cause = error.InnerException ?? error;
                bool transient = error is OperationCanceledException && deadline.IsCancellationRequested ||
                    cause is IOException || cause is AndroidConnectionException android &&
                    (android.ReasonCode.EndsWith("_TIMEOUT", StringComparison.Ordinal) ||
                     android.ReasonCode is "ANDROID_CONTROL_FORWARD_FAILED" or "ANDROID_CONTROL_CHANNEL_ABORTED");
                string reason = cause is AndroidConnectionException failure ? failure.ReasonCode : cause.GetType().Name;
                bool retry = transient && attempt < 3;
                string message = retry ? "已显示画面，正在重连控制通道" : "已显示画面，控制通道未就绪";
                _log.TryWrite(new(DateTimeOffset.UtcNow, "desktop_control", reason, $"{message}（{attempt}/3）"));
                Volatile.Write(ref _status, message);
                if (!retry) { return; }
            }
            await Task.Delay(TimeSpan.FromSeconds(attempt == 1 ? 1 : 3), token).ConfigureAwait(false);
        }
    }

    private void ReleasePointer()
    {
        if (_pressed is not { } old) { return; }
        _pressed = null;
        if (_input.Snapshot.State == PhoneControlState.Ready)
        { _input.QueueFromSteamVr(PhoneInputCommandKind.PointerCancel, _x, _y, old.SourceWidth, old.SourceHeight); }
    }

    private async Task RunAsync(IAndroidVideoSessionFactory video, AndroidVideoOptions options,
        Func<IGpuVideoFramePresenter> createPresenter, VideoDecoderPreference decoder)
    {
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        startup.CancelAfter(TimeSpan.FromSeconds(35));
        var token = startup.Token;
        Task playback = Task.CompletedTask;
        Task control = Task.CompletedTask;
        try
        {
            if (_phone.Snapshot.SelectedDevice?.DeviceKey != _key) { throw new IOException(); }
            options = await PhoneVideoOptionsFactory.ResolveForStartAsync(video, _key, options, token).ConfigureAwait(false);
            await using var session = await video.OpenAsync(_key, options, token).ConfigureAwait(false);
            await using var encoded = new LatestAndroidVideoFrameReader(session, token);
            await using var decoded = new LatestDecodedVideoFrameReader(encoded, packet =>
                VideoDecoderFactory.CreateMediaFoundationH264(packet.Width, packet.Height, options.MaximumFramesPerSecond,
                    packet.Configuration.Span, preference: decoder), token, onRecovery: session is HarmonyPhoneVideo ? null : error =>
                {
                    lock (_gate) { ReleasePointer(); Volatile.Write(ref _frame, null); }
                    _log.TryWrite(new(DateTimeOffset.UtcNow, "desktop_video", error.ReasonCode, "正在恢复桌面投屏"));
                    Volatile.Write(ref _status, "解码超时，正在等待关键帧");
                });
            using var presenter = createPresenter();
            try
            {
                bool first = true;
                long sampleAt = Environment.TickCount64;
                int count = 0;
                while (true)
                {
                    using var next = await decoded.ReadAsync(token).ConfigureAwait(false);
                    if (next == null) { throw new EndOfStreamException(); }
                    bool changed = Frame?.Generation != next.Generation;
                    if (changed)
                    {
                        lock (_gate) { ReleasePointer(); Volatile.Write(ref _frame, null); }
                    }
                    var output = presenter.Present(next.Frame);
                    long now = Environment.TickCount64;
                    Volatile.Write(ref _lastFrameAt, now);
                    count++;
                    if (now - sampleAt >= 1000)
                    {
                        Volatile.Write(ref _fps, count * 1000d / (now - sampleAt));
                        sampleAt = now;
                        count = 0;
                    }
                    if (changed)
                    {
                        if (decoded.IsRecoveryFrame(next.Generation)) { Volatile.Write(ref _status, string.Empty); }
                        decoded.ConfirmPresentation(next.Generation);
                        Volatile.Write(ref _frame, new(output.Width, output.Height, next.SourceWidth, next.SourceHeight, next.Generation));
                    }
                    if (first)
                    {
                        first = false;
                        startup.CancelAfter(Timeout.InfiniteTimeSpan);
                        playback = StartPlaybackAsync(token);
                        Volatile.Write(ref _status, "已显示画面，正在连接控制通道");
                        control = Task.Run(() => ConnectControlAsync(token), CancellationToken.None);
                    }
                }
            }
            finally
            {
                lock (_gate) { ReleasePointer(); Volatile.Write(ref _frame, null); }
                await startup.CancelAsync().ConfigureAwait(false);
                try { await control.ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                finally { await _input.StopAsync(CancellationToken.None).ConfigureAwait(false); }
            }
        }
        catch (MediaDecoderException) { Volatile.Write(ref _status, "已连接手机，视频解码失败，请检查画面设置"); }
        catch (GpuVideoPresenterException) { Volatile.Write(ref _status, "已收到视频，显卡未能显示画面"); }
        catch (AndroidConnectionException e) { Volatile.Write(ref _status, e.Message); }
        catch (OperationCanceledException) when (!_stop.IsCancellationRequested) { Volatile.Write(ref _status, "等待手机首帧超时，请重新打开"); }
        catch (Exception) { Volatile.Write(ref _status, "桌面投屏已中断，请检查手机连接后重新打开"); }
        finally
        {
            if (_stop.IsCancellationRequested) { Volatile.Write(ref _status, "手机连接已结束"); }
            await startup.CancelAsync().ConfigureAwait(false);
            try { await playback.ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                try { if (_audio != null) { await _audio.DisposeAsync().ConfigureAwait(false); } }
                finally { await _input.DisposeAsync().ConfigureAwait(false); }
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate) { return new(_closing ??= CloseAsync()); }
    }

    private async Task CloseAsync()
    {
        _phone.StateChanged -= OnConnectionChanged;
        await _stop.CancelAsync().ConfigureAwait(false);
        try { await _worker.ConfigureAwait(false); }
        finally { _stop.Dispose(); }
    }
}
