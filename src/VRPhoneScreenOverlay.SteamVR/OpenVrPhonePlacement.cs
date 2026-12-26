using System.Numerics;
using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrPhonePlacement
{
    // Local +Z faces the viewer. Choose a level frame once, then transport it
    // with the normal so automatic pitch/yaw never adds a twist about local Z.
    public static HmdMatrix34_t FaceViewer(HmdMatrix34_t phone, HmdMatrix34_t head, bool initial = false)
    {
        Vector3 normal = new(head.m3 - phone.m3, head.m7 - phone.m7, head.m11 - phone.m11);
        float distanceSquared = normal.LengthSquared();
        if (!float.IsFinite(distanceSquared) || distanceSquared < 0.02f * 0.02f) { return phone; }
        normal /= MathF.Sqrt(distanceSquared);
        Vector3 right;
        if (initial)
        {
            right = Vector3.Cross(Vector3.UnitY, normal);
            if (right.LengthSquared() < 0.0025f) { right = Vector3.UnitX; }
        }
        else
        {
            Vector3 previous = new(phone.m2, phone.m6, phone.m10);
            if (previous == normal) { return phone; }
            right = new Vector3(phone.m0, phone.m4, phone.m8);
            Vector3 bisector = previous + normal;
            if (bisector.LengthSquared() < 0.000001f)
            {
                // Crossing the center can reverse the normal in one sample.
                // Turn about the previous up axis, then correct the small residual.
                right = -right;
                bisector = normal - previous;
            }
            // On tangent vectors this reflection equals the shortest rotation
            // carrying the previous normal to the new one.
            right -= bisector * (2 * Vector3.Dot(right, bisector) / bisector.LengthSquared());
        }
        right = Vector3.Normalize(right - normal * Vector3.Dot(right, normal));
        Vector3 up = Vector3.Cross(normal, right);
        phone.m0 = right.X; phone.m4 = right.Y; phone.m8 = right.Z;
        phone.m1 = up.X; phone.m5 = up.Y; phone.m9 = up.Z;
        phone.m2 = normal.X; phone.m6 = normal.Y; phone.m10 = normal.Z;
        return phone;
    }

    // Both poses are rigid: the right and normal axes also determine the up axis.
    public static bool SamePose(HmdMatrix34_t a, HmdMatrix34_t b) =>
        a.m3 == b.m3 && a.m7 == b.m7 && a.m11 == b.m11 &&
        a.m0 == b.m0 && a.m4 == b.m4 && a.m8 == b.m8 &&
        a.m2 == b.m2 && a.m6 == b.m6 && a.m10 == b.m10;

    public static bool TurnedOver(HmdMatrix34_t a, HmdMatrix34_t b) =>
        a.m2 * b.m2 + a.m6 * b.m6 + a.m10 * b.m10 < 0 ||
        a.m0 * b.m0 + a.m4 * b.m4 + a.m8 * b.m8 < 0;

    public static HmdMatrix34_t InFrontOf(HmdMatrix34_t head, float distance)
    {
        HmdMatrix34_t relative = OpenVrTransformMath.Identity();
        relative.m11 = -distance;
        return OpenVrTransformMath.Multiply(head, relative);
    }
}
