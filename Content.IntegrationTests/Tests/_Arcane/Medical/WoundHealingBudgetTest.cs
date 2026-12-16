#nullable enable
using System.Linq;
using Content.Arcane.Common.Medical.Skills;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Healing;
using Content.Medical.Common.Targeting;
using Content.Medical.Common.Traumas;
using Content.Medical.Shared.DoAfter;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Medical;
using Content.Shared.Medical.Healing;
using Content.Shared.Stacks;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(HealingSystem))]
public sealed class WoundHealingBudgetTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private static readonly EntProtoId BluntWound = "Blunt";
    private static readonly EntProtoId FirstAid = "FirstAidKnowledge";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = null!;
    [SidedDependency(Side.Server)] private readonly TraumaSystem _trauma = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnePackCannotSpendTheSameHealingOnTwoLimbs(bool mixedDamage)
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 1);
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            _knowledge.EnsureKnowledge(brain, FirstAid);
            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var first = selection.Part!.Value;
            var second = _body.GetOrgan(patient, "ArmLeft")!.Value;
            if (second == first)
                second = _body.GetOrgan(patient, "Torso")!.Value;
            if (mixedDamage)
                _damage.TryChangeDamage(first, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, ignoreResistances: true);
            Assert.That(_wounds.TryInduceWound((first, SComp<WoundableComponent>(first)), BluntWound,
                mixedDamage ? 5 : 10, out _), Is.True);
            Assert.That(_wounds.TryInduceWound((second, SComp<WoundableComponent>(second)), BluntWound, 10, out _), Is.True);
            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -10 } };
            healing.Delay = TimeSpan.FromSeconds(0.1);
            SEntMan.Dirty(uid, healing);
        });
        await RunSeconds(0.2f);
        await Interact();
        await RunSeconds(0.4f);
        await Server.WaitPost(() =>
        {
            Assert.That(_wounds.TryGetBodyWounds(STarget!.Value, out var wounds), Is.True);
            Assert.That(wounds.Where(w => w.Comp.DamageType == "Blunt").Sum(w => w.Comp.WoundSeverityPoint.Int()), Is.EqualTo(10));
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            Assert.That(_knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp.Experience, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task PartialTreatmentConsumesADoseAndGrantsFirstAidPractice()
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 2);
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            _knowledge.EnsureKnowledge(brain, FirstAid);
            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            var first = selection.Part!.Value;
            var second = _body.GetOrgan(patient, "ArmLeft")!.Value;
            if (second == first)
                second = _body.GetOrgan(patient, "ArmRight")!.Value;

            Assert.That(_wounds.TryInduceWound((first, SComp<WoundableComponent>(first)), BluntWound, 5, out _), Is.True);
            Assert.That(_wounds.TryInduceWound((second, SComp<WoundableComponent>(second)), BluntWound, 5, out var blocked), Is.True);
            var wound = blocked!.Value.Owner;
            ProtoId<OrganCategoryPrototype>? traumaSource = null;
            _trauma.AddTrauma(second, second, (wound, SComp<TraumaInflicterComponent>(wound)), TraumaType.OrganDamage, 1, traumaSource);
            var attempt = new PartHealAttemptEvent();
            SEntMan.EventBus.RaiseLocalEvent(second, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -10 } };
            healing.Delay = TimeSpan.FromSeconds(1);
            healing.BloodlossModifier = 0;
            healing.ModifyBloodLevel = 0;
            Assert.That(SComp<StackComponent>(uid).Count, Is.EqualTo(2), "starting dose count");
            SEntMan.Dirty(uid, healing);
        });

        await RunSeconds(0.2f);
        await Interact(awaitDoAfters: false);
        await RunSeconds(1.25f); // Past the first dose, but not a second application.
        await Server.WaitPost(() =>
        {
            Assert.That(_wounds.TryGetBodyWounds(STarget!.Value, out var wounds), Is.True);
            Assert.That(wounds.Where(w => w.Comp.DamageType == "Blunt").Sum(w => w.Comp.WoundSeverityPoint.Int()), Is.EqualTo(5));
            Assert.That(SComp<StackComponent>(SEntMan.GetEntity(pack)).Count, Is.EqualTo(1));
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            Assert.That(_knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp.Experience, Is.EqualTo(4));
        });
    }

    [TestCase(0.5f, 0.8f)]
    [TestCase(0.9f, 0.6f)]
    public async Task RepeatedHealingKeepsConfiguredDelayAndTheUsersModifier(float baseDelay, float limbMultiplier)
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 3);
        var expectedDelay = 0d;
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var hand = _body.GetOrgan(SPlayer, "HandLeft")!.Value;
            SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(hand).Multiplier = limbMultiplier;
            _knowledge.EnsureKnowledge(_knowledge.GetContainer(SPlayer)!.Value, FirstAid, 5);
            var skillTime = new GetHealingTimeMultiplierEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref skillTime);
            expectedDelay = baseDelay * limbMultiplier * skillTime.Multiplier;

            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var part = selection.Part!.Value;
            Assert.That(_wounds.TryInduceWound((part, SComp<WoundableComponent>(part)), BluntWound, 10, out _), Is.True);

            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -5 } };
            healing.Delay = TimeSpan.FromSeconds(baseDelay);
            SEntMan.Dirty(uid, healing);
        });

        await RunSeconds(0.2f);
        await Interact(awaitDoAfters: false);
        var started = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            started = after.StartTime;
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(expectedDelay).Within(0.001), "first dose");
        });

        await RunSeconds((float) expectedDelay + 0.1f);
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            Assert.That(after.StartTime, Is.GreaterThan(started), "the first dose really completed");
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(expectedDelay).Within(0.001), "repeated dose");
        });

        Content.Shared.DoAfter.DoAfter GetActiveHealing() => SComp<DoAfterComponent>(SPlayer).DoAfters.Values
            .Single(d => !d.Cancelled && !d.Completed && d.Args.Event is HealingDoAfterEvent);
    }

}
