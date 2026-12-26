namespace VRPhoneScreenOverlay.SteamVR;

internal readonly record struct OpenVrPlayspaceInputSample(
    bool DashboardVisible,
    bool DragPressed,
    bool ResetPressed,
    bool IsValid)
{
    public OpenVrControllerHand? DragHand { get; init; }

    internal static OpenVrPlayspaceInputSample From(ControllerKeyFrame frame, bool dashboard) =>
        new(dashboard, frame.DragHand.HasValue, frame.Reset, frame.IsValid) { DragHand = frame.DragHand };
}
