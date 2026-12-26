using Valve.VR;

namespace VRPhoneScreenOverlay.SteamVR;

internal sealed class OpenVrManualPhoneRoll
{
    private HmdMatrix34_t? _previousHand;
    private HmdMatrix34_t? _upright;
    private float _roll;
    private float _pendingTwist;

    public void BeginGrab(HmdMatrix34_t hand) => _previousHand = hand;
    public void EndGrab()
    {
        _previousHand = null;
        _pendingTwist = 0;
    }

    public void UpdateGrab(HmdMatrix34_t hand, HmdMatrix34_t screen, float elapsedSeconds)
    {
        if (_previousHand is not { } previous) { return; }
        _previousHand = hand;
        if (!OpenVrPhonePlacement.SamePose(previous, hand))
        {
            _pendingTwist += WristTwist(previous, hand, screen);
        }
        float step = _pendingTwist * OpenVrTransformMath.GrabBlend(elapsedSeconds);
        _pendingTwist -= step;
        _roll = MathF.IEEERemainder(_roll + step, MathF.Tau);
    }

    private static float WristTwist(HmdMatrix34_t previous, HmdMatrix34_t hand, HmdMatrix34_t screen)
    {
        HmdMatrix34_t delta = OpenVrTransformMath.Multiply(hand, OpenVrTransformMath.InverseRigid(previous));
        HmdMatrix34_t local = OpenVrTransformMath.Multiply(OpenVrTransformMath.InverseRigid(screen),
            OpenVrTransformMath.Multiply(delta, screen));
        // Extract just the twist around screen-local +Z. A pure half-turn
        // around an in-plane axis has no defined twist.
        float sine = local.m4 - local.m1;
        float cosine = local.m0 + local.m5;
        return sine * sine + cosine * cosine > 0.000001f ? MathF.Atan2(sine, cosine) : 0f;
    }

    public HmdMatrix34_t FaceViewer(HmdMatrix34_t position, HmdMatrix34_t head)
    {
        // Transport the facing frame separately from the user-set angle.
        HmdMatrix34_t basis = _upright ?? position;
        basis.m3 = position.m3; basis.m7 = position.m7; basis.m11 = position.m11;
        basis = OpenVrPhonePlacement.FaceViewer(basis, head, initial: _upright is null);
        _upright = basis;
        if (_roll == 0) { return basis; }
        (float sine, float cosine) = MathF.SinCos(_roll);
        HmdMatrix34_t twist = OpenVrTransformMath.Identity();
        twist.m0 = cosine; twist.m1 = -sine;
        twist.m4 = sine; twist.m5 = cosine;
        return OpenVrTransformMath.Multiply(basis, twist);
    }
}
