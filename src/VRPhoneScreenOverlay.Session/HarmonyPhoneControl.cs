using VRPhoneScreenOverlay.Android;
using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.Harmony;

namespace VRPhoneScreenOverlay.Session;

internal sealed class HarmonyPhoneControl : IAndroidControlSession
{
    private readonly HarmonyPhoneVideo _video;
    private readonly CancellationTokenSource _stop;
    private readonly Task _clipboard;
    private long? _pointer;
    private long _revision;
    private int _x, _y, _width, _height;
    private readonly Func<string, DesktopKeyboardInput, CancellationToken, Task> _sendKeyboard;
    public HarmonyPhoneControl(HarmonyPhoneVideo video, HarmonyTools tools, string target, IPhoneClipboardSink clipboard,
        Func<string, DesktopKeyboardInput, CancellationToken, Task> sendKeyboard, CancellationToken epoch)
    {
        _sendKeyboard = sendKeyboard;
        _video = video;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(epoch);
        _clipboard = ReadClipboardAsync(token => tools.RunAsync(["-t", target, "shell", "testhelper get-pastedata | base64"],
            token, outputLimit: 288 * 1024), clipboard, TimeSpan.FromSeconds(3), _stop.Token);
    }
    public string DeviceKey => _video.DeviceKey;
    internal static async Task ReadClipboardAsync(Func<CancellationToken, Task<string>> read,
        IPhoneClipboardSink sink, TimeSpan interval, CancellationToken token)
    {
        string? previous = null;
        try
        {
            using var timer = new PeriodicTimer(interval);
            do
            {
                string? value;
                try { value = DecodeClipboard(await read(token).ConfigureAwait(false)); }
                catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
                { value = null; }
                token.ThrowIfCancellationRequested();
                sink.SetConnection(value is not null);
                if (value is not null && value != previous) { sink.Receive(value); previous = value; }
            } while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { sink.SetConnection(false); }
    }

    internal static string? DecodeClipboard(string encoded)
    {
        string result;
        try { result = new System.Text.UTF8Encoding(false, true).GetString(Convert.FromBase64String(encoded)); }
        catch (Exception e) when (e is FormatException or System.Text.DecoderFallbackException) { return null; }
        const string marker = "Pasteboard text:";
        int index = result.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) { return null; }
        string value = result[(index + marker.Length)..];
        if (value.EndsWith("\r\n", StringComparison.Ordinal)) { value = value[..^2]; }
        else if (value.EndsWith('\n')) { value = value[..^1]; }
        return value.StartsWith(' ') ? value[1..] : value;
    }

    public async ValueTask<PhoneInputWriteResult> SendWithResultAsync(PhoneInputCommand command, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        if (command.Keyboard is { } input && command.Kind == PhoneInputCommandKind.DesktopKeyboard)
        {
            using var focus = CancellationTokenSource.CreateLinkedTokenSource(linked.Token, input.Focus);
            try
            {
                focus.Token.ThrowIfCancellationRequested();
                await _sendKeyboard(DeviceKey, input, focus.Token).ConfigureAwait(false);
                return new(true);
            }
            catch (OperationCanceledException) when (input.Focus.IsCancellationRequested)
            { return new(false, false, "DESKTOP_FOCUS_CHANGED"); }
            catch (IOException) { return new(false, false, "HARMONY_KEYBOARD_FAILED"); }
        }
        byte kind = command.Kind switch
        {
            PhoneInputCommandKind.PointerDown => 1,
            PhoneInputCommandKind.PointerMove => 2,
            PhoneInputCommandKind.PointerUp or PhoneInputCommandKind.PointerCancel => 3,
            PhoneInputCommandKind.Back => 4,
            PhoneInputCommandKind.Home => 5,
            _ => 0
        };
        if (kind == 0) { return new(false, false, "HARMONY_UNSUPPORTED"); }
        if (kind <= 3)
        {
            long revision = _video.GeometryRevision;
            if (_revision != revision) { _pointer = null; _revision = revision; }
            if (kind == 1 ? _pointer.HasValue : _pointer != command.PointerId) { return new(false, false, "HARMONY_SINGLE_TOUCH"); }
            if (!_video.MatchesDimensions(command.ScreenWidth, command.ScreenHeight))
            {
                if (!_pointer.HasValue) { return new(false, false, "HARMONY_GEOMETRY"); }
                kind = 3;
            }
            if (kind == 1) { _width = command.ScreenWidth; _height = command.ScreenHeight; }
            if (kind != 3 && (_width != command.ScreenWidth || _height != command.ScreenHeight)) { kind = 3; }
            if (kind != 3 || command.Kind == PhoneInputCommandKind.PointerUp && _width == command.ScreenWidth && _height == command.ScreenHeight)
            {
                if (_width < 1 || _height < 1) { return new(false, false, "HARMONY_GEOMETRY"); }
                _x = (int)Math.Round(Math.Clamp(command.NormalizedX, 0, 1) * (_width - 1));
                _y = (int)Math.Round(Math.Clamp(command.NormalizedY, 0, 1) * (_height - 1));
            }
        }
        if (!await _video.WriteControlAsync(kind, _x, _y, _width, _height, linked.Token).ConfigureAwait(false))
        { return new(false, false, "HARMONY_GEOMETRY"); }
        if (kind == 1) { _pointer = command.PointerId; }
        if (kind == 3) { _pointer = null; }
        return new(true, kind == 3);
    }
    public async ValueTask SendAsync(PhoneInputCommand command, CancellationToken cancellationToken) =>
        _ = await SendWithResultAsync(command, cancellationToken).ConfigureAwait(false);
    public void AbortPendingOperations() => _stop.Cancel();
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await _clipboard.ConfigureAwait(false);
        if (_pointer.HasValue)
        {
            try { await _video.WriteControlAsync(7, _x, _y, _width, _height, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        }
        _stop.Dispose();
    }
}
