namespace VRPhoneScreenOverlay.Presentation;

// The desktop and OpenVR renderers use the same 24-unit paths with round stroke ends.
public sealed class SettingsGlyph
{
    private readonly (float X1, float Y1, float X2, float Y2)[] _lines;
    private readonly (float X, float Y, float Radius)[] _rings;

    private SettingsGlyph((float X1, float Y1, float X2, float Y2)[] lines, (float X, float Y, float Radius)[] rings)
    {
        _lines = lines;
        _rings = rings;
    }

    public ReadOnlySpan<(float X1, float Y1, float X2, float Y2)> Lines => _lines;
    public ReadOnlySpan<(float X, float Y, float Radius)> Rings => _rings;

    public static SettingsGlyph Gear { get; } = new(
        [
            (10, 2, 14, 2), (14, 2, 15, 4.5f), (15, 4.5f, 17, 5.5f), (17, 5.5f, 19.5f, 5),
            (19.5f, 5, 21.5f, 8.5f), (21.5f, 8.5f, 20, 10.5f), (20, 10.5f, 20, 13.5f), (20, 13.5f, 21.5f, 15.5f),
            (21.5f, 15.5f, 19.5f, 19), (19.5f, 19, 17, 18.5f), (17, 18.5f, 15, 19.5f), (15, 19.5f, 14, 22),
            (14, 22, 10, 22), (10, 22, 9, 19.5f), (9, 19.5f, 7, 18.5f), (7, 18.5f, 4.5f, 19),
            (4.5f, 19, 2.5f, 15.5f), (2.5f, 15.5f, 4, 13.5f), (4, 13.5f, 4, 10.5f), (4, 10.5f, 2.5f, 8.5f),
            (2.5f, 8.5f, 4.5f, 5), (4.5f, 5, 7, 5.5f), (7, 5.5f, 9, 4.5f), (9, 4.5f, 10, 2),
        ], [(12, 12, 3.5f)]);

    public static SettingsGlyph Tune { get; } = new(
        [(3, 7, 7, 7), (12, 7, 21, 7), (3, 17, 12, 17), (17, 17, 21, 17)],
        [(9.5f, 7, 2.5f), (14.5f, 17, 2.5f)]);
}
