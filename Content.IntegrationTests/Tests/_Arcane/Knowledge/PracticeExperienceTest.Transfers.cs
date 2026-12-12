using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cloning;
using Content.Server.Cloning.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared.Body;
using Content.Shared.Magic.Events;
using Content.Shared.Mind;
using Content.Shared.Polymorph;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = null!;
    [SidedDependency(Side.Server)] private readonly CloningSystem _cloning = null!;

    private static readonly EntProtoId Mmi = "MMI";
    private static readonly EntProtoId Chassis = "BorgChassisGeneric";
    private static readonly EntProtoId MindSwap = "ActionMindSwap";
    private static readonly ProtoId<PolymorphPrototype> Bananaman = "Bananamen";

    [Test]
    public async Task PolymorphTransfersMentalSkillsWithoutKeepingDuplicateNativeUnits()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            Learn(user, Shooting, 2);
            Skill(user, Shooting).Comp.Experience = 17;
            _modifiers.SetRoleBonuses(user, new() { [Shooting] = 1 }, new() { [SkillChipDebuffCategory.Medical] = 0.5f });
            _modifiers.SetAntagBonuses(user, new() { [Shooting] = 1 });
            var transformed = SEntMan.System<PolymorphSystem>().PolymorphEntity(user, Bananaman);
            Assert.That(transformed, Is.Not.Null);
            var target = transformed!.Value;
            var brain = _knowledge.GetContainer(target)!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(Skill(target, Shooting).Comp.LearnedLevel, Is.EqualTo(2));
                Assert.That(Skill(target, Shooting).Comp.Experience, Is.EqualTo(17));
                Assert.That(Skill(target, Shooting).Comp.RoleBonus, Is.EqualTo(1));
                Assert.That(Skill(target, Shooting).Comp.AntagBonus, Is.EqualTo(1));
                Assert.That(brain.Comp.Container!.ContainedEntities, Has.Count.EqualTo(brain.Comp.KnowledgeDict.Count));
                Assert.That(brain.Comp.ChipDebuffResistances[SkillChipDebuffCategory.Medical], Is.EqualTo(0.5f));
            });
            SDel(target);
        });
    }

    [TestCase("MobHuman")]
    [TestCase("MobSlimePerson")]
    public async Task CloningBodyEventCopiesMentalSlotsButNotPhysicalChips(string prototype)
    {
        await Server.WaitPost(() =>
        {
            var source = SSpawn(prototype);
            var skill = _knowledge.EnsureKnowledge(_knowledge.GetContainer(source)!.Value, Shooting, 2)!.Value;
            skill.Comp.Experience = 23;
            _modifiers.SetRoleBonuses(source, new() { [Shooting] = 1 }, new() { [SkillChipDebuffCategory.Medical] = 0.5f });
            _modifiers.SetAntagBonuses(source, new() { [Shooting] = 1 });
            var chip = Install(source, "SkillChipShootingT3");
            var mind = _minds.CreateMind(null, "skill clone test");
            _minds.TransferTo(mind, source);
            ProtoId<Content.Shared.Cloning.CloningSettingsPrototype> settings = "CloningPod";
            Assert.That(_cloning.TryCloning(source, null, settings, out var clone), Is.True);
            var copy = clone!.Value;
            SEntMan.AddComponent<BeingClonedComponent>(copy).Original = source;
            // This emits TransferredToCloneEvent on the original body through CloningPodSystem.
            _minds.TransferTo(mind, copy);
            var brain = _knowledge.GetContainer(copy)!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(Skill(copy, Shooting).Comp.LearnedLevel, Is.EqualTo(2));
                Assert.That(Skill(copy, Shooting).Comp.Experience, Is.EqualTo(23));
                Assert.That(Skill(copy, Shooting).Comp.RoleBonus, Is.EqualTo(1));
                Assert.That(Skill(copy, Shooting).Comp.AntagBonus, Is.EqualTo(1));
                Assert.That(Skill(copy, Shooting).Comp.TemporaryLevel, Is.Zero);
                Assert.That(brain.Comp.ChipDebuffResistances[SkillChipDebuffCategory.Medical], Is.EqualTo(0.5f));
                Assert.That(SComp<OrganChipContainerComponent>(brain).Container.ContainedEntities, Is.Empty);
                Assert.That(SComp<OrganChipContainerComponent>(brain).Limit, Is.EqualTo(2));
                Assert.That(SComp<OrganChipContainerComponent>(_knowledge.GetContainer(source)!.Value).Container.ContainedEntities, Does.Contain(chip));
            });
            _minds.TransferTo(mind, null, createGhost: false);
            SDel(source);
            SDel(copy);
            SDel(mind);
        });
    }

    [Test]
    public async Task ExtractedMmiKeepsBrainChipsAndLosesOnlyChassisGrants()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var brain = _knowledge.GetContainer(user)!.Value;
            Learn(user, Shooting, 1);
            var chip = Install(user, "SkillChipShootingT2");
            _modifiers.SetRoleBonuses(user, new() { [Shooting] = 1 }, new());
            var mmi = SSpawn(Mmi);
            var borg = SSpawn(Chassis);
            var mind = _minds.CreateMind(null, "MMI skill test");
            _minds.TransferTo(mind, user);
            Assert.That(_body.RemoveOrgan(user, brain.Owner), Is.True);
            Assert.That(_containers.Insert(brain.Owner, SComp<MMIComponent>(mmi).BrainSlot.ContainerSlot!), Is.True);
            Assert.That(_knowledge.GetContainer(mmi)?.Owner, Is.EqualTo(brain.Owner));
            Assert.That(Skill(mmi, Shooting).Comp.NetLevel, Is.EqualTo(4));
            var chassis = SComp<BorgChassisComponent>(borg);
            Assert.That(_containers.Insert(mmi, chassis.BrainContainer), Is.True);
            Assert.That(_knowledge.GetContainer(borg)?.Owner, Is.EqualTo(brain.Owner));
            Assert.That(Skill(borg, Shooting).Comp.NetLevel, Is.EqualTo(5));
            Assert.That(_containers.Remove(mmi, chassis.BrainContainer), Is.True);
            Assert.That(_knowledge.GetContainer(borg), Is.Null);
            Assert.That(_knowledge.GetContainer(mmi)?.Owner, Is.EqualTo(brain.Owner));
            Assert.That(Skill(mmi, Shooting).Comp.NetLevel, Is.EqualTo(4));
            Assert.That(Skill(mmi, Shooting).Comp.EquipmentLevel, Is.Zero);
            Assert.That(SComp<OrganChipContainerComponent>(brain).Container.ContainedEntities, Does.Contain(chip));
            RemoveChip(mmi, chip);
            Assert.That(Skill(mmi, Shooting).Comp.NetLevel, Is.EqualTo(2));
            SDel(chip);
            _minds.TransferTo(mind, null, createGhost: false);
            SDel(user);
            SDel(borg);
            SDel(mmi);
            SDel(mind);
        });
    }

    [Test]
    public async Task RealMindSwapExchangesMentalStateSymmetricallyWithPhysicalChipsStayingPut()
    {
        await Server.WaitPost(() =>
        {
            var a = SSpawn(Human);
            var b = SSpawn(Human);
            Learn(a, Shooting, 1);
            Learn(b, Shooting, 2);
            Skill(a, Shooting).Comp.Experience = 7;
            Skill(b, Shooting).Comp.Experience = 19;
            _modifiers.SetRoleBonuses(a, new() { [Shooting] = -1 }, new() { [SkillChipDebuffCategory.Medical] = 1 });
            _modifiers.SetRoleBonuses(b, new() { [Shooting] = 1 }, new());
            _modifiers.SetAntagBonuses(a, new() { [Shooting] = 2 });
            _modifiers.SetAntagBonuses(b, new() { [Shooting] = 1 });
            var art = _knowledge.EnsureKnowledge(_knowledge.GetContainer(a)!.Value, Capoeira, 3)!.Value;
            _knowledge.ChangeMartialArts(_knowledge.GetContainer(a)!.Value, a, art);
            var chipA = Install(a, "SkillChipFirstAidT2");
            var chipB = Install(b, "SkillChipShootingT2");
            var mindA = _minds.CreateMind(null, "swap A");
            var mindB = _minds.CreateMind(null, "swap B");
            _minds.TransferTo(mindA, a);
            _minds.TransferTo(mindB, b);
            var action = SSpawn(MindSwap);
            for (var pass = 0; pass < 2; pass++)
            {
                var spell = new MindSwapSpellEvent { Action = action, Performer = a, Target = b };
                SEntMan.EventBus.RaiseEvent(EventSource.Local, spell);
                Assert.That(spell.Handled, Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(Skill(a, Shooting).Comp.LearnedLevel, Is.EqualTo(pass == 0 ? 2 : 1));
                    Assert.That(Skill(a, Shooting).Comp.Experience, Is.EqualTo(pass == 0 ? 19 : 7));
                    Assert.That(Skill(b, Shooting).Comp.LearnedLevel, Is.EqualTo(pass == 0 ? 1 : 2));
                    Assert.That(Skill(b, Shooting).Comp.Experience, Is.EqualTo(pass == 0 ? 7 : 19));
                    Assert.That(Skill(a, Shooting).Comp.RoleBonus, Is.EqualTo(pass == 0 ? 1 : -1));
                    Assert.That(Skill(a, Shooting).Comp.AntagBonus, Is.EqualTo(pass == 0 ? 1 : 2));
                    Assert.That(Skill(a, Shooting).Comp.TemporaryLevel, Is.EqualTo(pass == 0 ? -1 : 0));
                    Assert.That(Skill(b, Shooting).Comp.TemporaryLevel, Is.EqualTo(2));
                    Assert.That(SComp<OrganChipContainerComponent>(_knowledge.GetContainer(a)!.Value).Container.ContainedEntities, Does.Contain(chipA));
                    Assert.That(SComp<OrganChipContainerComponent>(_knowledge.GetContainer(b)!.Value).Container.ContainedEntities, Does.Contain(chipB));
                    Assert.That(_knowledge.GetContainer(pass == 0 ? b : a)!.Value.Comp.ActiveMartialArt, Is.Not.Null);
                });
            }
            _minds.TransferTo(mindA, null, createGhost: false);
            _minds.TransferTo(mindB, null, createGhost: false);
            SDel(a);
            SDel(b);
            SDel(mindA);
            SDel(mindB);
        });
    }
}
