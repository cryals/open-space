using Content.Arcane.Shared.Body.Neurodocks;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Body.Chips;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// A body's initial skill slots and physical chips, configured by a spawn or antagonist profile.
/// </summary>
[RegisterComponent]
public sealed partial class SkillLoadoutComponent : Component
{
    /// <summary>
    /// Initial role slot, or null to retain the role already applied by the job.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, int>? RoleBonuses;

    /// <summary>
    /// Initial antagonist slot, or null to retain the existing slot.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, int>? AntagBonuses;

    /// <summary>
    /// Role resistance used with an explicitly configured role slot.
    /// </summary>
    [DataField]
    public Dictionary<SkillChipDebuffCategory, float> ChipPenaltyImmunity = new();

    /// <summary>
    /// Physical chips installed once when this spawn profile initializes.
    /// </summary>
    [DataField]
    public List<EntProtoId<OrganChipComponent>> Chips = new();

    /// <summary>
    /// Starting neural dock, installed before physical chips.
    /// </summary>
    [DataField]
    public EntProtoId<NeurodockComponent>? Neurodock;
}
