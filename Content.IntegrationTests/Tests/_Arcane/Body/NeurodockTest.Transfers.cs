using Content.Arcane.Shared.Knowledge;
using Content.Goobstation.Shared.Autosurgeon;
using Content.Shared.Buckle;
using Content.Shared.Body;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Body.Chips;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    [Test]
    public async Task TransplantedBrainUsesTheNewBodyDockAndKeepsItsOwnMentalBonuses()
    {
        await Server.WaitAssertion(() =>
        {
            var a = SSpawn("MobHuman");
            var b = SSpawn("MobHuman");
            var brainA = _knowledge.GetContainer(a)!.Value;
            var brainB = _knowledge.GetContainer(b)!.Value;
            _knowledge.EnsureKnowledge(brainA, Shooting, 2);
            Server.System<SkillModifierSystem>().SetRoleBonuses(a, new() { [Shooting] = 1 },
                new() { [SkillChipDebuffCategory.Medical] = 0.5f });
            var chipA = Install(a, "SkillChipShootingT3");
            var chipB = Install(b, "SkillChipFirstAidT2");
            var dockA = Dock(a);
            var dockB = Dock(b);
            Assert.That(_body.RemoveOrgan(a, brainA.Owner), Is.True);
            Assert.That(_knowledge.GetKnowledge(brainA, Shooting)!.Value.Comp.TemporaryLevel, Is.Zero);
            Assert.That(_body.RemoveOrgan(b, brainB.Owner), Is.True);
            Assert.That(_body.InsertOrgan(b, brainA.Owner), Is.True);
            var shooting = _knowledge.GetKnowledge(brainA, Shooting)!.Value.Comp;
            Assert.That(_knowledge.GetContainer(b)?.Owner, Is.EqualTo(brainA.Owner));
            Assert.That(shooting.LearnedLevel, Is.EqualTo(2));
            Assert.That(shooting.RoleBonus, Is.EqualTo(1));
            Assert.That(shooting.TemporaryLevel, Is.EqualTo(-1));
            Assert.That(Chips(dockA).Container.ContainedEntities, Does.Contain(chipA));
            Assert.That(Chips(dockB).Container.ContainedEntities, Does.Contain(chipB));
            Assert.That(_body.RemoveOrgan(b, dockB), Is.True);
            Assert.That(shooting.TemporaryLevel, Is.Zero);
            Assert.That(_body.RemoveOrgan(a, dockA), Is.True);
            Assert.That(_body.InsertOrgan(b, dockA), Is.True);
            Assert.That(shooting.TemporaryLevel, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task RealUplinkAutosurgeonInstallsShieldedDockAndEjectsOccupiedDockIntact()
    {
        foreach (var prototype in new[] { "MobHuman", "MobSlimePerson" })
        {
            var map = await Pair.CreateTestMap();
            EntityUid body = default, oldDock = default, chip = default, autosurgeon = default;
            await Server.WaitAssertion(() =>
            {
                body = SSpawnAtPosition(prototype, map.GridCoords);
                oldDock = Dock(body);
                chip = Install(body, "SkillChipShootingT2");
                autosurgeon = SSpawnAtPosition("AutosurgeonNeurodockShielded", map.GridCoords);
                SComp<AutoSurgeonComponent>(autosurgeon).DoAfterTime = TimeSpan.FromSeconds(0.1);
                Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(body, null, autosurgeon), Is.True);
            });
            await Pair.RunTicksSync(30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<AutoSurgeonComponent>(autosurgeon).Used, Is.True);
                Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo("OrganNeurodockShielded"));
                Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
                Assert.That(Chips(Dock(body)).Container.Count, Is.Zero);
                Assert.That(_body.GetBody(oldDock), Is.Null);
                Assert.That(Chips(oldDock).Container.ContainedEntities, Does.Contain(chip));
                Assert.That(Bonus(body), Is.Zero);
            });
        }
    }

    [Test]
    public async Task UplinkAutosurgeonRemainsUsableWhenTheHeadIsMissing()
    {
        foreach (var missingAtStart in new[] { true, false })
        {
            var map = await Pair.CreateTestMap();
            EntityUid body = default, autosurgeon = default;
            await Server.WaitAssertion(() =>
            {
                body = SSpawnAtPosition("MobHuman", map.GridCoords);
                var head = _body.GetOrgan(body, "Head")!.Value;
                autosurgeon = SSpawnAtPosition("AutosurgeonNeurodockShielded", map.GridCoords);
                SComp<AutoSurgeonComponent>(autosurgeon).DoAfterTime = TimeSpan.FromSeconds(0.1);
                if (missingAtStart)
                    Assert.That(_body.RemoveOrgan(body, head), Is.True);
                Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(body, null, autosurgeon), Is.True);
                if (!missingAtStart)
                    Assert.That(_body.RemoveOrgan(body, head), Is.True);
            });
            await Pair.RunTicksSync(30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<AutoSurgeonComponent>(autosurgeon).Used, Is.False);
                Server.System<SharedBuckleSystem>().Unbuckle(body, null);
                body = SSpawnAtPosition("MobHuman", map.GridCoords);
                Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(body, null, autosurgeon), Is.True);
            });
            await Pair.RunTicksSync(30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<AutoSurgeonComponent>(autosurgeon).Used, Is.True);
                Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo(Shielded.Id));
            });
        }
    }

    [Test]
    public async Task InternalDockDoesNotPreventAHeadFromBeingAnExtremity()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SSpawn("MobHuman");
            var head = _body.GetOrgan(body, "Head")!.Value;
            Assert.That(_body.IsExtremity(head), Is.True,
                "Internal implants must not change the remaining head's damage-selection category.");
            var external = SSpawn("OrganHumanHandLeft");
            var relation = Server.System<OrganRelationSystem>();
            relation.Relate(head, external);
            Assert.That(_body.IsExtremity(head), Is.False,
                "An external child must still prevent the parent from being an extremity.");
            relation.Orphan(external);
            Assert.That(_body.IsExtremity(head), Is.True);
        });
    }
}
