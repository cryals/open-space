using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.NoticeBoard;

/// <summary>
/// Presents the existing storage container as a board of physical notices.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class NoticeBoardComponent : Component;

[Serializable, NetSerializable]
public sealed class NoticeBoardState(NoticeBoardEntry[] entries) : BoundUserInterfaceState
{
    public readonly NoticeBoardEntry[] Entries = entries;
}

[Serializable, NetSerializable]
public readonly record struct NoticeBoardEntry(NetEntity Item, string? PrototypeId, string? LiteralName, bool Readable);

[Serializable, NetSerializable]
public sealed class NoticeBoardReadMessage(NetEntity item) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
}

[Serializable, NetSerializable]
public sealed class NoticeBoardTakeMessage(NetEntity item) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
}

/// <summary>
/// Notifies just the player who tried to take a notice that they need a free hand.
/// </summary>
[Serializable, NetSerializable]
public sealed class NoticeBoardHandsFullMessage : BoundUserInterfaceMessage;
