using System.Linq;
using Content.Server.Station.Systems;
using Content.Server.Store.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.FixedPoint;
using Content.Shared.Station.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests;

public sealed partial class StoreTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task BioweaponPurchaseRechecksTheCurrentStationAlert(bool remoteAccess)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<AlertLevelComponent>(station);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, map.Grid);
            var human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            var caller = SEntMan.SpawnEntity("ReinforcementCallerHos", map.GridCoords);
            var store = SEntMan.GetComponent<StoreComponent>(caller);
            var stores = SEntMan.System<StoreSystem>();
            var alerts = SEntMan.System<AlertLevelSystem>();
            var listing = store.FullListingsCatalog.Single(item => item.ID == "Bioweapon");
            var price = listing.Cost["Spesos"];
            Assert.That(price, Is.GreaterThan(FixedPoint2.Zero));
            var initialBalance = price * 2;
            store.Balance["Spesos"] = initialBalance;
            listing.RestockTime = TimeSpan.Zero;

            foreach (var level in new[] { "Green", "Blue", "Yellow", "Violet", "Amber", "Red", "Gamma", "Epsilon", "DeltaNuke", "DeltaBlob", "DeltaDelam", "DeltaSling", "Omicron", "Octarine" })
            {
                alerts.SetLevel(station, level, playSound: false, announce: false, force: true);
                var available = stores.GetAvailableListings(human, caller, store).Any(item => item.ID == "Bioweapon");
                Assert.That(available, Is.EqualTo(level is not ("Green" or "Blue" or "Yellow" or "Violet" or "Amber")), level);
            }

            alerts.SetLevel(station, "Blue", playSound: false, announce: false, force: true);
            stores.UpdateUserInterface(human, caller, store);
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            var view = caller;
            if (remoteAccess)
            {
                view = SEntMan.SpawnEntity("ReinforcementCallerHos", map.GridCoords);
                SEntMan.RemoveComponent<StoreComponent>(view);
                SEntMan.AddComponent<RemoteStoreComponent>(view).Store = caller;
            }
            Assert.That(ui.TryOpenUi(view, StoreUiKey.Key, human), Is.True);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.False);
            var otherStation = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<AlertLevelComponent>(otherStation);
            var unchanged = store.LastAvailableListings;
            alerts.SetLevel(otherStation, "Red", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings, Is.SameAs(unchanged), "Another station's alert must not refresh this store.");
            SEntMan.DeleteEntity(otherStation);
            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.True);
            Assert.That(ui.TryGetUiState<StoreUpdateState>(view, StoreUiKey.Key, out var redState), Is.True);
            Assert.That(redState!.Listings.Any(item => item.ID == "Bioweapon"), Is.True);
            alerts.SetLevel(station, "Blue", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.False);
            Assert.That(ui.TryGetUiState<StoreUpdateState>(view, StoreUiKey.Key, out var blueState), Is.True);
            Assert.That(blueState!.Listings.Any(item => item.ID == "Bioweapon"), Is.False);

            // Even a forged request using a previously visible listing must be rejected.
            SEntMan.EventBus.RaiseLocalEvent(view, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(initialBalance),
                "A stale red-alert listing must not authorize a purchase after downgrade.");
            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            SEntMan.EventBus.RaiseLocalEvent(view, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(initialBalance - price));
            ui.CloseUi(view, StoreUiKey.Key);
            SEntMan.DeleteEntity(station);
        });
    }
}
