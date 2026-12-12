using System.Collections.Generic;
using Content.Arcane.Shared.Body;
using Content.Shared.Body;
using Content.Shared.Explosion.Components;
using Content.Shared.Whitelist;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    [Test]
    public async Task AlienDockAcceptsAnAlienAndDetonatesOnHumanImplantation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid dock = default;
        await Server.WaitAssertion(() =>
        {
            var probe = Server.System<NeurodockExplosionProbeSystem>();
            probe.Explosions.Clear();
            var alien = SSpawnAtPosition("MobAbductor", map.GridCoords);
            var human = SSpawnAtPosition("MobHuman", map.GridCoords);
            dock = _docks.SetStartingDock(alien, Alien)!.Value;
            Assert.That(SComp<OrganImplantExplodeComponent>(dock).Triggered, Is.False);
            Install(alien, "SkillChipShootingT2");
            Assert.That(_body.RemoveOrgan(alien, dock), Is.True);
            Assert.That(_body.RemoveOrgan(human, Dock(human)), Is.True);
            Assert.That(_body.InsertOrgan(human, dock), Is.True);
            Assert.That(SComp<OrganImplantExplodeComponent>(dock).Triggered, Is.True);
            Assert.That(probe.Explosions, Is.Empty, "Detonation goes through the normal queued explosion system.");
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(dock), Is.True);
            var explosions = Server.System<NeurodockExplosionProbeSystem>().Explosions;
            Assert.That(explosions, Has.Count.EqualTo(1));
            Assert.That(explosions[0].ExplosionType, Is.EqualTo("Default"));
            Assert.That(explosions[0].Intensity, Is.Not.Empty);
        });
    }

    [Test]
    public async Task ReusableExplosionPolicyAlsoHonorsAComponentWhitelistAndTagBlacklist()
    {
        var map = await Pair.CreateTestMap();
        EntityUid dock = default;
        await Server.WaitAssertion(() =>
        {
            Server.System<NeurodockExplosionProbeSystem>().Explosions.Clear();
            var human = SSpawnAtPosition("MobHuman", map.GridCoords);
            var alien = SSpawnAtPosition("MobAbductor", map.GridCoords);
            dock = Dock(human);
            var policy = SEntMan.AddComponent<OrganImplantExplodeComponent>(dock);
            policy.ExplosionPrototype = "Default";
            policy.TotalIntensity = 120;
            policy.Slope = 5;
            policy.MaxTileIntensity = 30;
            policy.Whitelist = new EntityWhitelist { Components = ["Body"] };
            policy.Blacklist = new EntityWhitelist { Tags = ["Abductor"] };
            Assert.That(_body.RemoveOrgan(human, dock), Is.True);
            Assert.That(_body.InsertOrgan(human, dock), Is.True);
            Assert.That(policy.Triggered, Is.False);
            Assert.That(_body.RemoveOrgan(human, dock), Is.True);
            Assert.That(_body.RemoveOrgan(alien, Dock(alien)), Is.True);
            Assert.That(_body.InsertOrgan(alien, dock), Is.True);
            Assert.That(policy.Triggered, Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(dock), Is.True);
            Assert.That(Server.System<NeurodockExplosionProbeSystem>().Explosions, Has.Count.EqualTo(1));
        });
    }
}

// Observe real server explosion visuals without replacing the explosion implementation.
public sealed partial class NeurodockExplosionProbeSystem : EntitySystem
{
    public readonly List<ExplosionVisualsComponent> Explosions = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<ExplosionVisualsComponent> ent, ref ComponentStartup args)
        => Explosions.Add(ent.Comp);
}
