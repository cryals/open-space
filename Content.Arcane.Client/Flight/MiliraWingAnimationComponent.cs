using Content.Arcane.Shared.Flight;

namespace Content.Arcane.Client.Flight;

/// <summary>
/// Remembers the wing pose last applied to this body so its initial appearance can be shown immediately.
/// </summary>
[RegisterComponent]
public sealed partial class MiliraWingAnimationComponent : Component
{
    public MiliraWingPose Pose;
    public bool Open => Pose != MiliraWingPose.Folded;
    public int FlightFrame;
    public string? Transition;
    public float Elapsed;
}
