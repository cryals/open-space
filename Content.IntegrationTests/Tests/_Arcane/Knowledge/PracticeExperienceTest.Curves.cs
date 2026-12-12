using Content.Arcane.Common.Medical.Skills;
using Content.Trauma.Common.Chemistry;
using Content.Trauma.Common.Knowledge;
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

    [Test]
    public async Task ShieldMedicalAndThrowSpeedEventsRespectEveryLevel()
    {
        foreach (var (level, effectiveness, delay, blockFraction) in new[]
                 {
                     (0, 0.8f, 1.2f, 0f),
                     (2, 1f, 1f, 0.2f),
                     (5, 1.3f, 0.7f, 0.5f),
                 })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                Learn(user, ShieldCurveSkill, level);
                Learn(user, FirstAidCurveSkill, level);
                Learn(user, SurgeryCurveSkill, level);
                Learn(user, ThrowingSkill, level);

                var shield = new GetBlockFractionEvent(user, SSpawn(ShieldItem), 0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref shield);
                var injection = new UserModifyInjectTimeEvent(user, SSpawn(SyringeItem), TimeSpan.FromSeconds(10));
                SEntMan.EventBus.RaiseLocalEvent(user, ref injection);
                var healing = new GetHealingTimeMultiplierEvent(1f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref healing);
                var surgery = new GetSurgeryTimeMultiplierEvent(1f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref surgery);
                var spear = SSpawn(Spear);
                var throwing = new ModifyThrownSpeedEvent(user, 10f, 2f);
                SEntMan.EventBus.RaiseLocalEvent(spear, ref throwing);
                var precision = new ModifyThrowInsertChanceEvent(0.5f);
                SEntMan.EventBus.RaiseLocalEvent(user, ref precision);

                Assert.Multiple(() =>
                {
                    Assert.That(shield.Fraction, Is.EqualTo(blockFraction).Within(0.001), "Shield fraction");
                    Assert.That(injection.Delay.TotalSeconds, Is.EqualTo(10 * delay).Within(0.001), "Injection duration");
                    Assert.That(healing.Multiplier, Is.EqualTo(delay).Within(0.001), "Healing duration");
                    Assert.That(surgery.Multiplier, Is.EqualTo(delay).Within(0.001), "Surgery duration");
                    Assert.That(throwing.BaseThrowSpeed, Is.EqualTo(10 * effectiveness).Within(0.001), "Throw speed");
                    Assert.That(precision.Chance, Is.EqualTo(0.5f * effectiveness).Within(0.001), "Throw insertion precision");
                });
            });
        }
    }
}
