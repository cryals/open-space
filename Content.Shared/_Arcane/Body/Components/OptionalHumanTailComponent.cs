using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

/// <summary>
/// Tracks the native optional tail of a human body separately from any grafts.
/// </summary>
[RegisterComponent]
public sealed partial class OptionalHumanTailComponent : Component
{
    internal static readonly ProtoId<OrganCategoryPrototype> Category = "Tail";

    internal bool InitialAppearanceApplied;
    internal bool HasHadTail;
    internal EntityUid? NativeTail;
    internal DetachedTailAppearance? DetachedAppearance;

    internal sealed record DetachedTailAppearance(OrganProfileData Profile, Color? Color, List<Marking> Markings);
}
