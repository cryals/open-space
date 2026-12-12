// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;
// Arcane-Start
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Knowledge.Systems;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class ShootingKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /* // Arcane-Edit-Start
    [Dependency] private WeaponClassSystem _weaponClass = default!; // Arcane
    */ // Arcane-Edit-End

    private static readonly EntProtoId ShootingKnowledge = "ShootingKnowledge";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GunComponent, GunRefreshModifiersEvent>(OnRefreshGunModifiers); // Arcane-Edit

        SubscribeLocalEvent<KnowledgeHolderComponent, AmmoShotUserEvent>(OnAddShootingExperience);
        SubscribeLocalEvent<ProjectileComponent, ProjectileHitEvent>(OnHitShootingExperience);
    }

    private void OnRefreshGunModifiers(Entity<GunComponent> ent, ref GunRefreshModifiersEvent args) // Arcane-Edit
    {
        // Arcane-Edit-Start
        if (!_knowledge.SkillsEnabled || args.User is not { } user || user == ent.Owner || !HasComp<KnowledgeHolderComponent>(user))
            return;
        // Arcane-Edit-End

        // Arcane-Edit-Start
        var level = _knowledge.GetKnowledgeLevel(user, ShootingKnowledge);
        var penalty = CommonKnowledgeSystem.SkillPenaltyMultiplier(level);
        args.MinAngle *= penalty;
        args.MaxAngle *= penalty;
        args.AngleIncrease *= 1f + (penalty - 1f) * 0.5f;
        args.CameraRecoilScalar *= penalty;
        // Arcane-Edit-End
    }

    private void OnAddShootingExperience(Entity<KnowledgeHolderComponent> ent, ref AmmoShotUserEvent args)
    {
        // Arcane-Start
        if (!args.FiredHitscan && args.FiredProjectiles.Count == 0)
            return;
        // Arcane-End

        if (_knowledge.GetContainer(ent.Owner) is not { } brain)
            return;
        // TODO: scale it based on the gun, pistols are easier to shoot than railguns
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 20 > no limit
        /* // Arcane-Edit-Start
        // Arcane-Start
        if (args.Gun != ent.Owner && _weaponClass.GetKnowledge(args.Gun) is { } skill)
            _knowledge.AddExperience(brain, skill, 1);
        // Arcane-End
        */ // Arcane-Edit-End
    }

    private void OnHitShootingExperience(Entity<ProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        if (args.Shooter is not { } shooter || _knowledge.GetContainer(shooter) is not { } brain || !_mobState.IsAlive(args.Target))
            return;

        // TODO: higher caliber has higher limit
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 10 > no limit
    }
}
