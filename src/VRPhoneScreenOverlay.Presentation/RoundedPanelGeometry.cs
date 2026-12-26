namespace VRPhoneScreenOverlay.Presentation;

public static class RoundedPanelGeometry
{
    public const float CornerRadiusRatio = 0.045f;

    public static bool Contains(float x, float y, float width, float height) =>
        float.IsFinite(x) && float.IsFinite(y) && x >= 0 && y >= 0 && x <= width && y <= height &&
        Distance(x, y, width, height, Math.Min(width, height) * CornerRadiusRatio) <= 0;

    public static void Apply(byte[] rgba, int width, int height, float radiusRatio = CornerRadiusRatio)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (rgba.Length < checked(width * height * 4)) { throw new ArgumentException("Insufficient panel pixels.", nameof(rgba)); }
        float radius = Math.Min(width, height) * radiusRatio;
        int corner = (int)MathF.Ceiling(radius) + 1;
        int rows = Math.Min(height, 2 * corner);
        int columns = Math.Min(width, 2 * corner);
        for (int row = 0; row < rows; row++)
        {
            int y = row < corner ? row : height - rows + row;
            for (int column = 0; column < columns; column++)
            {
                int x = column < corner ? column : width - columns + column;
                float coverage = Math.Clamp(0.5f - Distance(x + 0.5f, y + 0.5f, width, height, radius), 0, 1);
                int alpha = (y * width + x) * 4 + 3;
                rgba[alpha] = (byte)(rgba[alpha] * coverage);
            }
        }
    }

    private static float Distance(float x, float y, float width, float height, float radius)
    {
        float qx = MathF.Abs(x - width / 2) - (width / 2 - radius);
        float qy = MathF.Abs(y - height / 2) - (height / 2 - radius);
        return MathF.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - radius;
    }
}
