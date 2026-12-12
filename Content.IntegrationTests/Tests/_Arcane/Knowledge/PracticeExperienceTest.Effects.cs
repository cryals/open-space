using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CombatMode;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [SidedDependency(Side.Server)] private readonly SharedMeleeWeaponSystem _melee = null!;
    [SidedDependency(Side.Server)] private readonly SharedStaminaSystem _stamina = null!;
    private static readonly EntProtoId MeleeWeapon = "MeleeWeaponKnowledge";
    private static readonly EntProtoId Engineering = "EngineeringKnowledge";
    private static readonly EntProtoId Crowbar = "Crowbar";
    private static readonly EntProtoId Scalpel = "Scalpel";
    private static readonly EntProtoId Gauze = "Gauze";

    [Test]
    public async Task RecoilCalculationRefreshesSpreadCameraAndHalfWeightAccumulation()
    {
        foreach (var (level, penalty, accumulation) in new[] { (0, 1.2f, 1.1f), (2, 1f, 1f), (5, 0.7f, 0.85f) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var gun = SSpawn(Pistol);
                Learn(user, Shooting, level);
                Assert.That(_hands.TryPickupAnyHand(user, gun), Is.True);
                var component = SComp<GunComponent>(gun);
                SEntMan.System<SharedGunSystem>().GetRecoilAngle(SGameTiming.CurTime, (gun, component), Angle.Zero, user);
                Assert.Multiple(() =>
                {
                    Assert.That(component.MinAngleModified.Degrees, Is.EqualTo(component.MinAngle.Degrees * penalty).Within(0.001));
                    Assert.That(component.MaxAngleModified.Degrees, Is.EqualTo(component.MaxAngle.Degrees * penalty).Within(0.001));
                    Assert.That(component.AngleIncreaseModified.Degrees, Is.EqualTo(component.AngleIncrease.Degrees * accumulation).Within(0.001));
                    Assert.That(component.CameraRecoilScalarModified, Is.EqualTo(component.CameraRecoilScalar * penalty).Within(0.001));
                });
            });
        }
    }

    [Test]
    public async Task ActualShoveAddsOneStaminaDamagePerUnarmedLevel()
    {
        foreach (var level in new[] { 0, 2, 5 })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitPost(() =>
            {
                var user = SSpawnAtPosition(Human, map.GridCoords);
                var target = SSpawnAtPosition(Human, map.GridCoords);
                Learn(user, Unarmed, level);
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
                var weapon = SComp<MeleeWeaponComponent>(user);
                Assert.That(_melee.AttemptDisarmAttack(user, user, weapon, target), Is.True);
                var baseDamage = SEntMan.TryGetComponent<ShovingComponent>(user, out var shove)
                    ? shove.StaminaDamage : ShovingComponent.DefaultStaminaDamage;
                Assert.That(_stamina.GetStaminaDamage(target), Is.EqualTo(baseDamage + level).Within(0.01f));
            });
        }
    }

    [Test]
    public async Task ToolUsePipelineStartsWithTheEngineeringDelay()
    {
        foreach (var (level, multiplier) in new[] { (0, 1.2), (2, 1.0), (5, 0.7) })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitPost(() =>
            {
                var user = SSpawnAtPosition(Human, map.GridCoords);
                var tool = SSpawnAtPosition(Crowbar, map.GridCoords);
                var target = SSpawnAtPosition(Human, map.GridCoords);
                Learn(user, Engineering, level);
                Assert.That(_hands.TryPickupAnyHand(user, tool), Is.True);
                var tools = SEntMan.System<SharedToolSystem>();
                ProtoId<ToolQualityPrototype> prying = "Prying";
                Assert.That(tools.UseTool(tool, user, target, TimeSpan.FromSeconds(10), [prying],
                    new WeldFinishedEvent(), out var id), Is.True);
                Assert.That(id, Is.Not.Null);
                var action = SComp<DoAfterComponent>(user).DoAfters.Values.Single();
                Assert.That(action.Args.Delay.TotalSeconds, Is.EqualTo(10 * multiplier).Within(0.001));
            });
        }
    }

    [Test]
    public async Task PunchDamageAddsExactlyOnePerLevel()
    {
        foreach (var level in new[] { 0, 2, 5 })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var baseline = _melee.GetDamage(user, user).GetTotal().Float();
                Learn(user, Unarmed, level);
                Assert.That(_melee.GetDamage(user, user).GetTotal().Float(), Is.EqualTo(baseline + level).Within(0.01f));
            });
        }
    }

    [Test]
    public async Task HeldWeaponDamageScalesButItsStaminaHitDoesNot()
    {
        foreach (var (level, multiplier) in new[] { (0, 0.8f), (2, 1f), (5, 1.3f) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var targetA = SSpawn(Human);
                var targetB = SSpawn(Human);
                var weapon = SSpawn(Crowbar);
                Assert.That(_hands.TryPickupAnyHand(user, weapon), Is.True);
                var baseDamage = SComp<MeleeWeaponComponent>(weapon).Damage.GetTotal().Float();
                Assert.That(_melee.GetDamage(weapon, user).GetTotal().Float(), Is.EqualTo(baseDamage * 0.8f).Within(0.01f));
                var hitStamina = SEntMan.AddComponent<StaminaDamageOnHitComponent>(weapon);
                hitStamina.Damage = 10;
                hitStamina.Overtime = 0;
                void HitTarget(EntityUid target)
                {
                    var hit = new MeleeHitEvent([target], user, weapon, _melee.GetDamage(weapon, user), null, EntityCoordinates.Invalid);
                    SEntMan.EventBus.RaiseLocalEvent(weapon, hit, true);
                }
                HitTarget(targetA);
                var stamina = _stamina.GetStaminaDamage(targetA);
                Learn(user, MeleeWeapon, level);
                Assert.That(_melee.GetDamage(weapon, user).GetTotal().Float(), Is.EqualTo(baseDamage * multiplier).Within(0.01f));
                HitTarget(targetB);
                Assert.That(_stamina.GetStaminaDamage(targetB), Is.EqualTo(stamina).Within(0.01f));
                Assert.That(stamina, Is.GreaterThan(0));
            });
        }
    }

    [Test]
    public async Task EngineeringScalesToolAndConstructionDelayButExcludesMedicalTools()
    {
        foreach (var (level, multiplier) in new[] { (0, 1.2), (2, 1.0), (5, 0.7) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                Learn(user, Engineering, level);
                var tool = SSpawn(Crowbar);
                var delay = new GetToolUseDelayEvent(tool, TimeSpan.FromSeconds(10));
                SEntMan.EventBus.RaiseLocalEvent(user, ref delay);
                Assert.That(delay.Delay.TotalSeconds, Is.EqualTo(10 * multiplier).Within(0.0001));
                var construction = new GetConstructionDelayEvent(TimeSpan.FromSeconds(10));
                SEntMan.EventBus.RaiseLocalEvent(user, ref construction);
                Assert.That(construction.Delay.TotalSeconds, Is.EqualTo(10 * multiplier).Within(0.0001));
                foreach (var medical in new[] { Scalpel, Gauze })
                {
                    var medicalTool = SSpawn(medical);
                    var medicalDelay = new GetToolUseDelayEvent(medicalTool, TimeSpan.FromSeconds(10));
                    SEntMan.EventBus.RaiseLocalEvent(user, ref medicalDelay);
                    Assert.That(medicalDelay.Delay.TotalSeconds, Is.EqualTo(10));
                }
            });
        }
    }

    [Test]
    public async Task ConstructionUsesRequirementsFromTheActualGraph()
    {
        foreach (var (graph, target, level, allowed) in new[]
                 {
                     ("Girder", "girder", 0, true),
                     ("APC", "apcFrame", 0, false),
                     ("APC", "apcFrame", 1, true),
                     ("Firelock", "frame1", 1, false),
                     ("Firelock", "frame1", 2, true),
                 })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                Learn(user, Engineering, level);
                var prototype = SProtoMan.Index<ConstructionGraphPrototype>(graph);
                var steps = prototype.Edge("start", target)!.Steps;
                Assert.That(steps, Is.Not.Empty);
                var accepted = steps.All(step =>
                {
                    var attempt = new ConstructionStepAttemptEvent(step, ShowPopup: false);
                    SEntMan.EventBus.RaiseLocalEvent(user, ref attempt);
                    return !attempt.Cancelled;
                });
                Assert.That(accepted, Is.EqualTo(allowed));
            });
        }
    }
}
