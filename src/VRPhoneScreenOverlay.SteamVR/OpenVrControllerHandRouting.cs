using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrControllerHandRouting
{
    public static ETrackedControllerRole TrackedRole(OpenVrControllerHand hand) => hand switch
    {
        OpenVrControllerHand.Left => ETrackedControllerRole.LeftHand,
        _ => ETrackedControllerRole.RightHand,
    };
}
