using Content.Shared.Roles;
using Content.Trauma.Common.Knowledge.Components;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Replaces the role bonus and resistance slots without changing learned or antagonist knowledge.
/// </summary>
public sealed partial class RoleKnowledgeSpecial : JobSpecial
{
    /// <summary>
    /// The complete role bonus slot. An explicitly empty mapping clears inherited bonuses.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, int> Skills = new();

    /// <summary>
    /// The complete role resistance slot. An explicitly empty mapping clears inherited resistance.
    /// </summary>
    [DataField]
    public Dictionary<SkillChipDebuffCategory, float> ChipPenaltyImmunity = new();

    public override void AfterEquip(EntityUid mob)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        entities.System<SkillModifierSystem>().SetRoleBonuses(mob, Skills, ChipPenaltyImmunity);
    }
}
