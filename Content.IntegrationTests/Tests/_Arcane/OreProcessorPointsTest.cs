using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Mining;
using Content.Trauma.Common.Salvage;
using Content.Trauma.Common.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class OreProcessorPointsTest : GameTest
{
    private static readonly ProtoId<OrePrototype> IronVein = "OreSteel";

    [TestCase(false)]
    [TestCase(true)]
    public async Task RawOreAwardsPointsForTheMinersId(bool magnet)
    {
        var map = await Pair.CreateTestMap();
        EntityUid processor = default;
        EntityUid ore = default;
        EntityUid miner = default;
        await Server.WaitAssertion(() =>
        {
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            SEntMan.RemoveComponent<ApcPowerReceiverComponent>(processor);

            miner = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f)));
            var id = SSpawnAtPosition("SalvageIDCard", map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(miner, id, "id", force: true), Is.True);

            var oreId = Server.ProtoMan.Index(IronVein).OreEntity;
            Assert.That(oreId, Is.Not.Null);
            ore = SSpawnAtPosition(oreId!.Value.Id, SComp<TransformComponent>(processor).Coordinates);
            Assert.That(SComp<MiningPointsComponent>(processor).Points, Is.Zero);

            if (magnet)
            {
                // A tick can arrive after the deadline, rather than at exactly the scheduled time.
                SComp<MaterialStorageMagnetPickupComponent>(processor).NextScan =
                    Server.ResolveDependency<IGameTiming>().CurTime - TimeSpan.FromSeconds(1);
                Server.System<SharedPhysicsSystem>().SetBodyStatus(ore, SComp<PhysicsComponent>(ore), BodyStatus.OnGround);
            }
            else
            {
                var storage = Server.System<SharedMaterialStorageSystem>();
                Assert.That(storage.TryInsertMaterialEntity(miner, ore, processor), Is.True);
                var processedOre = SSpawnAtPosition("SteelOre1", map.GridCoords);
                Assert.That(storage.TryInsertMaterialEntity(miner, processedOre, processor), Is.True);
                Assert.That(SComp<MiningPointsComponent>(processor).Points, Is.EqualTo(3u));
            }
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ore), Is.False, "The raw ore was not picked up");
            Assert.That(SComp<MiningPointsComponent>(processor).Points, Is.EqualTo(3u));
            var points = Server.System<CommonMiningPointsSystem>();
            Assert.That(points.UserHasPoints(miner, 3), Is.False);
            var claim = new LatheClaimMiningPointsMessage
            {
                Actor = miner,
                Entity = SEntMan.GetNetEntity(processor),
                UiKey = LatheUiKey.Key,
            };
            SEntMan.EventBus.RaiseLocalEvent(processor, (object) claim, broadcast: true);
            Assert.That(points.UserHasPoints(miner, 3), Is.True);
            Assert.That(points.UserHasPoints(miner, 4), Is.False);
            Assert.That(SComp<MiningPointsComponent>(processor).Points, Is.Zero);
        });
    }
}
