using System.Collections.Generic;
using Content.Arcane.Shared.Knowledge;
using Content.Factory.Common.Construction;
using Content.Shared.EntityEffects;
using Content.Shared.Roles;
using Content.Trauma.Shared.EntityEffects;
using Content.Trauma.Shared.MartialArts;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [Test]
    public async Task RecomputePreservesEffectBonusesAndPartialNonCombatLearning()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            EntProtoId bananium = "BananiumKnowledge";
            Learn(user, bananium);
            Skill(user, bananium).Comp.Experience = 5;
            var effects = SEntMan.System<SharedEntityEffectsSystem>();
            effects.ApplyEffect(user, new GrantTemporarySkills { Skills = new Dictionary<EntProtoId, int> { [MeleeWeapon] = 1 } });
            _modifiers.RecomputeChipModifiers(user);
            Assert.That(Skill(user, MeleeWeapon).Comp.NetLevel, Is.EqualTo(1));
            Assert.That(Skill(user, bananium).Comp.Experience, Is.EqualTo(5));
            effects.ApplyEffect(user, new RemoveTemporarySkills { Skills = new Dictionary<EntProtoId, int> { [MeleeWeapon] = 1 } });
            Assert.That(Skill(user, MeleeWeapon).Comp.EquipmentLevel, Is.Zero);
        });
    }

    [Test]
    public async Task ConstructionWithoutTheoryTrainsEngineeringAndArachnidsKeepWebCrafting()
    {
        await Server.WaitPost(() =>
        {
            foreach (var combo in SProtoMan.EnumeratePrototypes<ComboPrototype>())
            {
                Assert.That(combo.LevelRequired, Is.InRange(0, 5), combo.ID);
                Assert.That(combo.LevelExceeded, Is.InRange(-1, 5), combo.ID);
            }
            var user = SSpawn(Human);
            Learn(user, Engineering);
            var ev = new ConstructedEvent(user, "Computer");
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            Assert.That(Experience(user, Engineering), Is.EqualTo(10));
            EntProtoId arachnid = "MobArachnid";
            EntProtoId web = "SpiderCraftKnowledge";
            var spider = SSpawn(arachnid);
            Assert.That(Skill(spider, web).Comp.NetLevel, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task AntagonistRoleAndEffectGrantsShareOneReversibleBonusSlot()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            Learn(user, Shooting, 1);
            var mind = _minds.CreateMind(null, "skill role lifecycle");
            _minds.TransferTo(mind, user);
            var roles = SEntMan.System<SharedRoleSystem>();
            EntProtoId traitor = "MindRoleTraitor";
            roles.MindAddRole(mind, traitor, silent: true);
            Assert.That(Skill(user, Shooting).Comp.AntagBonus, Is.EqualTo(1));
            var effects = SEntMan.System<SharedEntityEffectsSystem>();
            foreach (var (name, bonus) in new[]
                     {
                         ("WizardSkills", 2), ("InsurgentSkills", 2), ("HereticSkills", 1),
                         ("ChangelingSkills", 1), ("TraitorSkills", 1),
                     })
            {
                var grant = SProtoMan.Index<EntityEffectPrototype>(name).Effects;
                effects.ApplyEffects(user, grant);
                effects.ApplyEffects(user, grant);
                foreach (var id in SkillModifierSystem.MainSkills)
                {
                    Assert.That(Skill(user, id).Comp.AntagBonus, Is.EqualTo(bonus), name);
                    Assert.That(Skill(user, id).Comp.LearnedLevel, Is.EqualTo(id == Shooting ? 1 : 0), name);
                }
            }
            Assert.That(roles.MindRemoveRole<AntagSkillBonusComponent>(mind), Is.True);
            foreach (var id in SkillModifierSystem.MainSkills)
                Assert.That(Skill(user, id).Comp.AntagBonus, Is.Zero);
            Assert.That(Skill(user, Shooting).Comp.LearnedLevel, Is.EqualTo(1));
            _minds.TransferTo(mind, null, createGhost: false);
            SDel(user);
            SDel(mind);
        });
    }
}
