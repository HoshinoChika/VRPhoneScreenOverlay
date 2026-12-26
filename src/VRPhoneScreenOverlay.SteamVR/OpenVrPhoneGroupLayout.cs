using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal enum OpenVrPhoneSurface { Phone, Dot, Menu, Keypad, TranslationButton, TranslationPanel, ClipboardButton, ClipboardPanel, ScreenshotButton }

// Components share a rigid group pose. Only the phone's dimensions depend on
// scale; the controls retain their physical sizes and follow its edge layout.
internal static class OpenVrPhoneGroupLayout
{
    public static HmdMatrix34_t SurfacePose(OpenVrPhoneSurface surface, HmdMatrix34_t root,
        float phoneWidth, float aspect, bool classic = false)
    {
        HmdMatrix34_t dot = OpenVrPhoneMenuLayout.DotTransform(root, phoneWidth, aspect, classic);
        return surface switch
        {
            OpenVrPhoneSurface.Dot => dot,
            OpenVrPhoneSurface.Menu => OpenVrPhoneMenuLayout.PanelTransform(dot),
            OpenVrPhoneSurface.TranslationPanel => TranslationPanelPose(dot),
            OpenVrPhoneSurface.ClipboardPanel => TranslationPanelPose(dot),
            OpenVrPhoneSurface.ScreenshotButton => TranslationButtonPose(TranslationButtonPose(TranslationButtonPose(dot))),
            OpenVrPhoneSurface.ClipboardButton => TranslationButtonPose(TranslationButtonPose(dot)),
            OpenVrPhoneSurface.TranslationButton => TranslationButtonPose(dot),
            OpenVrPhoneSurface.Keypad => OpenVrPhoneMenuLayout.KeypadTransform(root, phoneWidth, aspect, classic),
            _ => root,
        };
    }

    private static HmdMatrix34_t TranslationButtonPose(HmdMatrix34_t dot)
    {
        HmdMatrix34_t offset = OpenVrTransformMath.Identity();
        offset.m7 = -(OpenVrPhoneMenuLayout.DotWidth + OpenVrPhoneMenuLayout.ControlGap);
        return OpenVrTransformMath.Multiply(dot, offset);
    }

    private static HmdMatrix34_t TranslationPanelPose(HmdMatrix34_t dot)
    {
        HmdMatrix34_t offset = OpenVrTransformMath.Identity();
        offset.m3 = OpenVrPhoneMenuLayout.DotWidth / 2 + OpenVrPhoneMenuLayout.ControlGap + OpenVrTranslationChannel.WidthMeters / 2;
        offset.m7 = OpenVrPhoneMenuLayout.DotWidth / 2 - OpenVrTranslationChannel.WidthMeters / OpenVrTranslationChannel.Aspect / 2;
        return OpenVrTransformMath.Multiply(dot, offset);
    }

    public static HmdVector3_t Point(OpenVrPhoneSurface surface, HmdMatrix34_t root, float phoneWidth,
        float aspect, float u, float v, bool classic = false)
    {
        HmdMatrix34_t pose = SurfacePose(surface, root, phoneWidth, aspect, classic);
        (float width, float height) = surface switch
        {
            OpenVrPhoneSurface.ScreenshotButton => (OpenVrPhoneMenuLayout.DotWidth, OpenVrPhoneMenuLayout.DotWidth),
            OpenVrPhoneSurface.Dot => (OpenVrPhoneMenuLayout.DotWidth, OpenVrPhoneMenuLayout.DotWidth),
            OpenVrPhoneSurface.TranslationButton => (OpenVrPhoneMenuLayout.DotWidth, OpenVrPhoneMenuLayout.DotWidth),
            OpenVrPhoneSurface.ClipboardButton => (OpenVrPhoneMenuLayout.DotWidth, OpenVrPhoneMenuLayout.DotWidth),
            OpenVrPhoneSurface.ClipboardPanel => (OpenVrTranslationChannel.WidthMeters, OpenVrTranslationChannel.WidthMeters / OpenVrTranslationChannel.Aspect),
            OpenVrPhoneSurface.TranslationPanel => (OpenVrTranslationChannel.WidthMeters, OpenVrTranslationChannel.WidthMeters / OpenVrTranslationChannel.Aspect),
            OpenVrPhoneSurface.Menu => (OpenVrPhoneMenuLayout.PanelWidth, OpenVrPhoneMenuLayout.PanelWidth / OpenVrPhoneMenuLayout.PanelAspect),
            OpenVrPhoneSurface.Keypad => (OpenVrPhoneMenuLayout.KeypadWidth, OpenVrPhoneMenuLayout.KeypadWidth / OpenVrPhoneMenuLayout.KeypadAspect),
            _ => (phoneWidth, phoneWidth / aspect),
        };
        float x = (u - 0.5f) * width;
        float y = (v - 0.5f) * height;
        return new()
        {
            v0 = pose.m3 + pose.m0 * x + pose.m1 * y,
            v1 = pose.m7 + pose.m4 * x + pose.m5 * y,
            v2 = pose.m11 + pose.m8 * x + pose.m9 * y
        };
    }

    public static HmdMatrix34_t AnchorScale(OpenVrPhoneSurface surface, HmdMatrix34_t root,
        float before, float after, float aspect, float u, float v, bool classic = false)
    {
        HmdVector3_t oldPoint = Point(surface, root, before, aspect, u, v, classic);
        HmdVector3_t newPoint = Point(surface, root, after, aspect, u, v, classic);
        root.m3 += oldPoint.v0 - newPoint.v0;
        root.m7 += oldPoint.v1 - newPoint.v1;
        root.m11 += oldPoint.v2 - newPoint.v2;
        return root;
    }
}
