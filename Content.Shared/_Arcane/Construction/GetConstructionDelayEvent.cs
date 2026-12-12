namespace Content.Shared.Construction;

/// <summary>
/// Raised on the actor for construction delays that do not go through tool use.
/// </summary>
[ByRefEvent]
public record struct GetConstructionDelayEvent(TimeSpan Delay);
