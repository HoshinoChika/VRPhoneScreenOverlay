namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrPhoneShellGeometry
{
    // Dimensions in screen short edges. The two side keys sit outside the metal band.
    private const float _border = 0.040f;
    private const float _metal = 0.012f;
    private const float _keyDepth = 0.012f;
    private const float _outerRadius = 0.138f;
    public const float CornerRadius = _outerRadius - _border;
    private const float ClassicBorder = 0.012f;
    private const float ClassicRadius = Presentation.RoundedPanelGeometry.CornerRadiusRatio;
    public static float Radius(bool classic) => classic ? ClassicRadius : CornerRadius;
    public const int TextureSize = 512;

    public static (float Width, float Aspect) OuterSize(float width, float aspect, bool classic = false)
    {
        float height = width / aspect;
        float shortEdge = Math.Min(width, height);
        if (classic)
        {
            float padding = 2 * shortEdge * ClassicBorder;
            return (width + padding, (width + padding) / (height + padding));
        }
        float outerWidth = width + 2 * shortEdge * (_border + (aspect <= 1 ? _keyDepth : 0));
        float outerHeight = height + 2 * shortEdge * (_border + (aspect > 1 ? _keyDepth : 0));
        return (outerWidth, outerWidth / outerHeight);
    }

    public static bool ContainsScreenPoint(float u, float v, float aspect, bool classic = false)
    {
        float radius = Math.Min(aspect, 1) * Radius(classic);
        return Distance((u - 0.5f) * aspect, v - 0.5f, aspect, 1, radius) <= Math.Min(aspect, 1) * 0.000001f;
    }

    public static byte[] Pixels(float aspect, bool classic = false)
    {
        if (classic) { return ClassicPixels(aspect); }
        byte[] pixels = new byte[TextureSize * TextureSize * 4];
        // Work in portrait coordinates, rotating the complete shell for landscape video.
        float length = aspect <= 1 ? 1 / aspect : aspect;
        float bodyWidth = 1 + 2 * _border;
        float bodyHeight = length + 2 * _border;
        float texelX = (bodyWidth + 2 * _keyDepth) / TextureSize;
        float texelY = bodyHeight / TextureSize;
        for (int row = 0; row < TextureSize; row++)
        {
            float y = (row + 0.5f) * texelY - bodyHeight / 2;
            float along = (row + 0.5f) / TextureSize;
            for (int col = 0; col < TextureSize; col++)
            {
                float x = (col + 0.5f) * texelX - bodyWidth / 2 - _keyDepth;
                if (Math.Abs(x) < 0.5f - CornerRadius && Math.Abs(y) < length / 2 - CornerRadius) { continue; }

                float inner = Distance(x, y, 1, length, CornerRadius);
                float aa = Math.Abs(x) - 0.5f > Math.Abs(y) - length / 2 ? texelX : texelY;
                if (inner <= -aa / 2) { continue; }
                float edge = Distance(x, y, bodyWidth, bodyHeight, _outerRadius);
                float key = float.MaxValue;
                if (x >= bodyWidth / 2 - texelX)
                {
                    key = Distance(x - bodyWidth / 2, y + bodyHeight * 0.30f, _keyDepth * 2, bodyHeight * 0.052f, 0.009f);
                    key = Math.Min(key, Distance(x - bodyWidth / 2, y + bodyHeight * 0.188f, _keyDepth * 2, bodyHeight * 0.096f, 0.009f));
                }
                float coverage = Math.Clamp(0.5f - Math.Min(edge, key) / aa, 0, 1) *
                    Math.Clamp(0.5f + inner / aa, 0, 1);
                if (coverage == 0) { continue; }

                float diagonal = (col + 0.5f) / TextureSize + along * 0.72f;
                float reflection = Math.Max(0, 1 - Math.Abs(diagonal - 0.17f) * 6) +
                    Math.Max(0, 1 - Math.Abs(diagonal - 0.86f) * 9) +
                    Math.Max(0, 1 - Math.Abs(diagonal - 1.58f) * 7);
                float light;
                if (edge > 0)
                {
                    light = 0.20f + 0.46f * Math.Clamp(-key / _keyDepth, 0, 1);
                }
                else
                {
                    float bevel = Math.Clamp(1 - Math.Abs(-edge - _metal * 0.38f) / (_metal * 0.70f), 0, 1);
                    float band = Math.Clamp(0.5f + (edge + _metal) / aa, 0, 1);
                    float lip = Math.Max(0, 1 - Math.Abs(inner - 0.003f) / 0.003f);
                    light = (0.14f + 0.53f * bevel) * (0.60f + reflection * 0.80f) * band + 0.075f * lip;
                }
                int offset = (aspect <= 1 ? row * TextureSize + col : (TextureSize - 1 - col) * TextureSize + row) * 4;
                pixels[offset] = (byte)(6 + 187 * light);
                pixels[offset + 1] = (byte)(11 + 211 * light);
                pixels[offset + 2] = (byte)(21 + 235 * light);
                pixels[offset + 3] = (byte)(coverage * 255);
            }
        }
        return pixels;
    }

    private static byte[] ClassicPixels(float aspect)
    {
        byte[] pixels = new byte[TextureSize * TextureSize * 4];
        float shortEdge = Math.Min(aspect, 1);
        float padding = shortEdge * ClassicBorder;
        float width = aspect + 2 * padding;
        float height = 1 + 2 * padding;
        float radius = shortEdge * (ClassicRadius + ClassicBorder);
        float antialias = Math.Max(width, height) / TextureSize;
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float distance = Distance(((x + 0.5f) / TextureSize - 0.5f) * width,
                    ((y + 0.5f) / TextureSize - 0.5f) * height, width, height, radius);
                float coverage = Math.Clamp(0.5f - distance / antialias, 0, 1);
                float inner = Distance(((x + 0.5f) / TextureSize - 0.5f) * width,
                    ((y + 0.5f) / TextureSize - 0.5f) * height, aspect, 1, shortEdge * ClassicRadius);
                coverage *= Math.Clamp(0.5f + inner / antialias, 0, 1);
                float rim = Math.Clamp(1 - Math.Max(0, -distance) / (shortEdge * 0.007f), 0, 1);
                int offset = (y * TextureSize + x) * 4;
                float diagonal = (x + y * 0.72f) / TextureSize;
                float reflection = Math.Max(0, 1 - MathF.Abs(diagonal - 0.17f) * 6) +
                    Math.Max(0, 1 - MathF.Abs(diagonal - 0.86f) * 9) +
                    Math.Max(0, 1 - MathF.Abs(diagonal - 1.58f) * 7);
                float metal = rim * (0.56f + reflection * 0.44f);
                pixels[offset] = (byte)(16 + 178 * metal);
                pixels[offset + 1] = (byte)(23 + 193 * metal);
                pixels[offset + 2] = (byte)(39 + 208 * metal);
                pixels[offset + 3] = (byte)(coverage * 255);
            }
        }
        return pixels;
    }

    private static float Distance(float x, float y, float width, float height, float radius)
    {
        float qx = MathF.Abs(x) - (width / 2 - radius);
        float qy = MathF.Abs(y) - (height / 2 - radius);
        return MathF.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) +
            Math.Min(Math.Max(qx, qy), 0) - radius;
    }
}
