using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane;

[TestFixture]
public sealed class SkillScaleTest
{
    [TestCase(0, 40)]
    [TestCase(1, 60)]
    [TestCase(2, 90)]
    [TestCase(3, 135)]
    [TestCase(4, 200)]
    public void NextLevelUsesItsDeterministicThreshold(int level, int threshold)
        => Assert.That(KnowledgeComponent.ExperienceThreshold(level), Is.EqualTo(threshold));

    [TestCase(0, 0.8f, 1.2f)]
    [TestCase(1, 0.9f, 1.1f)]
    [TestCase(2, 1f, 1f)]
    [TestCase(3, 1.1f, 0.9f)]
    [TestCase(4, 1.2f, 0.8f)]
    [TestCase(5, 1.3f, 0.7f)]
    public void CurvesUseFiveLevelsWithNeutralTwo(int level, float bonus, float penalty)
    {
        var curve = new LinearSkillCurve { CurveScale = 0.5f, CurveOffset = 0.8f };
        Assert.Multiple(() =>
        {
            Assert.That(curve.GetCurve(level), Is.EqualTo(bonus).Within(0.00001f));
            Assert.That(CommonKnowledgeSystem.SkillMultiplier(level), Is.EqualTo(bonus).Within(0.00001f));
            Assert.That(CommonKnowledgeSystem.SkillPenaltyMultiplier(level), Is.EqualTo(penalty).Within(0.00001f));
        });
    }

    [Test]
    public void RawBonusesAreClampedOnlyWhenComputingEffectiveLevel()
    {
        var skill = new KnowledgeComponent { RoleBonus = 10, TemporaryLevel = -5 };
        Assert.That(skill.NetLevel, Is.EqualTo(5));
        skill.RoleBonus = -1;
        skill.AntagBonus = 2;
        skill.TemporaryLevel = -1;
        Assert.That(skill.NetLevel, Is.Zero);
        skill.MaxLevel = 2;
        skill.LearnedLevel = 2;
        skill.EquipmentLevel = 2;
        Assert.That(skill.NetLevel, Is.EqualTo(2));
    }
}
