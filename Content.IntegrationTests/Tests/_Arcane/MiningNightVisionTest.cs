using Content.Client.Overlays;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Inventory;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Robust.Client.Graphics;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MiningNightVisionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ServerToggleRefreshesTheWearersOverlay()
    {
        EntityUid goggles = default;
        await Server.WaitAssertion(() =>
        {
            goggles = SSpawnAtPosition("ClothingEyesNightVisionGoggles", MapData.GridCoords);
            SEntMan.System<SharedNightVisionSystem>().SetEnabled(goggles, false);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, goggles, "eyes", force: true), Is.True);
        });
        await Pair.RunUntilSynced();
        var overlays = Client.Resolve<IOverlayManager>();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.False));

        await Server.WaitAssertion(() =>
        {
            var action = SComp<NightVisionComponent>(goggles).ActionEntity;
            Assert.That(action, Is.Not.Null);
            var actions = SEntMan.System<SharedActionsSystem>();
            Assert.That(actions.PerformAction(SPlayer, (action!.Value, SComp<ActionComponent>(action.Value))), Is.True);
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.True));

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(SPlayer, "eyes", force: true), Is.True));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.False));
    }
}
