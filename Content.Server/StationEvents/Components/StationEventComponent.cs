using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
// Arcane-Start
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
// Arcane-End

namespace Content.Server.StationEvents.Components;

/// <summary>
///     Defines basic data for a station event
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class StationEventComponent : Component
{
    public const float WeightVeryLow = 0.0f;
    public const float WeightLow = 5.0f;
    public const float WeightNormal = 10.0f;
    public const float WeightHigh = 15.0f;
    public const float WeightVeryHigh = 20.0f;

    [DataField]
    public float Weight = WeightNormal;

    [DataField]
    public string? StartAnnouncement;

    [DataField]
    public string? EndAnnouncement;

    // Arcane-Edit-Start: Omitted colors use the announcement preset.
    /// <summary>
    /// Optional accent override for the event's opening announcement.
    /// </summary>
    [DataField]
    public Color? StartAnnouncementColor;

    /// <summary>
    /// Optional accent override for the event's closing announcement.
    /// </summary>
    [DataField]
    public Color? EndAnnouncementColor;
    // Arcane-Edit-End

    [DataField]
    public SoundSpecifier? StartAudio;

    [DataField]
    public SoundSpecifier? EndAudio;

    /// <summary>
    ///     In minutes, when is the first round time this event can start
    /// </summary>
    [DataField]
    public int EarliestStart = 5;

    /// <summary>
    ///     In minutes, the amount of time before the same event can occur again
    /// </summary>
    [DataField]
    public int ReoccurrenceDelay = 30;

    /// <summary>
    ///     How long the event lasts.
    /// </summary>
    [DataField]
    public TimeSpan? Duration = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     The max amount of time the event lasts.
    /// </summary>
    [DataField]
    public TimeSpan? MaxDuration;

    /// <summary>
    ///     How many players need to be present on station for the event to run
    /// </summary>
    /// <remarks>
    ///     To avoid running deadly events with low-pop
    /// </remarks>
    [DataField]
    public int MinimumPlayers;

    // Arcane-Start
    /// <summary>
    /// Unscaled minimum round time, unaffected by station-event speedup.
    /// </summary>
    [DataField]
    public TimeSpan MinimumRoundTime;

    /// <summary>
    /// Job that at least one connected, living player must hold.
    /// </summary>
    [DataField]
    public ProtoId<JobPrototype>? RequiredActiveJob;
    // Arcane-End

    /// <summary>
    ///     How many times this even can occur in a single round
    /// </summary>
    [DataField]
    public int? MaxOccurrences;

    /// <summary>
    /// When the station event ends.
    /// </summary>
    [DataField("endTime", customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoPausedField]
    public TimeSpan? EndTime;

    /// <summary>
    /// If false, the event won't trigger after the evacuation shuttle is called and cannot be recalled anymore.
    /// </summary>
    [DataField]
    public bool OccursDuringRoundEnd = true;
}
