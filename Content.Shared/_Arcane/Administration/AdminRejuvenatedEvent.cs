namespace Content.Shared._Arcane.Administration;

/// <summary>
/// Raised on the target after debug healing restores its health.
/// </summary>
[ByRefEvent]
public readonly record struct AdminRejuvenatedEvent;
