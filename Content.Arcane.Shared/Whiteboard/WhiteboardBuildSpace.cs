using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Physics;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Arcane.Shared.Whiteboard;

/// <summary>
/// Validates both tiles covered by the stand, including the tile one local unit east of its origin.
/// </summary>
[UsedImplicitly, DataDefinition]
public sealed partial class WhiteboardBuildSpace : IConstructionCondition
{
    public bool RecheckOnCompletion => true;

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        if (!IoCManager.Resolve<IEntityManager>().TrySystem<AnchorableSystem>(out var anchors))
            return false;

        const CollisionGroup layer = CollisionGroup.MidImpassable | CollisionGroup.LowImpassable;
        var standOffset = direction.ToAngle().RotateVec(Vector2.UnitX);
        return anchors.TwoTileFootprintFree(location, location.Offset(standOffset),
            (int) layer, (int) CollisionGroup.MachineMask);
    }

    public ConstructionGuideEntry GenerateGuideEntry() => new()
    {
        Localization = "whiteboard-craft-clear-floor",
    };
}
