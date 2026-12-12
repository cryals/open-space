using System.Linq;
using Content.Arcane.Shared.Knowledge;
using Content.Server.Humanoid.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId FilledMmi = "MMIFilled";

    [TestCase("BorgChassisGeneric", "EngineeringKnowledge")]
    [TestCase("BorgChassisEngineer", "EngineeringKnowledge")]
    [TestCase("BorgChassisMining", "ShootingKnowledge")]
    [TestCase("BorgChassisJanitor", "ThrowingKnowledge")]
    [TestCase("BorgChassisService", "ThrowingKnowledge")]
    [TestCase("BorgChassisMedical", "SurgeryKnowledge")]
    [TestCase("XenoborgEngiPrinted", "EngineeringKnowledge")]
    [TestCase("XenoborgScoutPrinted", "")]
    [TestCase("XenoborgStealthPrinted", "")]
    [TestCase("XenoborgHeavyPrinted", "")]
    public async Task ChassisGiveExactlyTheirConfiguredSkills(string prototype, string core)
    {
        await Server.WaitPost(() =>
        {
            var borg = SSpawn(prototype);
            var chassis = SComp<BorgChassisComponent>(borg);
            if (chassis.BrainEntity is { } empty)
                Assert.That(_containers.Remove(empty, chassis.BrainContainer), Is.True);
            var mmi = SSpawn(FilledMmi);
            Assert.That(_containers.Insert(mmi, chassis.BrainContainer), Is.True);
            foreach (var skill in SkillModifierSystem.MainSkills)
            {
                var medical = prototype == "BorgChassisMedical" && skill == "FirstAidKnowledge";
                Assert.That(Skill(borg, skill).Comp.NetLevel, Is.EqualTo(skill.Id == core || medical ? 5 : 2),
                    $"{prototype}: {skill}");
            }
        });
    }

    [TestCase("NanoTrasenERTLeader", 2)]
    [TestCase("NanoTrasenERTMedical", 2)]
    [TestCase("NanoTrasenERTLeaderGamma", 3)]
    [TestCase("NanoTrasenERTMedicalGamma", 3)]
    public async Task RandomHumanoidErtAppliesJobSkillsAndThreeChipsBeforeGammaOverride(string settings, int bonus)
    {
        await Server.WaitPost(() =>
        {
            var mob = SEntMan.System<RandomHumanoidSystem>().SpawnRandomHumanoid(settings, EntityCoordinates.Invalid, "ERT skill test");
            Assert.That(SkillModifierSystem.MainSkills.Select(id => Skill(mob, id).Comp.RoleBonus), Is.All.EqualTo(bonus));
            var brain = _knowledge.GetContainer(mob)!.Value;
            Assert.That(SComp<OrganChipContainerComponent>(brain).Limit, Is.EqualTo(3));
            Assert.That(SComp<OrganChipContainerComponent>(brain).Container.ContainedEntities, Has.Count.EqualTo(3));
            Assert.That(brain.Comp.ChipDebuffResistances, Has.Count.EqualTo(1));
            SDel(mob);
        });
    }
}
