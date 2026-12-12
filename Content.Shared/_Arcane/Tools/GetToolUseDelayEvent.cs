namespace Content.Shared.Tools;

/// <summary>
/// Raised on the user before starting a tool action, after the tool's requirements have been checked.
/// </summary>
[ByRefEvent]
public record struct GetToolUseDelayEvent(EntityUid Tool, TimeSpan Delay);
