namespace VRPhoneScreenOverlay.Contracts;

public enum ControllerShortcut
{
    None, Back, Home, Recents, ControlPanel, Screenshot, Recall, SpaceDrag, ResetSpace,
}

public readonly record struct ControllerKeyBinding(ControllerShortcut Tap, ControllerShortcut Hold)
{
    public bool IsDrag => Tap == ControllerShortcut.SpaceDrag;
    public ControllerKeyBinding Normalize()
    {
        if (IsDrag || Hold == ControllerShortcut.SpaceDrag) { return new(ControllerShortcut.SpaceDrag, ControllerShortcut.None); }
        return new(Enum.IsDefined(Tap) ? Tap : ControllerShortcut.None, Enum.IsDefined(Hold) ? Hold : ControllerShortcut.None);
    }
}

public sealed record ControllerKeyMap(ControllerKeyBinding LeftPrimary, ControllerKeyBinding LeftSecondary,
    ControllerKeyBinding LeftStick, ControllerKeyBinding RightPrimary, ControllerKeyBinding RightSecondary,
    ControllerKeyBinding RightStick)
{
    public ControllerKeyBinding? LeftTrackpad { get; init; }
    public ControllerKeyBinding? RightTrackpad { get; init; }

    public static bool UsesTrackpadButtons(string? controllerType) =>
        controllerType is "vive_controller" or "pico_controller_ice";

    public const int KeyCount = 6;
    public static ControllerKeyMap Default { get; } = new(
        new(ControllerShortcut.ResetSpace, ControllerShortcut.None), new(ControllerShortcut.SpaceDrag, ControllerShortcut.None),
        default, new(ControllerShortcut.Recents, ControllerShortcut.ControlPanel),
        new(ControllerShortcut.Back, ControllerShortcut.Home), new(ControllerShortcut.Screenshot, ControllerShortcut.Recall));

    public ControllerKeyBinding Get(int index) => index switch
    {
        0 => LeftPrimary,
        1 => LeftSecondary,
        2 => LeftStick,
        3 => RightPrimary,
        4 => RightSecondary,
        5 => RightStick,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    public ControllerKeyBinding Get(int index, bool trackpad)
    {
        ControllerKeyBinding key = Get(index);
        if (!trackpad) { return key; }
        // Older settings only have the six shared keys. Keep customized primary
        // bindings intact and give factory layouts reachable alternatives.
        return index switch
        {
            0 => LeftTrackpad ?? (key == Default.LeftPrimary ? key with { Hold = ControllerShortcut.Screenshot } : key),
            3 => RightTrackpad ?? (key == Default.RightPrimary ? key with { Hold = ControllerShortcut.Recall } : key),
            _ => key,
        };
    }

    public ControllerKeyMap WithKey(int index, ControllerKeyBinding value, bool trackpad) =>
        (trackpad, index) switch
        {
            (true, 0) => this with { LeftTrackpad = value.Normalize() },
            (true, 3) => this with { RightTrackpad = value.Normalize() },
            _ => WithKey(index, value),
        };

    public ControllerKeyMap WithKey(int index, ControllerKeyBinding value)
    {
        value = value.Normalize();
        return index switch
        {
            0 => this with { LeftPrimary = value },
            1 => this with { LeftSecondary = value },
            2 => this with { LeftStick = value },
            3 => this with { RightPrimary = value },
            4 => this with { RightSecondary = value },
            5 => this with { RightStick = value },
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };
    }

    public ControllerKeyMap Normalize() => new(LeftPrimary.Normalize(), LeftSecondary.Normalize(), LeftStick.Normalize(),
        RightPrimary.Normalize(), RightSecondary.Normalize(), RightStick.Normalize())
    { LeftTrackpad = LeftTrackpad?.Normalize(), RightTrackpad = RightTrackpad?.Normalize() };
}
