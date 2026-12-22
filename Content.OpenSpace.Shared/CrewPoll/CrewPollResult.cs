namespace Content.OpenSpace.Shared.CrewPoll;

/// <summary>
/// A completed ballot with anonymous totals retained for the current round.
/// </summary>
[Serializable, NetSerializable]
public sealed record CrewPollResult(
    Guid Id,
    string Question,
    string[] Options,
    bool DefaultOptions,
    int[] Counts,
    TimeSpan EndedAt,
    string CancellationReason);
