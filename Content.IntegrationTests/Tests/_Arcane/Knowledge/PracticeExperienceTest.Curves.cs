using System.Linq;
using Content.Arcane.Common.Medical.Skills;
using Content.Arcane.Shared.Medical.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Trauma.Common.Chemistry;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Common.Throwing;
using Content.Trauma.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId ShieldCurveSkill = "ShieldKnowledge";
    private static readonly EntProtoId FirstAidCurveSkill = "FirstAidKnowledge";
    private static readonly EntProtoId SurgeryCurveSkill = "SurgeryKnowledge";
    private static readonly EntProtoId ShieldItem = "RiotShield";
    private static readonly EntProtoId SyringeItem = "Syringe";

    [TestPrototypes]
    private const string ConfigurableCurves = """
- type: entity
  parent: ShieldKnowledge
  id: ArcaneTestSkillCurveLow
  components:
  - type: BlockFractionKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.3, curveOffset: 0.2 }
  - type: InjectTimeKnowledge
    curve: !type:LinearSkillCurve { curveScale: -0.4, curveOffset: 1.0 }
  - type: ThrowInsertKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.25, curveOffset: 0.1 }

- type: entity
  parent: ArcaneTestSkillCurveLow
  id: ArcaneTestSkillCurveHigh
  components:
  - type: BlockFractionKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.2, curveOffset: 0.6 }
  - type: InjectTimeKnowledge
    curve: !type:LinearSkillCurve { curveScale: -0.25, curveOffset: 0.9 }
  - type: ThrowInsertKnowledge
    curve: !type:LinearSkillCurve { curveScale: 0.4, curveOffset: 0.2 }
""";

    [Test]
    public async Task MedicalAndThrowSpeedEventsUseConfiguredSkills()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var skill in new[] { FirstAidCurveSkill, SurgeryCurveSkill })
            {
                var settings = (MedicalTimeKnowledgeComponent) SProtoMan.Index(skill).Components["MedicalTimeKnowledge"].Component;
                var user = SSpawn(Human);
                foreach (var point in new[] { settings.Multipliers.First(), settings.Multipliers.Last() }.Distinct())
                {
                    var before = ReadMedicalTimeMultipliers(user);
                    Learn(user, skill, point.Key);
                    var after = ReadMedicalTimeMultipliers(user);
                    var firstAid = skill == FirstAidCurveSkill;
                    Assert.Multiple(() =>
                    {
                        Assert.That(firstAid ? after.Healing : after.Surgery,
                            Is.EqualTo(point.Value).Within(0.001), $"{skill} at configured level {point.Key}");
                        Assert.That(firstAid ? after.Surgery : after.Healing,
                            Is.EqualTo(firstAid ? before.Surgery : before.Healing).Within(0.001),
                            $"{skill} must not modify the other medical action.");
                    });
                }
            }

            const float speed = 10f;
            const int level = KnowledgeComponent.MaxSkillLevel;
            var thrower = SSpawn(Human);
            Learn(thrower, ThrowingSkill, level);
            var spear = SSpawn(Spear);
            var throwing = new ModifyThrownSpeedEvent(thrower, speed, 2f);
            SEntMan.EventBus.RaiseLocalEvent(spear, ref throwing);
            Assert.That(throwing.BaseThrowSpeed, Is.EqualTo(speed * CommonKnowledgeSystem.SkillMultiplier(level)).Within(0.001));
        });
    }

    private (float Healing, float Surgery) ReadMedicalTimeMultipliers(EntityUid user)
    {
        var healing = new GetHealingTimeMultiplierEvent(1f);
        var surgery = new GetSurgeryTimeMultiplierEvent(1f);
        SEntMan.EventBus.RaiseLocalEvent(user, ref healing);
        SEntMan.EventBus.RaiseLocalEvent(user, ref surgery);
        return (healing.Multiplier, surgery.Multiplier);
    }

    [Test]
    public async Task RelayedSkillEffectsUseTheirConfiguredCurves()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var (prototype, level, blockFactor, injectFactor, insertFactor) in new[]
                     {
                         ("ArcaneTestSkillCurveLow", 2, 0.32f, 0.84f, 0.2f),
                         ("ArcaneTestSkillCurveHigh", 5, 0.8f, 0.65f, 0.6f),
                     })
            {
                var user = SSpawn(Human);
                Learn(user, prototype, level);
                // Standard level-zero units would also multiply these relayed events.
                foreach (var skill in new[] { ShieldCurveSkill, FirstAidCurveSkill, ThrowingSkill })
                    Assert.That(_knowledge.RemoveKnowledge(user, skill, force: true), Is.Not.Null, skill.Id);

                var shield = new GetBlockFractionEvent(user, SSpawn(ShieldItem), 0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref shield);
                var injection = new UserModifyInjectTimeEvent(user, SSpawn(SyringeItem), TimeSpan.FromSeconds(10));
                SEntMan.EventBus.RaiseLocalEvent(user, ref injection);
                var precision = new ModifyThrowInsertChanceEvent(0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref precision);
                Assert.Multiple(() =>
                {
                    Assert.That(shield.Fraction, Is.EqualTo(0.5f * blockFactor).Within(0.001), prototype);
                    Assert.That(injection.Delay.TotalSeconds, Is.EqualTo(10 * injectFactor).Within(0.001), prototype);
                    Assert.That(precision.Chance, Is.EqualTo(0.5f * insertFactor).Within(0.001), prototype);
                });
            }
        });
    }
}
