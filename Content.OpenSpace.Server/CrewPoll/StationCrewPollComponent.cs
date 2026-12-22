using Content.OpenSpace.Shared.CrewPoll;

namespace Content.OpenSpace.Server.CrewPoll;

/// <summary>
/// The station keeps completed polls until the round ends or the station is deleted.
/// Participation is stored separately from the anonymous counts.
/// </summary>
[RegisterComponent, Access(typeof(CrewPollSystem))]
public sealed partial class StationCrewPollComponent : Component
{
    public Guid Id;
    public string Question = string.Empty;
    public string[] Options = [];
    public TimeSpan EndsAt;
    public int[] Counts = [];
    public bool DefaultOptions;
    public bool Completed;
    public string CancellationReason = string.Empty;
    public readonly List<CrewPollResult> History = [];
    public readonly HashSet<NetUserId> Voters = [];
    public readonly HashSet<uint> Records = [];
}
