namespace VRPhoneScreenOverlay.Contracts;

public enum DesktopEditKey { Backspace, Delete, Enter, Left, Right, Up, Down, Home, End }

// ToString never includes phone text, including when a containing command is formatted.
public sealed class DesktopKeyboardInput
{
    public string? Text { get; }
    public DesktopEditKey? Key { get; }
    public CancellationToken Focus { get; }
    public DesktopKeyboardInput(string text, CancellationToken focus)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (text.Length > 1024 || text.Any(char.IsControl)) { throw new ArgumentException("Invalid committed text.", nameof(text)); }
        Text = text;
        Focus = focus;
    }
    public DesktopKeyboardInput(DesktopEditKey key, CancellationToken focus) { Key = key; Focus = focus; }
    public override string ToString() => "DesktopKeyboardInput";
}
