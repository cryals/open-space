using Content.Shared.CartridgeLoader;

namespace Content.Arcane.Shared.Rings;

/// <summary>
/// Fixed choices keep arbitrary color values and sound paths out of PDA messages.
/// </summary>
[Serializable, NetSerializable]
public enum RingsColor : byte
{
    Gold,
    Green,
    Blue,
    Violet,
    Coral,
    Silver,
}

[Serializable, NetSerializable]
public enum RingsTone : byte
{
    Bell,
    Pda,
}

/// <summary>
/// A private row in one PDA. The row ID changes on re-pairing, but the bell number does not.
/// No entity identifiers or other subscribers are exposed to the client.
/// </summary>
[Serializable, NetSerializable]
public sealed record RingsEntry(
    int Id,
    int Number,
    string Note = "",
    RingsColor Color = RingsColor.Gold,
    RingsTone Tone = RingsTone.Bell,
    bool Enabled = true,
    bool Available = true)
{
    public const int MaxNoteLength = 32;

    /// <summary>
    /// Formats a private, plain-text label without ever treating the note as a localization key.
    /// </summary>
    public string Label()
    {
        return Loc.GetString("rings-label",
            ("name", Note.Length == 0 ? Loc.GetString("rings-bell") : Note),
            ("number", Number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}

/// <summary>
/// A snapshot of one PDA's rows sent only to its authorized, active Rings viewer.
/// Do not store it in the PDA's replicated interface state.
/// </summary>
[Serializable, NetSerializable]
public sealed class RingsSnapshotMessage(bool enabled, bool notificationsAllowed, List<RingsEntry> entries)
    : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
    public readonly bool NotificationsAllowed = notificationsAllowed;
    public readonly List<RingsEntry> Entries = entries;
}

/// <summary>
/// Requests current list state without editing a bell row or notifying other viewers.
/// </summary>
[Serializable, NetSerializable]
public sealed class RingsRefreshMessage : CartridgeMessageEvent;

[Serializable, NetSerializable]
public sealed class RingsEditMessage(int id, string note, RingsColor color, RingsTone tone, bool enabled)
    : CartridgeMessageEvent
{
    public readonly int Id = id;
    public readonly string Note = note;
    public readonly RingsColor Color = color;
    public readonly RingsTone Tone = tone;
    public readonly bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class RingsUnlinkMessage(int id) : CartridgeMessageEvent
{
    public readonly int Id = id;
}
