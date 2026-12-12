// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityEffects;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.EntityEffects;

/// <summary>
/// Removes temporary skills to target.
/// </summary>
public sealed partial class RemoveTemporarySkills : EntityEffectBase<RemoveTemporarySkills>
{
    [DataField(required: true)]
    public Dictionary<EntProtoId, int> Skills = new();
}

public sealed partial class
    RemoveTemporarySkillsEffectSystem : EntityEffectSystem<KnowledgeHolderComponent, RemoveTemporarySkills>
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    protected override void Effect(Entity<KnowledgeHolderComponent> ent, ref EntityEffectEvent<RemoveTemporarySkills> args)
    {
        if (_knowledge.GetContainer(ent) is not { } brain)
            return;

        foreach (var (id, level) in args.Effect.Skills)
        {
            if (_knowledge.GetKnowledge(brain, id) is not { } unit)
                continue;

            // Arcane-Edit-Start
            unit.Comp.EquipmentLevel -= level;

            if (unit.Comp.Costs == null && unit.Comp.LearnedLevel == 0 && unit.Comp.Experience == 0 &&
                unit.Comp.TemporaryLevel == 0 && unit.Comp.EquipmentLevel == 0 &&
                unit.Comp.RoleBonus == 0 && unit.Comp.AntagBonus == 0)
            // Arcane-Edit-End
                _knowledge.RemoveKnowledge(brain, id);
            else
                Dirty(unit);
        }
    }
}
