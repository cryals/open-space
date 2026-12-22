namespace Content.OpenSpace.Shared.CrewPoll;

[Serializable, NetSerializable]
public enum CrewPollStatus : byte
{
    NoRecord,
    Idle,
    Open,
    Voted,
    Closed,
    Cancelled,
}

/// <summary>
/// A ballot for one PDA. Only a closed poll includes totals, never voter identities.
/// </summary>
[Serializable, NetSerializable]
public sealed class CrewPollUiState(
    CrewPollStatus status,
    bool canCreate = false,
    Guid pollId = default,
    string question = "",
    string[]? options = null,
    TimeSpan endsAt = default,
    int[]? results = null,
    bool defaultOptions = false,
    bool canCancel = false,
    string cancellationReason = "",
    CrewPollResult[]? history = null) : BoundUserInterfaceState
{
    public readonly CrewPollStatus Status = status;
    public readonly bool CanCreate = canCreate;
    public readonly Guid PollId = pollId;
    public readonly string Question = question;
    public readonly string[] Options = options ?? [];
    public readonly TimeSpan EndsAt = endsAt;
    public readonly int[]? Results = results;
    public readonly bool DefaultOptions = defaultOptions;
    public readonly bool CanCancel = canCancel;
    public readonly string CancellationReason = cancellationReason;
    public readonly CrewPollResult[] History = history ?? [];
}
