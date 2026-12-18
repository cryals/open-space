namespace Content.Arcane.Common.PDA;

/// <summary>
/// The PDA shell can change the master switch without opening the Rings cartridge.
/// The server reports installation, the handset's notification policy and the saved value.
/// Requests only express the desired value of Enabled.
/// </summary>
[Serializable, NetSerializable]
public sealed class RingsSettingsMessage(bool enabled, bool available = true, bool notificationsAllowed = true)
    : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
    public readonly bool Available = available;
    public readonly bool NotificationsAllowed = notificationsAllowed;
}
