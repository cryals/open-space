using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Clothing.Systems;
using Content.Server.Zombies;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [SidedDependency(Side.Server)] private readonly SkillModifierSystem _modifiers = null!;
    [SidedDependency(Side.Server)] private readonly OrganChipSystem _chips = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly OutfitSystem _outfit = null!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = null!;
    [SidedDependency(Side.Server)] private readonly NeurodockSystem _neurodocks = null!;
    private static readonly EntProtoId<NeurodockComponent> Shielded = "OrganNeurodockShielded";

    private Entity<KnowledgeComponent> Skill(EntityUid user, EntProtoId id)
        => _knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, id)!.Value;

    private EntityUid Dock(EntityUid user) => _body.GetOrgan(user, NeurodockSystem.Category)!.Value;

    private EntityUid Install(EntityUid user, EntProtoId<OrganChipComponent> id)
    {
        _chips.InstallChip(user, id);
        return SComp<OrganChipContainerComponent>(Dock(user)).Container.ContainedEntities
            .Single(chip => SEntMan.GetComponent<MetaDataComponent>(chip).EntityPrototype!.ID == id.Id);
    }

    private void RemoveChip(EntityUid user, EntityUid chip)
        => Assert.That(_containers.Remove(chip, SComp<OrganChipContainerComponent>(Dock(user)).Container), Is.True);

    [Test]
    public async Task MedicalResistanceRoundsTheGroupedPenaltyUp()
    {
        foreach (var (count, penalty) in new[] { (1, -1), (2, -1), (3, -2) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                _neurodocks.SetStartingDock(user, Shielded);
                _modifiers.SetRoleBonuses(user, new(), new() { [SkillChipDebuffCategory.Medical] = 0.5f });
                EntProtoId<OrganChipComponent>[] ids = ["SkillChipFirstAidT1", "SkillChipSurgeryT2", "SkillChipFirstAidT3"];
                var chips = ids.Take(count).Select(id => Install(user, id)).ToArray();
                foreach (var id in new EntProtoId[] {Shooting, Unarmed, "MeleeWeaponKnowledge"})
                    Assert.That(Skill(user, id).Comp.TemporaryLevel, Is.EqualTo(penalty));
                foreach (var chip in chips)
                    RemoveChip(user, chip);
                Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.Zero);
                foreach (var chip in chips)
                    SDel(chip);
            });
        }
    }

    [Test]
    public async Task FullResistanceCancelsOnlyItsCategory()
    {
        foreach (var (category, chip, penaltySkill) in new[]
                 {
                     (SkillChipDebuffCategory.Engineering, "SkillChipEngineeringT2", "ShootingKnowledge"),
                     (SkillChipDebuffCategory.Combat, "SkillChipShootingT2", "FirstAidKnowledge"),
                 })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                _modifiers.SetRoleBonuses(user, new(), new() { [category] = 1f });
                Install(user, chip);
                Assert.That(Skill(user, penaltySkill).Comp.TemporaryLevel, Is.Zero);
            });
        }
    }

    [Test]
    public async Task DifferentPenaltyCategoriesStayIndependentAndRecomputeWithoutDrift()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            _modifiers.SetRoleBonuses(user, new(), new() { [SkillChipDebuffCategory.Medical] = 0.5f });
            var medical = Install(user, "SkillChipFirstAidT2");
            var engineering = Install(user, "SkillChipEngineeringT1");
            Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.EqualTo(-2));
            for (var i = 0; i < 3; i++)
                _modifiers.RecomputeChipModifiers(user);
            Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.EqualTo(-2));
            RemoveChip(user, medical);
            Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.EqualTo(-1));
            RemoveChip(user, engineering);
            Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.Zero);
            SDel(medical);
            SDel(engineering);
        });
    }

    [Test]
    public async Task PositiveChipsTakeMaximumInsteadOfAdding()
    {
        foreach (var first in new[] { "SkillChipShootingT2", "SkillChipWizardUniversalT3" })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var a = Install(user, first);
                var b = Install(user, "SkillChipShootingT3");
                Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.EqualTo(3));
                RemoveChip(user, b);
                Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.EqualTo(first.Contains("Universal") ? 3 : 2));
                RemoveChip(user, a);
                Assert.That(Skill(user, Shooting).Comp.TemporaryLevel, Is.Zero);
                SDel(a);
                SDel(b);
            });
        }
    }

    [Test]
    public async Task RoleReplacementPreservesLearnedAndAntagonistSlots()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            Learn(user, Shooting, 1);
            _modifiers.SetAntagBonuses(user, new() { [Shooting] = 2 });
            _modifiers.SetRoleBonuses(user, new() { [Shooting] = 2 }, new() { [SkillChipDebuffCategory.Combat] = 1f });
            Assert.That(Skill(user, Shooting).Comp.NetLevel, Is.EqualTo(5));
            _modifiers.SetRoleBonuses(user, new(), new());
            Assert.That(Skill(user, Shooting).Comp.NetLevel, Is.EqualTo(3));
            Assert.That(_knowledge.GetContainer(user)!.Value.Comp.ChipDebuffResistances, Is.Empty);
            _modifiers.SetAntagBonuses(user, new() { [Shooting] = 1 });
            Assert.That(Skill(user, Shooting).Comp.NetLevel, Is.EqualTo(2));
            Assert.That(Skill(user, Shooting).Comp.LearnedLevel, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OutfitSpecialReplacesRoleAndResistance()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            _modifiers.SetAntagBonuses(user, new() { [Shooting] = 1 });
            Assert.That(_outfit.SetOutfit(user, "DoctorGear", doSpecial: true), Is.True);
            Assert.That(Skill(user, "SurgeryKnowledge").Comp.RoleBonus, Is.EqualTo(2));
            Assert.That(_outfit.SetOutfit(user, "CaptainGear", doSpecial: true), Is.True);
            Assert.That(Skill(user, "SurgeryKnowledge").Comp.RoleBonus, Is.Zero);
            Assert.That(_knowledge.GetContainer(user)!.Value.Comp.ChipDebuffResistances, Is.Empty);
            Assert.That(Skill(user, Shooting).Comp.AntagBonus, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task NinjaAndDeathsquadBonusesRespectNegativeRawLevels()
    {
        await Server.WaitPost(() =>
        {
            var ninja = SSpawn(Human);
            _modifiers.SetRoleBonuses(ninja, new() { [Shooting] = -1, ["FirstAidKnowledge"] = 1 }, new());
            _modifiers.SetAntagBonuses(ninja, SkillModifierSystem.MainSkills.ToDictionary(id => id, _ => 2));
            Install(ninja, "SkillChipEngineeringT2");
            Assert.That(Skill(ninja, Shooting).Comp.NetLevel, Is.Zero);
            var squad = SSpawn(Human);
            _modifiers.SetRoleBonuses(squad, SkillModifierSystem.MainSkills.ToDictionary(id => id, _ => 10), new());
            Install(squad, "SkillChipTiderDampener");
            Assert.That(SkillModifierSystem.MainSkills.Select(id => Skill(squad, id).Comp.NetLevel), Is.All.EqualTo(5));
        });
    }

    [Test]
    public async Task ZombificationPreservesHumanKnowledgeAndAntagonistBonus()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            Learn(user, Shooting, 2);
            _modifiers.SetAntagBonuses(user, new() { [Shooting] = 1 });
            _zombies.ZombifyEntity(user);
            Assert.That(Skill(user, Shooting).Comp.LearnedLevel, Is.EqualTo(2));
            Assert.That(Skill(user, Shooting).Comp.AntagBonus, Is.EqualTo(1));
        });
    }
}
