using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Gatherable.Components;
using Content.Shared.Trigger.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class GibtoniteTest : GameTest
{
    public override async Task DoTeardown()
    {
        if (TestContext.CurrentContext.Result.Message is { } failure)
            TestContext.Out.WriteLine(failure);
        await base.DoTeardown();
    }

    [Test]
    public async Task PickaxeHitsArmGibtoniteInsteadOfGatheringIt()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = map.GridCoords;
            var miner = SSpawnAtPosition("MobHuman", coords);
            var pickaxe = SSpawnAtPosition("Pickaxe", coords);
            var rock = SSpawnAtPosition("WallRock", coords);
            Assert.That(SEntMan.HasComponent<GatherableComponent>(rock), Is.True);

            SEntMan.DeleteEntity(rock);

            foreach (var id in new[]
                {
                    "WallRockGibtonite", "WallRockBasaltGibtonite", "WallRockSnowGibtonite",
                    "WallRockSandGibtonite", "WallRockChromiteGibtonite", "WallRockAndesiteGibtonite",
                    "AsteroidRockGibtonite", "IronRockGibtonite",
                })
            {
                var vein = SSpawnAtPosition(id, coords);
                Assert.That(SEntMan.HasComponent<GatherableComponent>(vein), Is.False, id);
                Assert.That(SEntMan.HasComponent<ActiveTimerTriggerComponent>(vein), Is.False, id);
                SEntMan.EventBus.RaiseLocalEvent(vein, new AttackedEvent(pickaxe, miner, coords));
                Assert.That(SEntMan.EntityExists(vein), Is.True, id);
                Assert.That(SEntMan.System<DamageableSystem>().TryChangeDamage(vein,
                    new DamageSpecifier { DamageDict = { ["Structural"] = 10 } }, origin: miner), Is.True, id);
                Assert.That(SEntMan.HasComponent<ActiveTimerTriggerComponent>(vein), Is.True, id);
                SEntMan.DeleteEntity(vein);
            }
        });
    }
}
