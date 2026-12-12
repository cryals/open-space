using Content.Medical.Common.Body;
using Content.Server.Atmos.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Melee;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId StunBaton = "Stunbaton";

    [Test]
    public async Task ActivatedStunBatonKeepsItsExplicitStaminaDamageAtEverySkillLevel()
    {
        foreach (var level in new[] { 0, 2, 5 })
        {
            var map = await Pair.CreateTestMap();
            EntityUid user = default, target = default, baton = default;
            await Server.WaitPost(() =>
            {
                user = SSpawnAtPosition(Human, map.GridCoords);
                target = SSpawnAtPosition(Human, map.GridCoords);
                baton = SSpawnAtPosition(StunBaton, map.GridCoords);
                foreach (var mob in new[] { user, target })
                {
                    SEntMan.RemoveComponent<BarotraumaComponent>(mob);
                    SEntMan.EnsureComponent<BreathingImmunityComponent>(mob);
                }
                Learn(user, MeleeWeapon, level);
                Assert.That(_hands.TryPickupAnyHand(user, baton), Is.True);
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
                Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(baton, user), Is.True);
            });
            var readyIn = TimeSpan.Zero;
            await Server.WaitPost(() => readyIn = SComp<MeleeWeaponComponent>(baton).NextAttack - SGameTiming.CurTime);
            await RunSeconds((float) Math.Max(0, readyIn.TotalSeconds) + 0.02f);
            await Server.WaitPost(() =>
            {
                Assert.That(_melee.GetDamage(baton, user).GetTotal().Float(), Is.Zero);
                var stamina = SComp<StaminaDamageOnHitComponent>(baton);
                var expected = stamina.Damage * stamina.LightAttackDamageMultiplier;
                Assert.That(expected, Is.GreaterThan(0));
                Assert.That(_melee.AttemptLightAttack(user, baton, SComp<MeleeWeaponComponent>(baton), target), Is.True);
                Assert.That(_stamina.GetStaminaDamage(target), Is.EqualTo(expected).Within(0.01f));
            });
        }
    }

    [Test]
    public async Task OrdinaryBluntWeaponsKeepTheirNativeStaminaConversion()
    {
        foreach (var (level, multiplier) in new[] { (0, 0.8f), (2, 1f), (5, 1.3f) })
        {
            var map = await Pair.CreateTestMap();
            EntityUid user = default, target = default, crowbar = default;
            await Server.WaitPost(() =>
            {
                user = SSpawnAtPosition(Human, map.GridCoords);
                target = SSpawnAtPosition(Human, map.GridCoords);
                crowbar = SSpawnAtPosition(Crowbar, map.GridCoords);
                foreach (var mob in new[] { user, target })
                {
                    SEntMan.RemoveComponent<BarotraumaComponent>(mob);
                    SEntMan.EnsureComponent<BreathingImmunityComponent>(mob);
                }
                Learn(user, MeleeWeapon, level);
                Assert.That(_hands.TryPickupAnyHand(user, crowbar), Is.True);
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            });
            var readyIn = TimeSpan.Zero;
            await Server.WaitPost(() => readyIn = SComp<MeleeWeaponComponent>(crowbar).NextAttack - SGameTiming.CurTime);
            await RunSeconds((float) Math.Max(0, readyIn.TotalSeconds) + 0.02f);
            await Server.WaitPost(() =>
            {
                var weapon = SComp<MeleeWeaponComponent>(crowbar);
                Assert.That(SEntMan.HasComponent<StaminaDamageOnHitComponent>(crowbar), Is.False);
                Assert.That(_melee.GetDamage(crowbar, user).GetTotal().Float(),
                    Is.EqualTo(weapon.Damage.GetTotal().Float() * multiplier).Within(0.02f));
                var damage = SEntMan.System<DamageableSystem>();
                var before = damage.GetTotalDamage(target).Float();
                Assert.That(_melee.AttemptLightAttack(user, crowbar, weapon, target), Is.True);
                var actual = damage.GetTotalDamage(target).Float() - before;
                Assert.That(actual, Is.GreaterThan(0));
                Assert.That(_stamina.GetStaminaDamage(target),
                    Is.EqualTo(actual * weapon.BluntStaminaDamageFactor.Float()).Within(0.02f));
            });
        }
    }
}
