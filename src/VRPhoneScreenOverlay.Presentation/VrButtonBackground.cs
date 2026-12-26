namespace VRPhoneScreenOverlay.Presentation;

public static class VrButtonBackground
{
    public static (float Red, float Green, float Blue, byte Alpha) Pixel(int x, int y)
    {
        float qx = MathF.Abs(x - 31.5f) - 20, qy = MathF.Abs(y - 31.5f) - 20;
        float edge = MathF.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) +
            Math.Min(Math.Max(qx, qy), 0) - 12;
        float rim = Math.Clamp(2 + edge, 0, 1);
        float light = (126 - x - y) / 126f;
        return (15 + 14 * light + 57 * rim, 27 + 21 * light + 77 * rim, 49 + 27 * light + 90 * rim,
            (byte)(Math.Clamp(0.5f - edge, 0, 1) * 255));
    }
}
