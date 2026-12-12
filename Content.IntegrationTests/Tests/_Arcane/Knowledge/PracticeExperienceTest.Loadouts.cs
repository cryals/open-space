using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.Server.Humanoid.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    private static readonly EntProtoId FilledMmi = "MMIFilled";

    [Test]
    public async Task ChassisGiveExactlyTheirConfiguredSkills()
    {
        foreach (var (prototype, core) in new[]
                 {
                     ("BorgChassisGeneric", "EngineeringKnowledge"),
                     ("BorgChassisEngineer", "EngineeringKnowledge"),
                     ("BorgChassisMining", "ShootingKnowledge"),
                     ("BorgChassisJanitor", "ThrowingKnowledge"),
                     ("BorgChassisService", "ThrowingKnowledge"),
                     ("BorgChassisMedical", "SurgeryKnowledge"),
                     ("XenoborgEngiPrinted", "EngineeringKnowledge"),
                     ("XenoborgScoutPrinted", ""),
                     ("XenoborgStealthPrinted", ""),
                     ("XenoborgHeavyPrinted", ""),
                 })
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
    }

    [Test]
    public async Task RandomHumanoidErtAppliesJobSkillsAndThreeChipsBeforeGammaOverride()
    {
        foreach (var (settings, bonus) in new[]
                 {
                     ("NanoTrasenERTLeader", 2),
                     ("NanoTrasenERTMedical", 2),
                     ("NanoTrasenERTLeaderGamma", 3),
                     ("NanoTrasenERTMedicalGamma", 3),
                 })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var mob = SEntMan.System<RandomHumanoidSystem>().SpawnRandomHumanoid(settings, map.GridCoords, "ERT skill test");
                Assert.That(SkillModifierSystem.MainSkills.Select(id => Skill(mob, id).Comp.RoleBonus), Is.All.EqualTo(bonus));
                var brain = _knowledge.GetContainer(mob)!.Value;
                var dock = Dock(mob);
                Assert.That(SComp<MetaDataComponent>(dock).EntityPrototype!.ID, Is.EqualTo("OrganNeurodockShielded"));
                Assert.That(SComp<OrganChipContainerComponent>(dock).Limit, Is.EqualTo(3));
                Assert.That(SComp<OrganChipContainerComponent>(dock).Container.ContainedEntities, Has.Count.EqualTo(3));
                Assert.That(brain.Comp.ChipDebuffResistances, Has.Count.EqualTo(1));
                EntProtoId<NeurodockComponent> experimental = "OrganNeurodockExperimental";
                var operated = _neurodocks.SetStartingDock(mob, experimental)!.Value;
                var chip = Install(mob, "SkillChipShootingT1");
                _modifiers.SetRoleBonuses(mob, new() { [Shooting] = 4 }, new());
                Assert.That(_outfit.SetOutfit(mob, "ERTLeaderGear", doSpecial: false), Is.True);
                Assert.That(Dock(mob), Is.EqualTo(operated));
                Assert.That(SComp<OrganChipContainerComponent>(operated).Container.ContainedEntities, Is.EqualTo(new[] { chip }));
                Assert.That(Skill(mob, Shooting).Comp.RoleBonus, Is.EqualTo(4));
                Assert.That(_body.RemoveOrgan(mob, operated), Is.True);
                Assert.That(_outfit.SetOutfit(mob, "ERTLeaderGear", doSpecial: false), Is.True);
                Assert.That(_body.GetOrgan(mob, NeurodockSystem.Category), Is.Null,
                    "Changing clothes must not recreate a surgically removed dock.");
                Assert.That(SComp<OrganChipContainerComponent>(operated).Container.ContainedEntities, Is.EqualTo(new[] { chip }));
                Assert.That(Skill(mob, Shooting).Comp.RoleBonus, Is.EqualTo(4));
                SDel(mob);
            });
        }
    }


}
