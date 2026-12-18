using Content.Arcane.Shared.Rings;
using Robust.Shared.Audio;

namespace Content.Arcane.Server.Rings;

/// <summary>
/// Marks a program for the loader; subscriptions belong to the handset, not the cartridge or its ID card.
/// </summary>
[RegisterComponent, Access(typeof(RingsSystem), Other = AccessPermissions.Read)]
public sealed partial class RingsCartridgeComponent : Component;

/// <summary>
/// Only completed desk bells have this reverse index. Its values are receiver-local row IDs.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(RingsSystem), Other = AccessPermissions.Read)]
public sealed partial class RingsBellComponent : Component
{
    /// <summary>
    /// Maximum number of distinct handsets this bell can notify at once.
    /// </summary>
    [DataField]
    public int MaxReceivers = 16;

    /// <summary>
    /// Minimum time between remote broadcasts; the local desk bell uses its own interaction delay.
    /// </summary>
    [DataField]
    public TimeSpan BroadcastDelay = TimeSpan.FromSeconds(3);

    public int Number;
    [AutoPausedField]
    public TimeSpan NextBroadcast;
    public readonly Dictionary<EntityUid, int> Receivers = new();
}

/// <summary>
/// Handset-owned subscriptions. The current carrier receives the bell label in alerts;
/// the full list and edit options are only available in the Rings UI.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(RingsSystem), Other = AccessPermissions.Read)]
public sealed partial class RingsReceiverComponent : Component
{
    /// <summary>
    /// Includes unavailable rows until the user removes them.
    /// </summary>
    [DataField]
    public int MaxLinks = 16;

    /// <summary>
    /// Minimum time between notifications from any two bells, without queuing.
    /// </summary>
    [DataField]
    public TimeSpan NotificationDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Short notification played instead of, never in addition to, the PDA ringtone.
    /// </summary>
    [DataField]
    public SoundSpecifier BellSound = new SoundCollectionSpecifier("DeskBell");

    public bool Enabled = true;
    public int LastRowId;
    [AutoPausedField]
    public TimeSpan NextNotification;
    public readonly Dictionary<int, RingsLink> Links = new();
}

/// <summary>
/// The target is cleared permanently when its bell is dismantled or deleted.
/// </summary>
public sealed record RingsLink(EntityUid? Bell, RingsEntry Entry);
