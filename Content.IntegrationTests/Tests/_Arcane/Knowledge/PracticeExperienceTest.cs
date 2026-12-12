using System.Collections.Generic;
using Content.Arcane.Shared.Knowledge;
using Content.Arcane.Shared.MartialArts;
using Content.Goobstation.Common.Weapons.Ranged;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

[TestOf(typeof(PracticeExperienceSystem))]
public sealed partial class PracticeExperienceTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId BoxingGloves = "ClothingHandsGlovesBoxingRed";
    private static readonly EntProtoId Capoeira = "MartialArtCapoeira";
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private static readonly EntProtoId Pistol = "WeaponPistolMk58";
    private static readonly EntProtoId Unarmed = SharedMeleeWeaponSystem.MeleeKnowledge;

    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;

    private int Experience(EntityUid user, EntProtoId skill)
        => _knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, skill)!.Value.Comp.Experience;

    private void Learn(EntityUid user, EntProtoId skill, int level = 0)
        => _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, skill, level);

    private void Hit(EntityUid user, EntityUid target)
    {
        var ev = new MeleeHitEvent([target], user, user, new DamageSpecifier(), null, EntityCoordinates.Invalid);
        SEntMan.EventBus.RaiseLocalEvent(user, ev, true);
    }

    [Test]
    public async Task HittingALivingTargetTrainsUnarmed()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var target = SSpawn(Human);
            Learn(user, Unarmed);

            Hit(user, user);
            Assert.That(Experience(user, Unarmed), Is.EqualTo(0), "Hitting yourself should not be practice");

            Hit(user, target);
            Assert.That(Experience(user, Unarmed), Is.EqualTo(2));

            SDel(user);
            SDel(target);
        });
    }

    [Test]
    public async Task ConfirmedShotTrainsOnlyShooting()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var pistol = SSpawn(Pistol);
            Learn(user, Shooting, 2);

            var ev = new AmmoShotUserEvent(pistol, new List<EntityUid>());
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Shooting), Is.Zero);

            ev.FiredProjectiles.Add(SSpawn(null));
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Shooting), Is.EqualTo(2));

            SDel(ev.FiredProjectiles[0]);
            SDel(pistol);
            SDel(user);
        });
    }

    [Test]
    public async Task BoxingGlovesOpenParryOnHitWithoutForwardingMissEffects()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var target = SSpawn(Human);
            var gloves = SSpawn(BoxingGloves);
            var brain = _knowledge.GetContainer(user)!.Value;
            var art = _knowledge.EnsureKnowledge(brain, Capoeira)!.Value;
            _knowledge.ChangeMartialArts(brain, user, art.Owner);

            var hands = SComp<MeleeWeaponComponent>(user);
            var cooldown = hands.NextAttack;
            var miss = new MeleeHitEvent([], user, gloves, new DamageSpecifier(), null, EntityCoordinates.Invalid);
            SEntMan.EventBus.RaiseLocalEvent(gloves, miss, true);
            Assert.That(hands.NextAttack, Is.EqualTo(cooldown), "glove misses must not refund the user's own cooldown");
            Assert.That(SEntMan.HasComponent<CapoeiraParryWindowComponent>(user), Is.False, "a miss cannot open parry");

            var hit = new MeleeHitEvent([target], user, gloves, new DamageSpecifier(), null, EntityCoordinates.Invalid);
            SEntMan.EventBus.RaiseLocalEvent(gloves, hit, true);
            var attempts = SComp<CapoeiraParryWindowComponent>(user).Attempts;
            Assert.That(attempts, Has.Count.EqualTo(1));
            Assert.That(attempts[0].Chance, Is.EqualTo(0.1f));

            art.Comp.LearnedLevel = 5;
            SEntMan.EventBus.RaiseLocalEvent(gloves, hit, true);
            Assert.That(attempts[^1].Chance, Is.EqualTo(0.5f));

            SDel(gloves);
            SDel(target);
            SDel(user);
        });
    }

}
