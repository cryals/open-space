using Content.Shared.Damage.Systems;
using Content.Shared.Throwing;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId ThrowingSkill = "ThrowingKnowledge";
    private static readonly EntProtoId Spear = "Spear";
    private static readonly EntProtoId ThrowingStar = "ThrowingStar";

    [Test]
    public async Task ThrownHitDamageUsesTheStandardSkillCurve()
    {
        foreach (var (level, multiplier) in new[] { (0, 0.8f), (2, 1f), (5, 1.3f) })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitPost(() =>
            {
                float HitAtLevel(int learned)
                {
                    var user = SSpawnAtPosition(Human, map.GridCoords);
                    Learn(user, ThrowingSkill, learned);
                    var target = SSpawnAtPosition(Human, map.GridCoords);
                    var spear = SSpawnAtPosition(Spear, map.GridCoords);
                    var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(spear);
                    thrown.Thrower = user;
                    var damage = SEntMan.System<DamageableSystem>();
                    var before = damage.GetTotalDamage(target).Float();
                    var hit = new ThrowDoHitEvent(spear, target, thrown);
                    SEntMan.EventBus.RaiseLocalEvent(spear, ref hit);
                    return damage.GetTotalDamage(target).Float() - before;
                }

                var neutral = HitAtLevel(2);
                Assert.That(neutral, Is.GreaterThan(0));
                Assert.That(HitAtLevel(level), Is.EqualTo(neutral * multiplier).Within(0.02f));
            });
        }
    }

    [Test]
    public async Task ThrowingStarScalesRegularDamageButKeepsItsConfiguredStamina()
    {
        foreach (var (level, multiplier) in new[] { (0, 0.8f), (2, 1f), (5, 1.3f) })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitPost(() =>
            {
                (float Damage, float Stamina) HitAtLevel(int learned)
                {
                    var user = SSpawnAtPosition(Human, map.GridCoords);
                    Learn(user, ThrowingSkill, learned);
                    var target = SSpawnAtPosition(Human, map.GridCoords);
                    var star = SSpawnAtPosition(ThrowingStar, map.GridCoords);
                    var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(star);
                    thrown.Thrower = user;
                    var damage = SEntMan.System<DamageableSystem>();
                    var before = damage.GetTotalDamage(target).Float();
                    var hit = new ThrowDoHitEvent(star, target, thrown);
                    SEntMan.EventBus.RaiseLocalEvent(star, ref hit);
                    return (damage.GetTotalDamage(target).Float() - before, _stamina.GetStaminaDamage(target));
                }

                var neutral = HitAtLevel(2);
                var actual = HitAtLevel(level);
                Assert.Multiple(() =>
                {
                    Assert.That(neutral.Damage, Is.GreaterThan(0));
                    Assert.That(actual.Damage, Is.EqualTo(neutral.Damage * multiplier).Within(0.02f));
                    // ThrowingStar has 45 collision stamina damage and 10 more if it embeds.
                    Assert.That(neutral.Stamina, Is.EqualTo(45f).Or.EqualTo(55f));
                    Assert.That(actual.Stamina, Is.EqualTo(45f).Or.EqualTo(55f));
                });
            });
        }
    }
}
