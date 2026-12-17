// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Events;
using Content.Shared.Inventory;
using Content.Shared.Power;
using Content.Shared.Projectiles;
using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using System.Numerics;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
/// Trauma - methods moved out of server
/// </summary>
public abstract partial class SharedGunSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private const float DamagePitchVariation = 0.05f;

    /// <summary>
    /// Get a predicted random instance for an entity, specific to this tick.
    /// </summary>
    public IRobustRandom Random(EntityUid uid)
        => SharedRandomExtensions.PredictedRandom(Timing, GetNetEntity(uid));

    [SubscribeLocalEvent]
    private void OnProjectileDamageExamine(Entity<ProjectileComponent> ent, ref DamageExamineEvent args)
    {
        if (ent.Comp.Damage.Empty)
            return;

        var damage = ent.Comp.Damage * Damageable.UniversalProjectileDamageModifier;
        _damageExamine.AddDamageExamine(args.Message, Damageable.ApplyUniversalAllModifiers(damage), Loc.GetString("damage-projectile"));

        var ap = GetProjectilePenetration(ent.Comp);
        if (ap == 0)
            return;

        var abs = Math.Abs(ap);
        args.Message.AddMarkupPermissive("\n" + Loc.GetString("armor-penetration", ("arg", ap/abs), ("abs", abs)));
    }

    /// <summary>
    /// Client-overriden function to do recoil for a shot.
    /// Local firing feedback owns gun camera recoil. <!-- Arcane-Edit: predicted shooting > local camera feedback -->
    /// </summary>
    protected virtual void Recoil(EntityUid? user, Vector2 recoil, float recoilScalar)
    {
    }

    private void ShootOrThrow(EntityUid uid, Vector2 mapDirection, Vector2 gunVelocity, Entity<GunComponent> gun, EntityUid? user,
        Vector2? targetCoordinates = null)
    {
        if (gun.Comp.Target is { } target && !TerminatingOrDeleted(target))
        {
            var targeted = EnsureComp<TargetedProjectileComponent>(uid);
            targeted.Target = GetNetEntity(target);
            Dirty(uid, targeted);
        }

        // Do a throw
        if (!HasComp<ProjectileComponent>(uid))
        {
            RemoveShootable(uid);
            // TODO: Someone can probably yeet this a billion miles so need to pre-validate input somewhere up the call stack.
            ThrowingSystem.TryThrow(uid, mapDirection, gun.Comp.ProjectileSpeedModified, user, recoil: false); // Arcane-Edit: throw camera recoil > gun feedback owns recoil
            return;
        }

        ShootProjectile(uid, mapDirection, gunVelocity, gun, user, gun.Comp.ProjectileSpeedModified,
            targetCoordinates);
    }

    /// <summary>
    /// Gets a linear spread of angles between start and end.
    /// </summary>
    /// <param name="start">Start angle in degrees</param>
    /// <param name="end">End angle in degrees</param>
    /// <param name="intervals">How many shots there are</param>
    public Angle[] LinearSpread(Angle start, Angle end, int intervals)
    {
        var angles = new Angle[intervals];
        DebugTools.Assert(intervals > 1);

        for (var i = 0; i <= intervals - 1; i++)
        {
            angles[i] = new Angle(start + (end - start) * i / (intervals - 1));
        }

        return angles;
    }

    /// <summary>
    /// Trauma - changed component to Entity, added user, made public
    /// </summary>
    public Angle GetRecoilAngle(TimeSpan curTime, Entity<GunComponent> ent, Angle direction, EntityUid? user = null)
    {
        // Arcane-Start
        // Proficiency can change while a weapon is held, and initialization has no shooter.
        RefreshModifiers(ent.AsNullable(), user);
        // Arcane-End
        var (uid, comp) = ent;
        var timeSinceLastFire = (curTime - comp.LastFire).TotalSeconds;
        var newTheta = MathHelper.Clamp(comp.CurrentAngle.Theta + comp.AngleIncreaseModified.Theta - comp.AngleDecayModified.Theta * timeSinceLastFire, comp.MinAngleModified.Theta, comp.MaxAngleModified.Theta);
        comp.CurrentAngle = new Angle(newTheta);
        comp.LastFire = comp.NextFire;

        // Convert it so angle can go either side.
        var random = _netManager.IsServer ? _spreadRandom.NextFloat(-0.5f, 0.5f) : 0f; // Arcane-Edit: shared predicted spread > authoritative spread

        var angleEv = new GetRecoilModifiersEvent(uid, user ?? uid);
        if (user != null)
            RaiseLocalEvent(user.Value, ref angleEv);
        RaiseLocalEvent(uid, ref angleEv);

        // Arcane-Edit-Start: apply flat recoil angle bonus without clamping to MaxAngleModified
        var effectiveTheta = Math.Max(0.0, comp.CurrentAngle.Theta * angleEv.Modifier + angleEv.FlatAngle.Theta);
        var spread = effectiveTheta * random;
        var angle = new Angle(direction.Theta + spread);
        var maxAngleTheta = Math.Max(comp.MinAngleModified.Theta, comp.MaxAngleModified.Theta);
        var maxEffectiveTheta = Math.Max(0.0, maxAngleTheta * angleEv.Modifier + angleEv.FlatAngle.Theta);
        DebugTools.Assert(Math.Abs(spread) <= maxEffectiveTheta * 0.5 + 1e-6);
        // Arcane-Edit-End
        return angle;
    }

    public (float, float) GetBatteryShotsFloat(Entity<BatteryAmmoProviderComponent> ent)
    {
        var ev = new GetChargeEvent();
        RaiseLocalEvent(ent, ref ev);
        var currentShots = ev.CurrentCharge / ent.Comp.FireCost;
        var maxShots = ev.MaxCharge / ent.Comp.FireCost;

        return (currentShots, maxShots);
    }
}
