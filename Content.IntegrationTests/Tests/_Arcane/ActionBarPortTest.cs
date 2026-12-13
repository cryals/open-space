#nullable enable
using System.Linq;
using Content.Arcane.Client.Actions;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Players;
using Content.Shared.Actions.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using System.Numerics;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Content.Arcane.Common.Actions;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ActionBarPortTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase(false)]
    [TestCase(true)]
    public async Task DefaultPlacementKeepsTheHudAnchor(bool separatedChat)
    {
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var layout = ui.GetUIController<ActionsBarLayoutUIController>();
            var controller = ui.GetUIController<ActionBarUIController>();
            var oldLayout = Client.CfgMan.GetCVar(Content.Shared.CCVar.CCVars.UILayout);
            var wasFree = Client.CfgMan.GetCVar(ActionBarCVars.FreePlacement);
            try
            {
                Client.CfgMan.SetCVar(ActionBarCVars.FreePlacement, false);
                layout.Reset();
                // Exercise the real HUD reload rather than constructing extra singleton UI widgets.
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, separatedChat ? "Default" : "Separated");
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, separatedChat ? "Separated" : "Default");
                var screen = (InGameScreen) ui.ActiveScreen!;
                var bar = screen.GetWidget<ActionsBar>()!;
                var menu = screen.GetWidget<Content.Client.UserInterface.Systems.MenuBar.Widgets.GameTopMenuBar>()!;
                var bounds = UIBox2.FromDimensions(Vector2.Zero, new Vector2(1280, 720));
                void Arrange()
                {
                    // Nested layout invalidation is queued rather than propagated to the screen.
                    // Process this path explicitly in the headless client.
                    for (Control? control = bar.ActionsContainer; control != null; control = control.Parent)
                    {
                        control.InvalidateMeasure();
                        control.InvalidateArrange();
                        if (control == screen)
                            break;
                    }
                    screen.Measure(bounds.Size);
                    screen.Arrange(bounds);
                }
                void Update()
                {
                    controller.FrameUpdate(new Robust.Shared.Timing.FrameEventArgs(0));
                    Arrange();
                }

                void AssertMenuClear(string message)
                {
                    var barEnd = bar.GlobalPosition + bar.Size;
                    var menuEnd = menu.GlobalPosition + menu.Size;
                    Assert.That(barEnd.X <= menu.GlobalPosition.X || bar.GlobalPosition.X >= menuEnd.X
                        || barEnd.Y <= menu.GlobalPosition.Y || bar.GlobalPosition.Y >= menuEnd.Y, Is.True, message);
                }

                Arrange();
                AssertMenuClear("The default bar must not overlap the top menu on the very first layout.");
                var expected = bar.GlobalPosition - screen.GlobalPosition;
                Update();
                Assert.That(bar.GlobalPosition - screen.GlobalPosition, Is.EqualTo(expected));

                Client.CfgMan.SetCVar(ActionBarCVars.FreePlacement, true);
                var grip = bar.ActionsContainer.Parent!.Children.OfType<ActionsBarDragHandle>().Single();
                var start = grip.GlobalPosition + Vector2.One;
                ui.ControlFocused = grip;
                grip.BeginDrag(start);
                grip.ContinueDrag(start + new Vector2(70, 80));
                Update();
                var firstDrag = layout.BarPosition;
                Assert.That(ui.ControlFocused, Is.SameAs(grip));
                grip.ContinueDrag(start + new Vector2(100, 110));
                Update();
                Assert.That(layout.BarPosition, Is.Not.EqualTo(firstDrag), "The first drag must survive reparenting.");
                grip.EndDrag();
                ui.ControlFocused = null;
                layout.Reset();
                Update();

                bar.ActionsContainer.SetActionData(CEntMan.System<Content.Client.Actions.ActionsSystem>(), (EntityUid?) null);
                Arrange();
                layout.SetSlotPosition(0, new Vector2(300, 200));
                Update();
                Assert.That(bar.GlobalPosition - screen.GlobalPosition, Is.EqualTo(expected),
                    "Detaching the first slot must preserve the bar anchor before the placeholder is arranged.");
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, separatedChat ? "Default" : "Separated");
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, separatedChat ? "Separated" : "Default");
                screen = (InGameScreen) ui.ActiveScreen!;
                bar = screen.GetWidget<ActionsBar>()!;
                menu = screen.GetWidget<Content.Client.UserInterface.Systems.MenuBar.Widgets.GameTopMenuBar>()!;
                Arrange();
                AssertMenuClear("Saved detached slots must not move the bar over the top menu on HUD load.");
                Update();
                layout.Reset();
                Update();
                layout.SetBarPosition(new Vector2(180, 120));
                Update();
                Assert.That(bar.Position, Is.EqualTo(new Vector2(180, 120)),
                    $"Parent {bar.Parent?.Name}: {bar.Parent?.Size}; desired bar: {bar.DesiredSize}; saved: {layout.BarPosition}; free: {layout.FreePlacementEnabled}");
                layout.Reset();
                Update();
                Assert.That(bar.GlobalPosition - screen.GlobalPosition, Is.EqualTo(expected));
                layout.SetBarPosition(new Vector2(180, 120));
                Update();
                Client.CfgMan.SetCVar(ActionBarCVars.FreePlacement, false);
                Update();
                Assert.That(bar.GlobalPosition - screen.GlobalPosition, Is.EqualTo(expected));
                Assert.That(screen.GetWidget<ActionsBar>(), Is.SameAs(bar));
            }
            catch (Exception error)
            {
                TestContext.Progress.WriteLine($"HUD regression failure: {error}");
                throw;
            }
            finally
            {
                layout.Reset();
                controller.FrameUpdate(new Robust.Shared.Timing.FrameEventArgs(0));
                Client.CfgMan.SetCVar(ActionBarCVars.FreePlacement, wasFree);
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, oldLayout);
                ui.ControlFocused = null;
                ui.GetUIController<Content.Client.UserInterface.Systems.Actions.ActionUIController>().RefreshSlots();
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task NewActionDoesNotRepackExistingSlots(bool removePin)
    {
        await Client.WaitAssertion(() =>
        {
            var actions = CEntMan.System<Content.Client.Actions.ActionsSystem>();
            var bar = Client.ResolveDependency<IUserInterfaceManager>().GetActiveUIWidgetOrNull<ActionsBar>()!;
            var temporary = new List<EntityUid>();
            EntityUid Grant()
            {
                var action = CEntMan.SpawnAttachedTo("ActionToggleLight", new EntityCoordinates(CPlayer, Vector2.Zero));
                temporary.Add(action);
                Assert.That(actions.AddActionDirect(CPlayer, action), Is.True);
                return action;
            }
            EntityUid?[] Slots() => bar.ActionsContainer.GetButtons().Select(button => button.Action?.Owner).ToArray();

            var pins = CEntMan.System<PinnedActionsSystem>();
            EntProtoId unavailable = "ActionGravityJump";
            try
            {
                if (removePin)
                {
                    var pinnedSlot = Array.FindLastIndex(Slots(), action => action != null) + 1;
                    Assert.That(actions.GetClientActions().Any(action => CEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == unavailable.Id), Is.False);
                    pins.SetPinned(unavailable, true, pinnedSlot);
                    Assert.That(pins.GetPosition(unavailable), Is.EqualTo(pinnedSlot));
                    var afterPin = Grant();
                    var initial = Slots();
                    var followingSlot = Array.IndexOf(initial, (EntityUid?) afterPin);
                    Assert.That(followingSlot, Is.GreaterThan(pinnedSlot));

                    pins.SetPinned(unavailable, false);
                    Assert.That(Slots(), Is.EqualTo(initial),
                        "Removing an unavailable pin must not move any other action.");
                    return;
                }

                var removed = Grant();
                var kept = Grant();
                var oldSlots = Slots();
                var removedSlot = Array.IndexOf(oldSlots, (EntityUid?) removed);
                var keptSlot = Array.IndexOf(oldSlots, (EntityUid?) kept);
                Assert.That(removedSlot, Is.GreaterThanOrEqualTo(0));
                Assert.That(keptSlot, Is.GreaterThan(removedSlot));

                actions.SaveActions(CPlayer);
                actions.RemoveAction(removed);
                var added = Grant();
                actions.LoadActions(CPlayer);

                oldSlots[removedSlot] = null;
                oldSlots[Array.FindLastIndex(oldSlots, action => action != null) + 1] = added;
                Assert.That(Slots().Take(oldSlots.Length), Is.EqualTo(oldSlots),
                    "A different new action must append without moving the remaining actions or filling an unrelated slot.");

                Assert.That(actions.AddActionDirect(CPlayer, removed), Is.True);
                actions.SaveActions(CPlayer);
                actions.RemoveAction(kept);
                Assert.That(actions.AddActionDirect(CPlayer, kept), Is.True);
                var currentSlots = Slots();
                actions.LoadActions(CPlayer);
                Assert.That(Slots(), Is.EqualTo(currentSlots),
                    "Equipping must not replay a stale snapshot over the current hotbar.");
            }
            finally
            {
                if (removePin)
                    pins.SetPinned(unavailable, false);
                foreach (var action in temporary)
                {
                    actions.RemoveAction(action);
                    CEntMan.DeleteEntity(action);
                }
            }
        });
    }

    [Test]
    public async Task ServerCapsPinsAndReturnsItsAuthoritativeSet()
    {
        EntProtoId[] candidates = [];
        EntProtoId[] actions = [];
        await Client.WaitPost(() =>
        {
            candidates = Client.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract
                    && p.TryGetComponent<ActionComponent>(out _, CEntMan.ComponentFactory)
                    && p.TryGetComponent<SpriteComponent>(out _, CEntMan.ComponentFactory))
                .Select(p => new EntProtoId(p.ID)).ToArray();
        });
        await Server.WaitPost(() =>
        {
            actions = Server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && candidates.Contains(p.ID)
                    && p.TryGetComponent<ActionComponent>(out _, SEntMan.ComponentFactory))
                .OrderBy(p => p.ID, StringComparer.Ordinal).Take(33).Select(p => new EntProtoId(p.ID)).ToArray();
        });
        Assert.That(actions, Has.Length.EqualTo(33));
        await Client.WaitPost(() =>
        {
            foreach (var action in actions)
                CEntMan.System<PinnedActionsSystem>().SetPinned(action, true);
        });
        await FlushPinRequest();
        EntProtoId[] accepted = [];
        await Server.WaitAssertion(() =>
        {
            accepted = ServerSession!.ContentData()!.PinnedActions.Keys.ToArray();
            Assert.That(accepted, Has.Length.EqualTo(32));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<PinnedActionsSystem>().GetPinned(), Is.EquivalentTo(accepted));
        });
        await Client.WaitPost(() =>
        {
            foreach (var action in CEntMan.System<PinnedActionsSystem>().GetPinned())
                CEntMan.System<PinnedActionsSystem>().SetPinned(action, false);
        });
        await FlushPinRequest();
        await Server.WaitAssertion(() => Assert.That(ServerSession!.ContentData()!.PinnedActions, Is.Empty));
    }

    private async Task FlushPinRequest()
    {
        // PVS catch-up alone can advance no ticks. Flush client -> server -> client before checking a reply.
        await Pair.ReallyBeIdle(2);
        await Pair.RunUntilSynced();
    }
}
