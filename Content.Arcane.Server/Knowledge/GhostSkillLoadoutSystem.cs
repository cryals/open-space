using System.Linq;
using Content.Arcane.Shared.Knowledge;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Roles;
using Content.Trauma.Shared.Jobs;

namespace Content.Arcane.Server.Knowledge;

/// <summary>
/// Random humanoid ghost roles equip starting gear without running station job specials.
/// Apply their job's skill setup before any explicit spawn-profile override, such as Gamma ERT.
/// </summary>
public sealed partial class GhostSkillLoadoutSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhostRoleComponent, StartingGearEquippedEvent>(OnEquipped);
    }

    private void OnEquipped(Entity<GhostRoleComponent> ent, ref StartingGearEquippedEvent args)
    {
        if (!ProtoMan.Resolve(ent.Comp.JobProto, out JobPrototype? job))
            return;

        foreach (var special in job.Special.OfType<RoleKnowledgeSpecial>())
            special.AfterEquip(ent);
        if (TryComp<SkillLoadoutComponent>(ent, out var profile) && profile.RoleBonuses is { } role)
            EntityManager.System<SkillModifierSystem>().SetRoleBonuses(ent, role, profile.ChipPenaltyImmunity);
        foreach (var special in job.Special.OfType<OrganChipsSpecial>())
            special.AfterEquip(ent);
    }
}
