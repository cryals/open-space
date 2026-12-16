using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId ThrowingSkill = "ThrowingKnowledge";
    private static readonly EntProtoId Spear = "Spear";
    private static readonly EntProtoId ThrowingStar = "ThrowingStar";

    [Test]
    public async Task ThrownHitDamageUsesTheStandardSkillCurve()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            const int neutralLevel = KnowledgeComponent.NeutralSkillLevel;
            const int minimum = KnowledgeComponent.MinSkillLevel;
            const int maximum = KnowledgeComponent.MaxSkillLevel;
            var trainedMultiplier = CommonKnowledgeSystem.SkillMultiplier(maximum);
            var neutral = HitAtLevel(Spear, neutralLevel).Damage;
            Assert.That(neutral, Is.GreaterThan(0));
            Assert.That(HitAtLevel(Spear, minimum).Damage,
                Is.EqualTo(neutral * CommonKnowledgeSystem.SkillMultiplier(minimum)).Within(0.02f));
            Assert.That(HitAtLevel(Spear, maximum).Damage, Is.EqualTo(neutral * trainedMultiplier).Within(0.02f));

            // Collision and embedding add different stamina costs, neither scaled by throwing skill.
            foreach (var embed in new[] { false, true })
            {
                var baseline = HitAtLevel(ThrowingStar, neutralLevel, embed);
                var trained = HitAtLevel(ThrowingStar, maximum, embed);
                Assert.Multiple(() =>
                {
                    Assert.That(baseline.Damage, Is.GreaterThan(0));
                    Assert.That(trained.Damage, Is.EqualTo(baseline.Damage * trainedMultiplier).Within(0.02f));
                    Assert.That(baseline.Embedded, Is.EqualTo(embed));
                    Assert.That(trained.Embedded, Is.EqualTo(embed));
                    Assert.That(baseline.Stamina, Is.EqualTo(baseline.ExpectedStamina).Within(0.02f));
                    Assert.That(trained.Stamina, Is.EqualTo(trained.ExpectedStamina).Within(0.02f));
                });
            }

            (float Damage, float Stamina, float ExpectedStamina, bool Embedded) HitAtLevel(
                EntProtoId projectile, int learned, bool embed = false)
            {
                var user = SSpawnAtPosition(Human, map.GridCoords);
                Learn(user, ThrowingSkill, learned);
                var target = SSpawnAtPosition(Human, map.GridCoords);
                var item = SSpawnAtPosition(projectile, map.GridCoords);
                var expectedStamina = 0f;
                EmbeddableProjectileComponent embedding = null;
                if (projectile == ThrowingStar)
                {
                    embedding = SComp<EmbeddableProjectileComponent>(item);
                    embedding.EmbedOnThrow = embed;
                    var collision = SComp<StaminaDamageOnCollideComponent>(item).Damage;
                    var embedded = SComp<StaminaDamageOnEmbedComponent>(item).Damage;
                    Assert.That(collision, Is.GreaterThan(0f));
                    Assert.That(embedded, Is.GreaterThan(0f));
                    expectedStamina = collision + (embed ? embedded : 0f);
                }

                var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(item);
                thrown.Thrower = user;
                var damage = SEntMan.System<DamageableSystem>();
                var before = damage.GetTotalDamage(target).Float();
                var hit = new ThrowDoHitEvent(item, target, thrown);
                SEntMan.EventBus.RaiseLocalEvent(item, ref hit);
                return (damage.GetTotalDamage(target).Float() - before, _stamina.GetStaminaDamage(target),
                    expectedStamina, embedding?.EmbeddedIntoUid == target);
            }
        });
    }
}
