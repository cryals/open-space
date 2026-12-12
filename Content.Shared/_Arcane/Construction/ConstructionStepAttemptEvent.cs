using Content.Shared.Construction.Steps;

namespace Content.Shared.Construction;

/// <summary>
/// Raised on the actor before a construction step starts and again before it completes.
/// </summary>
[ByRefEvent]
public record struct ConstructionStepAttemptEvent(ConstructionGraphStep Step, bool ShowPopup, bool Cancelled = false);
