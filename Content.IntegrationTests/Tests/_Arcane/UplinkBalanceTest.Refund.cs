using System.Linq;
using Content.Arcane.Server.Store;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Store.Components;
using Content.Server.Store.Systems;
using Content.Server.Traitor.Uplink;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed partial class UplinkBalanceTest
{
    private const string RefundListing = "ArcaneTestUplinkRefund";
    private const string RefundCardListing = "ArcaneTestUplinkRefundCard";
    private const string RefundContainerListing = "ArcaneTestUplinkRefundContainer";
    private const string RefundSolutionListing = "ArcaneTestUplinkRefundSolution";
    private const string RefundWizardListing = "ArcaneTestWizardRefund";
    private const string RefundBriefcaseListing = "ArcaneTestRefundBriefcase";

    [TestPrototypes]
    private const string RefundPrototypes = """
- type: listing
  id: ArcaneTestUplinkRefund
  discountCategory: null
  productEntity: Crowbar
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestUplinkRefundCard
  discountCategory: null
  productEntity: AgentIDCard
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestUplinkRefundContainer
  discountCategory: null
  productEntity: BoxSurvival
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestUplinkRefundSolution
  discountCategory: null
  productEntity: DrinkWaterBottleFull
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
- type: listing
  id: ArcaneTestWizardRefund
  discountCategory: null
  productEntity: Crowbar
  cost:
    WizCoin: 9
  categories: [ SpellbookEquipment ]
- type: listing
  id: ArcaneTestRefundBriefcase
  discountCategory: null
  productEntity: BriefcaseWeaponC20Filled
  cost:
    Telecrystal: 9
  categories: [ UplinkPointless ]
""";

    [Test]
    public async Task UnloadingVirtualAmmoFromNestedMagazinePreventsRefund()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
            var uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
            SComp<StoreComponent>(uplink).Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
            var product = BuyRefundItem(uplink, buyer, RefundBriefcaseListing);
            var snapshot = SComp<UplinkRefundableComponent>(product);
            var magazine = snapshot.OriginalAmmoCounts.First(e => e.Value > 0).Key;
            var take = new TakeAmmoEvent(1, new(), map.GridCoords, buyer);
            SEntMan.EventBus.RaiseLocalEvent(magazine, take);
            Assert.That(take.Ammo, Has.Count.EqualTo(1));
            Assert.That(ReturnRefundItem(uplink, buyer, product), Is.False);
            Assert.That(SComp<StoreComponent>(uplink).Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo(FixedPoint2.New(91)));
        });
    }

    [Test]
    public async Task UnusedUplinkPurchaseRefundsOnceAwayFromTheStartingMap()
    {
        var map = await Pair.CreateTestMap();
        var otherMap = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
            var uplink = SSpawnAtPosition(OrdinaryUplink, map.GridCoords);
            var store = SComp<StoreComponent>(uplink);
            store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
            Assert.That(SHasComp<UplinkRefundStoreComponent>(uplink), Is.True);
            Assert.That(store.RefundAllowed, Is.False, "The 80% path must not depend on the full-refund flag.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(uplink, otherMap.GridCoords);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(buyer, otherMap.GridCoords);

            var product = BuyRefundItem(uplink, buyer);
            Assert.That(store.Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo((FixedPoint2) 91));
            Assert.That(ReturnRefundItem(uplink, buyer, product), Is.True);
            Assert.That(SComp<StoreRefundComponent>(product).StoreEntity, Is.Null);
            Assert.That(store.Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo((FixedPoint2) 98));
            Assert.That(ReturnRefundItem(uplink, buyer, product), Is.False);
            Assert.That(Server.System<StoreSystem>().RefundListing(uplink, store, product, buyer, false), Is.False);
            Assert.That(store.Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo((FixedPoint2) 98));
            Assert.That(store.BoughtEntities, Does.Not.Contain(product));
        });
    }

    [Test]
    public async Task IneligibleUplinkPurchasesLeaveTheBalanceAndProductUnchanged()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var reason in new[] { "ID card", "used", "wrong uplink", "not held", "contents changed", "solution changed" })
            {
                var buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
                var uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
                var store = SComp<StoreComponent>(uplink);
                store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
                var listing = reason switch
                {
                    "ID card" => RefundCardListing,
                    "contents changed" => RefundContainerListing,
                    "solution changed" => RefundSolutionListing,
                    _ => RefundListing,
                };
                var product = BuyRefundItem(uplink, buyer, listing);
                var originalUplink = uplink;
                var currency = UplinkSystem.TelecrystalCurrencyPrototype;
                StoreComponent otherStore = null;
                var otherBalance = FixedPoint2.New(17);
                switch (reason)
                {
                    case "used":
                        var thrown = new ThrowEvent(buyer, product);
                        SEntMan.EventBus.RaiseLocalEvent(product, ref thrown);
                        break;
                    case "wrong uplink":
                        uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
                        otherStore = SComp<StoreComponent>(uplink);
                        otherStore.Balance[currency] = otherBalance;
                        Assert.That(SHasComp<UplinkRefundStoreComponent>(uplink), Is.True);
                        break;
                    case "not held":
                        var hands = Server.System<SharedHandsSystem>();
                        Assert.That(hands.TryDrop(buyer, product), Is.True);
                        Assert.That(hands.IsHolding(buyer, product), Is.False);
                        break;
                    case "contents changed":
                        var contained = SComp<ContainerManagerComponent>(product).Containers.Values
                            .SelectMany(container => container.ContainedEntities).First();
                        SEntMan.DeleteEntity(contained);
                        break;
                    case "solution changed":
                        var solutions = Server.System<SharedSolutionContainerSystem>();
                        var solution = solutions.EnumerateSolutions((product, null)).First().Solution;
                        Assert.That(solutions.RemoveReagent(solution, "Water", 1), Is.EqualTo((FixedPoint2) 1));
                        break;
                }
                var refunded = ReturnRefundItem(uplink, buyer, product);
                Assert.That(refunded, Is.False, reason);
                Assert.That(store.Balance[currency], Is.EqualTo((FixedPoint2) 91), reason);
                if (otherStore != null)
                    Assert.That(otherStore.Balance[currency], Is.EqualTo(otherBalance), reason);
                Assert.That(SEntMan.Deleted(product), Is.False, reason);
                Assert.That(SComp<StoreRefundComponent>(product).StoreEntity, Is.EqualTo(originalUplink), reason);
                Assert.That(store.BoughtEntities, Does.Contain(product), reason);
            }
        });
    }

    [Test]
    public async Task FullRefundConsumesSameReceiptAndWizardKeepsFullRefund()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var buyer = SSpawnAtPosition(Buyer.Id, map.GridCoords);
            var uplink = SSpawnAtPosition(OrdinaryUplink.Id, map.GridCoords);
            var store = SComp<StoreComponent>(uplink);
            store.Balance[UplinkSystem.TelecrystalCurrencyPrototype] = 100;
            var product = BuyRefundItem(uplink, buyer);
            Assert.That(Server.System<StoreSystem>().RefundListing(uplink, store, product, buyer, false), Is.True);
            Assert.That(ReturnRefundItem(uplink, buyer, product), Is.False);
            Assert.That(store.Balance[UplinkSystem.TelecrystalCurrencyPrototype], Is.EqualTo((FixedPoint2) 100));

            var grimoire = SSpawnAtPosition("WizardsGrimoire", map.GridCoords);
            var wizardStore = SComp<StoreComponent>(grimoire);
            var wizardBalance = wizardStore.Balance["WizCoin"];
            Assert.That(SHasComp<UplinkRefundStoreComponent>(grimoire), Is.False);
            var wizardProduct = BuyRefundItem(grimoire, buyer, RefundWizardListing);
            Assert.That(SHasComp<UplinkRefundableComponent>(wizardProduct), Is.False);
            Assert.That(wizardStore.Balance["WizCoin"], Is.EqualTo(wizardBalance - FixedPoint2.New(9)));
            Assert.That(Server.System<StoreSystem>().RefundListing(grimoire, wizardStore, wizardProduct, buyer, false), Is.True);
            Assert.That(SEntMan.Deleted(wizardProduct), Is.True);
            Assert.That(wizardStore.BoughtEntities, Does.Not.Contain(wizardProduct));
            Assert.That(wizardStore.Balance["WizCoin"], Is.EqualTo(wizardBalance));
        });
    }

    private EntityUid BuyRefundItem(EntityUid access, EntityUid buyer, string listing = RefundListing)
    {
        SEntMan.EventBus.RaiseLocalEvent(access, new StoreBuyListingMessage(listing, null) { Actor = buyer });
        Assert.That(Server.System<SharedHandsSystem>().TryGetActiveItem(buyer, out var product), Is.True);
        return product!.Value;
    }

    private bool ReturnRefundItem(EntityUid access, EntityUid buyer, EntityUid product)
    {
        var coordinates = SComp<TransformComponent>(buyer).Coordinates;
        var interaction = new InteractUsingEvent(buyer, product, access, coordinates);
        SEntMan.EventBus.RaiseLocalEvent(access, interaction);
        return interaction.Handled;
    }
}
