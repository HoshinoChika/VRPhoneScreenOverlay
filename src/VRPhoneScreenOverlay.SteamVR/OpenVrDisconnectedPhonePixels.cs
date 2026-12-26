using VRPhoneScreenOverlay.Presentation;

namespace VRPhoneScreenOverlay.SteamVR;

public enum OpenVrPhonePlaceholderState { Disconnected, Connecting, Failed }

internal static class OpenVrDisconnectedPhonePixels
{
    public const int Size = 360;

    public static byte[] Create(OpenVrPhonePlaceholderState state = OpenVrPhonePlaceholderState.Disconnected, bool classic = false)
    {
        byte[] pixels = new byte[Size * Size * 4];
        OpenVrUiCanvas.Card(pixels, 0, 0, Size, Size, UiTheme.Surface, (int)MathF.Round(Size * OpenVrPhoneShellGeometry.Radius(classic)));
        uint color = state switch
        {
            OpenVrPhonePlaceholderState.Failed => UiTheme.Danger,
            OpenVrPhonePlaceholderState.Connecting => UiTheme.Warning,
            _ => UiTheme.Focus,
        };
        OpenVrUiCanvas.Rounded(pixels, 161, 68, 38, 60, 8, color);
        OpenVrUiCanvas.Rounded(pixels, 165, 72, 30, 52, 5, UiTheme.Surface);
        OpenVrUiCanvas.Rounded(pixels, 174, 116, 12, 4, 2, color);
        using Stream labels = typeof(OpenVrDisconnectedPhonePixels).Assembly.GetManifestResourceStream(
            "VRPhoneScreenOverlay.SteamVR.Phone" + state) ?? throw new InvalidOperationException("Phone placeholder label missing.");
        byte[] alpha = new byte[Size * 128];
        labels.ReadExactly(alpha);
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                OpenVrUiCanvas.Pixel(pixels, x, 124 + y,
                    y < 64 ? UiTheme.TextPrimary : UiTheme.TextSecondary, alpha[y * Size + x] / 255f);
            }
        }
        RoundedPanelGeometry.Apply(pixels, Size, Size, OpenVrPhoneShellGeometry.Radius(classic));
        return pixels;
    }
}
