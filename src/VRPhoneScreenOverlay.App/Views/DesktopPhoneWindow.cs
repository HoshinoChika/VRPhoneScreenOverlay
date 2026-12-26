using VRPhoneScreenOverlay.Contracts;
using VRPhoneScreenOverlay.Session;

namespace VRPhoneScreenOverlay.App.Views;

internal sealed partial class DesktopPhoneWindow : Form
{
    private DesktopPhoneSession? _session;
    private DesktopPhoneFrame? _displayed;
    private Task? _stopping;
    private CancellationTokenSource? _focus;
    private long _keyboardErrorUntil;
    private PhoneAudioState? _audioState;
    private bool _displayedControlReady;
    private bool _dragging;
    private bool _allowClose;

    public DesktopPhoneWindow()
    {
        InitializeComponent();
        keyboard.Committed += text =>
        {
            if (_focus is { } focus) { _ = DeliverAsync(new DesktopKeyboardInput(text, focus.Token)); }
        };
        keyboard.Edit += key =>
        {
            if (_focus is { } focus) { _ = DeliverAsync(new DesktopKeyboardInput(key, focus.Token)); }
        };
        refresh.Tick += (_, _) => RefreshDisplay();
        status.TextChanged += (_, _) => FitNotice();
        status.FontChanged += (_, _) => FitNotice();
        ClientSizeChanged += (_, _) => FitNotice();
        FitNotice();
        viewport.Resize += (_, _) => { EndDrag(); FitSurface(); };
        surface.MouseWheel += OnPhoneWheel;
        viewport.MouseWheel += OnPhoneWheel;
        keyboard.MouseWheel += OnPhoneWheel;
        MouseWheel += OnPhoneWheel;
        surface.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _session?.ControlReady != true || _displayed == null) { return; }
            keyboard.FlushCommitted();
            keyboard.Location = new Point(surface.Left + e.X, surface.Top + e.Y);
            keyboard.Visible = true;
            keyboard.SendToBack();
            keyboard.Focus();
            _focus ??= CancellationTokenSource.CreateLinkedTokenSource(_session.Lifetime);
            _dragging = true;
            surface.Capture = true;
            Send(PhoneInputCommandKind.PointerDown, e.Location);
        };
        surface.MouseMove += (_, e) =>
        {
            if (!_dragging) { return; }
            if (surface.ClientRectangle.Contains(e.Location)) { Send(PhoneInputCommandKind.PointerMove, e.Location); }
            else { EndDrag(); }
        };
        surface.MouseUp += (_, e) =>
        {
            if (!_dragging || e.Button != MouseButtons.Left) { return; }
            if (surface.ClientRectangle.Contains(e.Location)) { Send(PhoneInputCommandKind.PointerUp, e.Location); }
            EndDrag();
        };
        surface.MouseCaptureChanged += (_, _) => { if (!surface.Capture) { EndDrag(); } };
        Deactivate += (_, _) => { EndKeyboard(); EndDrag(); };
    }

    private async Task DeliverAsync(DesktopKeyboardInput input)
    {
        try
        {
            if (_session != null) { await _session.SendKeyboardAsync(input); }
        }
        catch (Exception)
        {
            if (!input.Focus.IsCancellationRequested) { _keyboardErrorUntil = Environment.TickCount64 + 3500; }
        }
    }

    private void EndKeyboard()
    {
        var focus = _focus;
        _focus = null;
        focus?.Cancel();
        focus?.Dispose();
        keyboard.Visible = false;
        keyboard.ResetInput();
    }

    internal double FramesPerSecond => _session?.FramesPerSecond ?? 0;
    internal long LastFrameAt => _session?.LastFrameAt ?? 0;
    internal PhoneAudioSnapshot? Audio => _session?.Audio;
    internal DesktopPhoneFrame? DisplayedFrame => _displayed;
    internal bool ControlReady => _displayedControlReady;
    internal event EventHandler? DisplayStateChanged;
    internal bool Ended => _session?.Ended == true;
    internal void Begin(Func<nint, DesktopPhoneSession> start)
    {
        Show();
        _session = start(surface.Handle);
        refresh.Start();
        Activate();
    }

    internal static Rectangle Fit(Size area, int width, int height)
    {
        if (area.Width < 1 || area.Height < 1 || width < 1 || height < 1) { return Rectangle.Empty; }
        double scale = Math.Min((double)area.Width / width, (double)area.Height / height);
        int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
        return new((area.Width - w) / 2, (area.Height - h) / 2, w, h);
    }

    private void FitNotice()
    {
        if (status.Text.Length == 0 || ClientSize.Width == 0) { return; }
        int height = status.GetPreferredSize(new Size(ClientSize.Width, 0)).Height;
        status.Height = Math.Max(LogicalToDeviceUnits(42), height + LogicalToDeviceUnits(12));
    }

    private void FitSurface()
    {
        surface.Bounds = _displayed is { } frame ? Fit(viewport.ClientSize, frame.Width, frame.Height) : viewport.ClientRectangle;
    }

    private void RefreshDisplay()
    {
        if (_session == null) { return; }
        var display = _session.ReadDisplayState();
        var frame = display.Frame;
        bool changed = frame != _displayed;
        if (changed) { EndDrag(); _displayed = frame; FitSurface(); }
        string notice = display.Status;
        if (notice.Length == 0 && Environment.TickCount64 < _keyboardErrorUntil) { notice = "本次键盘输入未送达，请重试"; }
        bool statusChanged = status.Text != notice || _audioState != display.AudioState || _displayedControlReady != display.ControlReady;
        _audioState = display.AudioState;
        _displayedControlReady = display.ControlReady;
        status.Text = notice;
        status.ForeColor = display.Ended ? UiPalette.Danger :
            frame is null ? UiPalette.Info : UiPalette.Warning;
        status.BackColor = display.Ended ? UiPalette.DangerSurface :
            frame is null ? UiPalette.SurfaceRaised : UiPalette.WarningSurface;
        status.Visible = notice.Length > 0;
        if (!display.ControlReady && _focus != null) { EndKeyboard(); }
        if (display.Ended) { EndDrag(); surface.Hide(); refresh.Stop(); }
        if (changed || statusChanged || display.Ended) { DisplayStateChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void OnPhoneWheel(object? sender, MouseEventArgs e)
    {
        if (sender is not Control source || _dragging || e.Delta == 0) { return; }
        Point point = surface.PointToClient(source.PointToScreen(e.Location));
        if (!surface.ClientRectangle.Contains(point)) { return; }
        if (e is HandledMouseEventArgs wheel) { wheel.Handled = true; }
        keyboard.FlushCommitted();
        Send(PhoneInputCommandKind.Scroll, point, (float)e.Delta / SystemInformation.MouseWheelScrollDelta);
    }

    private void Send(PhoneInputCommandKind kind, Point point, float scrollDelta = 0)
    {
        float x = Math.Clamp((float)point.X / Math.Max(1, surface.ClientSize.Width - 1), 0, 1);
        float y = Math.Clamp((float)point.Y / Math.Max(1, surface.ClientSize.Height - 1), 0, 1);
        _session?.SubmitTouch(kind, _displayed, x, y, scrollDelta);
    }

    private void EndDrag()
    {
        if (!_dragging) { return; }
        _dragging = false;
        _session?.SubmitTouch(PhoneInputCommandKind.PointerCancel, _displayed, 0, 0);
        surface.Capture = false;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            // Defer Close() until this FormClosing event returns, even for an already-ended session.
            if (_stopping == null) { BeginInvoke(new Action(CloseFromWindow)); }
        }
        base.OnFormClosing(e);
    }

    private async void CloseFromWindow()
    {
        try { await StopAndCloseAsync(); }
        catch (Exception) { /* The worker attempted cleanup and the window closed in finally. */ }
    }

    internal Task StopAndCloseAsync() => _stopping ??= StopCoreAsync();

    private async Task StopCoreAsync()
    {
        EndDrag();
        EndKeyboard();
        refresh.Stop();
        status.Visible = true;
        status.ForeColor = UiPalette.Info;
        status.BackColor = UiPalette.SurfaceRaised;
        status.Text = "正在关闭桌面投屏";
        try { if (_session != null) { await _session.DisposeAsync(); } }
        finally { _allowClose = true; Close(); }
    }
}
