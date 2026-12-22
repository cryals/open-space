using Content.OpenSpace.Client.CrewPoll;
using Content.OpenSpace.Server.CrewPoll;
using Content.OpenSpace.Shared.CrewPoll;
using Content.Client.UserInterface.Fragments;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._OpenSpace;

public sealed class CrewPollTest : InteractionTest
{
    [Test]
    public async Task RegisteredCrewVoteOnceAndOnlyCommandCanPublish()
    {
        Assert.That(PoolManager.Client, Does.Contain(typeof(Content.OpenSpace.Client.Entry.EntryPoint).Assembly));
        Assert.That(PoolManager.Server, Does.Contain(typeof(Content.OpenSpace.Server.Entry.EntryPoint).Assembly));
        Assert.That(PoolManager.Shared, Does.Contain(typeof(Content.OpenSpace.Shared.Entry.EntryPoint).Assembly));
        var pda = await Spawn("PassengerPDA", PlayerCoords);
        var loader = SEntMan.GetEntity(pda);
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var records = SEntMan.System<StationRecordsSystem>();
        var access = SEntMan.System<SharedAccessSystem>();
        var card = SEntMan.GetComponent<PdaComponent>(loader).ContainedId!.Value;
        var program = NetEntity.Invalid;

        await Server.WaitAssertion(() =>
        {
            var cartridge = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<CrewPollCartridgeComponent>(loader);
            Assert.That(cartridge, Is.Not.Null);
            program = SEntMan.GetNetEntity(cartridge!.Value.Owner);
            ui.OpenUi(loader, PdaUiKey.Key, SPlayer);
        });
        await RunTicks(15);
        await SendBui(PdaUiKey.Key, new CartridgeLoaderUiMessage(program, CartridgeUiMessageAction.Activate), pda);

        CrewPollUiState State()
        {
            Assert.That(ui.TryGetUiState<CrewPollUiState>(loader, PdaUiKey.Key, out var state), Is.True);
            return state!;
        }

        Task Send(CartridgeMessageEvent message) => SendBui(PdaUiKey.Key, new CartridgeUiMessage(message), pda);

        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.NoRecord));
            SEnsureComp<StationRecordsComponent>(MapData.Grid);
            var key = records.AddRecordEntry(MapData.Grid.Owner, new GeneralStationRecord { Name = "Passenger" });
            records.SetIdKey(loader, key);
        });

        var create = new CrewPollCreateMessage(Guid.Empty, " Destination? ", [" Moon ", "Mars"], 1);
        await Send(create);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Idle));
            Assert.That(State().CanCreate, Is.False);
            Assert.That(access.TrySetTags(card, ["Command"]), Is.True);
        });

        await Send(new CrewPollCreateMessage(Guid.Empty, "Question", ["Yes", " yes "], 1));
        await Server.WaitAssertion(() => Assert.That(State().CanCreate, Is.True));
        var fragment = CEntMan.GetComponent<UIFragmentComponent>(CEntMan.GetEntity(program)).Ui!.GetUIFragmentRoot();
        var submit = fragment.FindControl<Button>("Submit");
        await ClickControl(fragment.FindControl<Button>("CreateTile"));
        await Client.WaitAssertion(() =>
        {
            Assert.That(fragment.FindControl<BoxContainer>("Editor").Visible, Is.True);
            fragment.FindControl<LineEdit>("QuestionInput").SetText(create.Question, true);
            var inputs = fragment.FindControl<BoxContainer>("OptionInputs");
            ((LineEdit) inputs.GetChild(0)).SetText(create.Options[0], true);
            Assert.That(submit.Disabled, Is.True);
            ((LineEdit) inputs.GetChild(1)).SetText(create.Options[1], true);
            fragment.FindControl<OptionButton>("Duration").SelectId(1);
            Assert.That(submit.Disabled, Is.False);
        });
        await ClickControl(submit);
        await RunTicks(15);
        var id = Guid.Empty;
        await Server.WaitAssertion(() =>
        {
            var state = State();
            Assert.That(state.Status, Is.EqualTo(CrewPollStatus.Open));
            Assert.That(state.Question, Is.EqualTo("Destination?"));
            Assert.That(state.Options, Is.EqualTo(new[] { "Moon", "Mars" }));
            id = state.PollId;
            Assert.That(access.TrySetTags(card, []), Is.True);
        });

        await Send(new CrewPollVoteMessage(Guid.Empty, 0));
        await Send(new CrewPollVoteMessage(id, 2));
        await Server.WaitAssertion(() => Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Open)));
        await ClickControl(fragment.FindControl<BoxContainer>("Choices").GetChild(1));
        await ClickControl(submit);
        await RunTicks(15);
        await Send(new CrewPollVoteMessage(id, 0));
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Voted));
            Assert.That(State().Results, Is.Null);
        });

        await CloseBui(PdaUiKey.Key, pda);

        // Changing both the device and the registered ID must not grant the same player another vote.
        pda = await Spawn("PassengerPDA", PlayerCoords);
        loader = SEntMan.GetEntity(pda);
        await Server.WaitAssertion(() =>
        {
            var key = records.AddRecordEntry(MapData.Grid.Owner, new GeneralStationRecord { Name = "Second crew member" });
            records.SetIdKey(loader, key);
            var cartridge = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<CrewPollCartridgeComponent>(loader);
            program = SEntMan.GetNetEntity(cartridge!.Value.Owner);
            ui.OpenUi(loader, PdaUiKey.Key, SPlayer);
        });
        await RunTicks(15);
        await SendBui(PdaUiKey.Key, new CartridgeLoaderUiMessage(program, CartridgeUiMessageAction.Activate), pda);
        await Send(new CrewPollVoteMessage(id, 0));
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().PollId, Is.EqualTo(id));
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Voted));
        });

        await RunTicks(61 * SGameTiming.TickRate);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Closed));
            Assert.That(State().Results, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(State().History.Length, Is.EqualTo(1));
        });

        var secondCard = SEntMan.GetComponent<PdaComponent>(loader).ContainedId!.Value;
        await Server.WaitAssertion(() => Assert.That(access.TrySetTags(secondCard, ["Command"]), Is.True));
        await RunTicks(35);
        fragment = CEntMan.GetComponent<UIFragmentComponent>(CEntMan.GetEntity(program)).Ui!.GetUIFragmentRoot();
        submit = fragment.FindControl<Button>("Submit");
        await ClickControl(fragment.FindControl<Button>("CreateTile"));
        await Client.WaitAssertion(() =>
        {
            fragment.FindControl<LineEdit>("QuestionInput").SetText("Continue the expedition?", true);
            Assert.That(submit.Disabled, Is.False, "An empty answer list must use the three standard answers.");
        });
        await ClickControl(submit);
        await RunTicks(15);
        var secondId = Guid.Empty;
        await Server.WaitAssertion(() =>
        {
            secondId = State().PollId;
            Assert.That(secondId, Is.Not.EqualTo(id));
            Assert.That(State().DefaultOptions, Is.True);
            Assert.That(State().Options, Is.EqualTo(new[] { "crew-poll-for", "crew-poll-against", "crew-poll-abstain" }));
            Assert.That(State().History.Length, Is.EqualTo(1));
            Assert.That(State().CanCancel, Is.True);
            Assert.That(access.TrySetTags(secondCard, []), Is.True);
        });
        await Send(new CrewPollCancelMessage(secondId, "Unauthorized"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Open));
            Assert.That(access.TrySetTags(secondCard, ["Command"]), Is.True);
        });
        await Send(new CrewPollCancelMessage(id, "Stale poll"));
        await Send(new CrewPollCancelMessage(secondId, "  "));
        await Server.WaitAssertion(() => Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Open)));
        await ClickControl(fragment.FindControl<Button>("CancelPoll"));
        await Client.WaitAssertion(() =>
        {
            Assert.That(submit.Disabled, Is.True);
            fragment.FindControl<LineEdit>("CancellationReason").SetText("Incorrect question", true);
            Assert.That(submit.Disabled, Is.False);
        });

        // Both server mutations happen before the next client snapshot, so CanCancel stays true.
        var replacedId = secondId;
        CrewPollUiState replacementState = null;
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(loader, new CartridgeUiMessage(
                new CrewPollCancelMessage(replacedId, "Replaced by command")) { Actor = SPlayer });
            SEntMan.EventBus.RaiseLocalEvent(loader, new CartridgeUiMessage(
                new CrewPollCreateMessage(replacedId, "Replacement poll", [], 1)) { Actor = SPlayer });
            Assert.That(State().CanCancel, Is.True);
            secondId = State().PollId;
            Assert.That(secondId, Is.Not.EqualTo(replacedId));
            replacementState = State();
        });
        await Client.WaitAssertion(() =>
        {
            // Apply only the latest approved snapshot, without an intermediate closed-poll update.
            ((CrewPollUiFragment) fragment).UpdateState(replacementState);
            Assert.That(fragment.FindControl<BoxContainer>("Cancellation").Visible, Is.False,
                "The cancellation form belongs to the previous ballot.");
            Assert.That(fragment.FindControl<LineEdit>("CancellationReason").Text, Is.Empty,
                "A reason written for the previous ballot must not be reused.");
            Assert.That(submit.Disabled, Is.True, "No vote has been selected for the replacement ballot.");
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Open));
            Assert.That(State().CanCancel, Is.True);
        });
        await ClickControl(fragment.FindControl<Button>("CancelPoll"));
        await Client.WaitAssertion(() =>
        {
            Assert.That(submit.Disabled, Is.True);
            fragment.FindControl<LineEdit>("CancellationReason").SetText("Incorrect question", true);
        });
        await ClickControl(submit);
        await RunTicks(15);
        await Send(new CrewPollVoteMessage(secondId, 0));
        await Send(new CrewPollCancelMessage(secondId, "Repeated cancellation"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(State().Status, Is.EqualTo(CrewPollStatus.Cancelled));
            Assert.That(State().CancellationReason, Is.EqualTo("Incorrect question"));
            Assert.That(State().History.Length, Is.EqualTo(3));
            Assert.That(State().History[0].Counts, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(State().History[1].Counts, Is.EqualTo(new[] { 0, 0, 0 }));
            Assert.That(State().History[1].CancellationReason, Is.EqualTo("Replaced by command"));
            Assert.That(State().History[2].Counts, Is.EqualTo(new[] { 0, 0, 0 }));
        });
        await RunTicks(35);
        await Server.WaitAssertion(() => Assert.That(State().History.Length, Is.EqualTo(3),
            "Completed ballots must only be archived once."));
        await ClickControl(fragment.FindControl<Button>("HistoryTile"));
        await Client.WaitAssertion(() =>
            Assert.That(fragment.FindControl<BoxContainer>("HistoryList").ChildCount, Is.EqualTo(6)));
        await CloseBui(PdaUiKey.Key, pda);
    }
}
