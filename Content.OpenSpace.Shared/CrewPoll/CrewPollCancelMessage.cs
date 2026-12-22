using Content.Shared.CartridgeLoader;

namespace Content.OpenSpace.Shared.CrewPoll;

/// <summary>
/// Command's request to cancel the current ballot with a public explanation.
/// </summary>
[Serializable, NetSerializable]
public sealed class CrewPollCancelMessage(Guid pollId, string reason) : CartridgeMessageEvent
{
    public const int MaxReasonLength = 140;
    public readonly Guid PollId = pollId;
    public readonly string Reason = reason;
}
