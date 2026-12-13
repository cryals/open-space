using System.Linq;
using Content.Arcane.Server.Store;
using Content.Goobstation.Shared.Autosurgeon;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Traitor.Uplink;
using Content.Shared.Body;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed partial class UplinkBalanceTest
{
    [TestPrototypes]
    private const string ConsumableRefundPrototypes = """
- type: listing
  id: ArcaneTestRefundAutosurgeon
  discountCategory: null
  productEntity: AutosurgeonNeurodockShielded
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestRefundLight
  discountCategory: null
  productEntity: FlashlightLantern
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestRefundSolutionBox
  discountCategory: null
  productEntity: ArcaneTestRefundSolutionBox
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: entity
  id: ArcaneTestRefundSolutionBox
  parent: BoxCardboard
  components:
  - type: EntityTableContainerFill
    containers:
      storagebase:
        id: DrinkWaterBottleFull
""";

    [Test]
    public async Task AutosurgeonRefundDependsOnSuccessfulSurgery()
    {
        var map = await Pair.CreateTestMap();
        foreach (var missingHead in new[] { true, false })
        {
            EntityUid buyer = default, patient = default, uplink = default, device = default;
            FixedPoint2 paidBalance = default;
            await Server.WaitAssertion(() =>
            {
                buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
                patient = SSpawnAtPosition(Buyer.Id, map.GridCoords);
                uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
                var store = SComp<StoreComponent>(uplink);
                store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
                device = BuyRefundItem(uplink, buyer, "ArcaneTestRefundAutosurgeon");
                paidBalance = store.Balance[UplinkSystem.TelecrystalCurrencyPrototype];
                var body = Server.System<BodySystem>();
                if (missingHead)
                    Assert.That(body.RemoveOrgan(patient, body.GetOrgan(patient, "Head")!.Value), Is.True);
                Assert.That(Server.System<SharedHandsSystem>().TryDrop(buyer, device), Is.True);
                SComp<AutoSurgeonComponent>(device).DoAfterTime = TimeSpan.FromSeconds(0.1);
                Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(patient, null, device), Is.True);
            });
            await Pair.RunTicksSync(30);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<AutoSurgeonComponent>(device).Used, Is.EqualTo(!missingHead));
                if (!missingHead)
                {
                    var dock = Server.System<BodySystem>().GetOrgan(patient, "Neurodock")!.Value;
                    Assert.That(SPrototype(dock)!.ID, Is.EqualTo("OrganNeurodockShielded"));
                }
                Server.System<SharedBuckleSystem>().Unbuckle(patient, null);
                Assert.That(Server.System<SharedHandsSystem>().TryPickup(buyer, device), Is.True);
                Assert.That(ReturnRefundItem(uplink, buyer, device), Is.EqualTo(missingHead),
                    "Only a completed implantation should consume the refund eligibility.");
                if (!missingHead)
                    Assert.That(SComp<StoreComponent>(uplink).Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo(paidBalance));
            });
        }
    }

    [Test]
    public async Task RefilledNestedConsumablesStillCannotBeRefunded()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var refunded = new List<string>();
            foreach (var listing in new[] { "ArcaneTestRefundLight", "ArcaneTestRefundSolutionBox" })
            {
                var buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
                var uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
                var store = SComp<StoreComponent>(uplink);
                store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
                var product = BuyRefundItem(uplink, buyer, listing);
                var paidBalance = store.Balance[UplinkSystem.TelecrystalCurrencyPrototype];
                var contents = SComp<UplinkRefundableComponent>(product).OriginalContainedItems;
                if (listing == "ArcaneTestRefundLight")
                {
                    var cell = contents.Single(SHasComp<BatteryComponent>);
                    var batteries = Server.System<SharedBatterySystem>();
                    var charge = batteries.GetCharge(cell).Charge;
                    Assert.That(batteries.TryUseCharge(cell, charge / 2), Is.True);
                    batteries.SetCharge(cell, charge);
                }
                else
                {
                    var solutions = Server.System<SharedSolutionContainerSystem>();
                    var bottle = contents.Single(e => SPrototype(e)?.ID == "DrinkWaterBottleFull");
                    var solution = solutions.EnumerateSolutions((bottle, null)).Single(entry =>
                        entry.Solution.Comp.Solution.GetTotalPrototypeQuantity("Water") > FixedPoint2.Zero).Solution;
                    Assert.That(solutions.RemoveReagent(solution, "Water", 1), Is.EqualTo((FixedPoint2) 1));
                    solutions.TryAddReagent(solution, "Water", 1, out var added);
                    Assert.That(added, Is.EqualTo((FixedPoint2) 1));
                }
                if (ReturnRefundItem(uplink, buyer, product) ||
                    store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] != paidBalance)
                    refunded.Add(listing);
            }

            Assert.That(refunded, Is.Empty, "Replenishing a resource must not erase its use history.");
        });
    }
}
