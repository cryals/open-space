using Content.Client.Gameplay;
using Content.IntegrationTests.Tests.Interaction;
using Robust.Client;
using Robust.Client.GameObjects;
using Robust.Client.Placement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers.Implementations;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AdminSpawnDisconnectTest : InteractionTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task PlacementWindowsCloseBeforeInputSystemUnloads()
    {
        var closedWithInput = false;
        var tilesClosedWithInput = false;
        var baseClient = Client.ResolveDependency<IBaseClient>();
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var placement = Client.ResolveDependency<IPlacementManager>();
        var states = Client.ResolveDependency<IStateManager>();
        var net = Client.ResolveDependency<IClientNetManager>();
        var name = ServerSession!.Name;

        EntitySpawnWindow entities = null!;
        TileSpawnWindow tiles = null!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(states.CurrentState, Is.InstanceOf<GameplayState>());
            ui.GetUIController<EntitySpawningUIController>().ToggleWindow();
            ui.GetUIController<TileSpawningUIController>().ToggleWindow();
            entities = ui.GetFirstWindow<EntitySpawnWindow>();
            tiles = ui.GetFirstWindow<TileSpawnWindow>();
            Assert.That(entities.IsOpen && tiles.IsOpen, Is.True);
            placement.ToggleEraser();
            Assert.That(placement.IsActive, Is.True);
            entities.OnClose += () => closedWithInput = CEntMan.TrySystem<InputSystem>(out _);
            tiles.OnClose += () => tilesClosedWithInput = CEntMan.TrySystem<InputSystem>(out _);
        });

        await Server.WaitPost(() => ServerSession!.Channel.Disconnect("Placement window disconnect regression"));
        await Pair.RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(baseClient.RunLevel, Is.EqualTo(ClientRunLevel.Initialize));
            Assert.That(states.CurrentState, Is.Not.InstanceOf<GameplayState>());
            Assert.That(placement.IsActive, Is.False);
            Assert.That(closedWithInput && tilesClosedWithInput, Is.True,
                "Placement windows must close before the input system is unloaded.");
        });

        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await Pair.RunTicksSync(20);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(baseClient.RunLevel, Is.EqualTo(ClientRunLevel.InGame));
            closedWithInput = tilesClosedWithInput = false;
            ui.GetUIController<EntitySpawningUIController>().ToggleWindow();
            ui.GetUIController<TileSpawningUIController>().ToggleWindow();
            Assert.That(entities.IsOpen && tiles.IsOpen, Is.True);
            placement.ToggleEraser();
            Assert.That(placement.IsActive, Is.True);
        });

        await Server.WaitPost(() => ServerSession!.Channel.Disconnect("Second placement window disconnect"));
        await Pair.RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(baseClient.RunLevel, Is.EqualTo(ClientRunLevel.Initialize));
            Assert.That(placement.IsActive, Is.False);
            Assert.That(closedWithInput && tilesClosedWithInput, Is.True,
                "Reopened windows must also close before the input system is unloaded.");
        });
    }
}
