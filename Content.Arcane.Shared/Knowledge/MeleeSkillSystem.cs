using Content.Shared.Weapons.Melee;
using Content.Trauma.Common.Weapons;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Weapons.Classes;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Applies flat unarmed damage and regular weapon damage without scaling explicit stamina damage.
/// </summary>
public sealed partial class MeleeSkillSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private WeaponClassSystem _classes = default!;

    [SubscribeLocalEvent]
    private void OnGetDamage(Entity<SkillModifiersComponent> ent, ref GetUserMeleeDamageEvent args)
    {
        if (!_knowledge.SkillsEnabled)
            return;

        if (!_classes.IsUnarmed(ent.Owner, args.Weapon))
        {
            args.Damage *= Content.Trauma.Common.Knowledge.Systems.CommonKnowledgeSystem.SkillMultiplier(
                _knowledge.GetKnowledgeLevel(ent.Owner, WeaponClassSystem.MeleeWeaponKnowledge));
            return;
        }

        var level = _knowledge.GetKnowledgeLevel(ent.Owner, SharedMeleeWeaponSystem.MeleeKnowledge);
        var total = args.Damage.GetTotal().Float();
        // Keep the species' damage mix while adding exactly one total damage per level.
        if (total > 0)
            args.Damage *= (total + level) / total;
    }
}
