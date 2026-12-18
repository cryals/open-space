namespace Content.Shared.Interaction;

/// <summary>
/// Raised on the UI owner to optionally check reach and accessibility through another entity.
/// Applies only to the given interface; does not affect ordinary interaction or examine rays.
/// </summary>
[ByRefEvent]
public record struct BoundUiRangeTargetEvent(EntityUid Actor, Enum UiKey, EntityUid? RangeTarget = null);
