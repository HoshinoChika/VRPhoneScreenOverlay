using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.App.Views;

// The native edit control owns IME composition and its candidate window. The
// phone receives only committed text, including complete UTF-16 surrogate pairs.
internal sealed class DesktopImeBox : TextBox
{
    private const int StartComposition = 0x010D;
    private const int EndComposition = 0x010E;
    private const int KeyDownMessage = 0x0100;
    private const int GetImeStatus = 0x00D9;
    private const int SetImeStatus = 0x00D8;
    private const int CompositionString = 1;
    private const int GetResultAtOnce = 1;

    private bool _composing;
    private bool _flushPosted;
    private int _generation;
    internal event Action<string>? Committed;
    internal event Action<DesktopEditKey>? Edit;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Ask the standard Windows edit control to insert GCS_RESULTSTR as one string.
        var read = Message.Create(Handle, GetImeStatus, CompositionString, 0);
        base.WndProc(ref read);
        var write = Message.Create(Handle, SetImeStatus, CompositionString, read.Result | GetResultAtOnce);
        base.WndProc(ref write);
    }

    internal void ResetInput()
    {
        // Invalidate delayed IME messages addressed to the old focused HWND.
        if (IsHandleCreated) { RecreateHandle(); }
        _generation++;
        _flushPosted = false;
        _composing = false;
        Clear();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == KeyDownMessage && TrySendEdit((Keys)(int)message.WParam | ModifierKeys)) { return; }
        if (message.Msg == StartComposition)
        {
            FlushCommitted();
            _composing = true;
        }
        base.WndProc(ref message);
        if (message.Msg == EndComposition)
        {
            _composing = false;
            FlushCommitted();
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        // Plain WM_CHAR, including post-composition fragments, can arrive one
        // UTF-16 code unit at a time. Drain one bounded edit buffer per UI turn.
        if (_composing || !IsHandleCreated || TextLength == 0) { return; }
        // Leave room for both halves of a surrogate pair before the native edit limit.
        if (TextLength >= MaxLength - 2) { FlushCommitted(); return; }
        if (_flushPosted) { return; }
        _flushPosted = true;
        int generation = _generation;
        BeginInvoke(() =>
        {
            if (generation != _generation) { return; }
            _flushPosted = false;
            FlushCommitted();
        });
    }

    internal void FlushCommitted()
    {
        if (_composing || TextLength == 0) { return; }
        string value = Text;
        if (char.IsHighSurrogate(value[^1])) { return; }
        Clear();
        if (!value.Any(char.IsControl)) { Committed?.Invoke(value); }
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        => TrySendEdit(keyData) || base.ProcessCmdKey(ref message, keyData);

    private bool TrySendEdit(Keys keyData)
    {
        DesktopEditKey? key = keyData switch
        {
            Keys.Back => DesktopEditKey.Backspace,
            Keys.Delete => DesktopEditKey.Delete,
            Keys.Enter => DesktopEditKey.Enter,
            Keys.Left => DesktopEditKey.Left,
            Keys.Right => DesktopEditKey.Right,
            Keys.Up => DesktopEditKey.Up,
            Keys.Down => DesktopEditKey.Down,
            Keys.Home => DesktopEditKey.Home,
            Keys.End => DesktopEditKey.End,
            _ => null,
        };
        if (_composing || key == null) { return false; }
        FlushCommitted();
        Edit?.Invoke(key.Value);
        return true;
    }
}
