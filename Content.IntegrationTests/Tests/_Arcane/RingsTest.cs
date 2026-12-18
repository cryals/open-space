#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Common.PDA;
using Content.Arcane.Server.Rings;
using Content.Arcane.Shared.Rings;
using Content.Client.PDA;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.PDA.Ringer;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Content.Shared.Stunnable;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class RingsTest : InteractionTest
{
    private bool _requiresClothingLayers;

    protected override string PlayerPrototype => _requiresClothingLayers ? "MobHuman" : base.PlayerPrototype;

    public override Task DoSetup()
    {
        // Select the real wearer before the base setup posts spawning to the game thread.
        _requiresClothingLayers =
            TestContext.CurrentContext.Test.MethodName == nameof(PhysicalPairingIsIdempotentAndDoesNotRing);
        return base.DoSetup();
    }

    [Test]
    public async Task PhysicalPairingIsIdempotentAndDoesNotRing()
    {
        await SpawnTarget("DeskBell");
        var pda = ToServer(await PlaceInHands("ClearPDA"));
        await Server.WaitAssertion(() =>
        {
            if (SEntMan.GetComponent<PdaComponent>(pda).ContainedId is { } id)
                SEntMan.DeleteEntity(id);
        });
        await RunTicks(2);
        await Interact();
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedIdCardSystem>().TryFindIdCard(SPlayer, out _), Is.False);
            var bell = SEntMan.GetComponent<RingsBellComponent>(STarget!.Value);
            var receiver = SEntMan.GetComponent<RingsReceiverComponent>(pda);
            Assert.That(receiver.Links, Has.Count.EqualTo(1));
            Assert.That(bell.Receivers, Has.Count.EqualTo(1));
            Assert.That(bell.Number, Is.Positive);
            Assert.That(receiver.Links[bell.Receivers[pda]].Entry.Number, Is.EqualTo(bell.Number));
            Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));
            Assert.That(bell.NextBroadcast, Is.EqualTo(TimeSpan.Zero));
        });

        const string wornName = "Rings Belt Caller";
        await Server.WaitPost(() =>
        {
            var id = SEntMan.SpawnAttachedTo("PassengerIDCard", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<SharedIdCardSystem>().TryChangeFullName(id, wornName), Is.True);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(pda,
                SEntMan.GetComponent<PdaComponent>(pda).IdSlot, id, SPlayer), Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, pda, "belt", silent: true, force: true), Is.True);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
        });

        await RunSeconds(1.1f);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.IsUiOpen(pda, PdaUiKey.Key), Is.False);
            Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).NextNotification, Is.GreaterThan(STiming.CurTime));
            Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.False, "Ding must not also play the ringtone.");
        });
        await AssertCaller(wornName);

        const string heldName = "Rings Held Caller";
        var heldCard = ToServer(await PlaceInHands("PassengerIDCard"));
        await Server.WaitPost(() =>
            Assert.That(SEntMan.System<SharedIdCardSystem>().TryChangeFullName(heldCard, heldName), Is.True));
        await RunSeconds(3.1f);
        await Activate();
        await AssertCaller(heldName);

        async Task AssertCaller(string expected)
        {
            await RunTicks(8);
            await Client.WaitAssertion(() =>
            {
                var history = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
                Assert.That(history.Any(entry => entry.Msg.Channel == ChatChannel.Notifications &&
                    entry.Msg.Message.Contains(expected, StringComparison.Ordinal)), Is.True);
            });
        }
    }

    [Test]
    public async Task OneToManyAndManyToOneRespectBothDelaysAndCleanup()
    {
        var first = await SpawnTarget("DeskBell");
        var a = ToServer(await PlaceInHands("PassengerPDA"));
        await Interact();
        await Drop();
        var b = ToServer(await PlaceInHands("SecurityPDA"));
        await Interact();
        var second = await SpawnTarget("DeskBell");
        await Interact();
        var unrelated = ToServer(await Spawn("PassengerPDA"));
        await RunSeconds(1.1f);

        await Activate(first);
        var receiver = SEntMan.GetComponent<RingsReceiverComponent>(b);
        var firstBell = SEntMan.GetComponent<RingsBellComponent>(ToServer(first));
        var secondBell = SEntMan.GetComponent<RingsBellComponent>(ToServer(second));
        var deadline = receiver.NextNotification;
        var broadcast = firstBell.NextBroadcast;
        Assert.That(firstBell.Receivers, Has.Count.EqualTo(2));
        Assert.That(receiver.Links, Has.Count.EqualTo(2));
        Assert.That(firstBell.Number, Is.Not.EqualTo(secondBell.Number));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(a).NextNotification, Is.GreaterThan(STiming.CurTime));
        Assert.That(deadline, Is.GreaterThan(STiming.CurTime));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(unrelated).NextNotification, Is.EqualTo(TimeSpan.Zero));

        await Activate(second);
        Assert.That(secondBell.NextBroadcast, Is.GreaterThan(STiming.CurTime));
        Assert.That(receiver.NextNotification, Is.EqualTo(deadline));
        await RunSeconds(1.1f);
        await Activate(first);
        Assert.That(firstBell.NextBroadcast, Is.EqualTo(broadcast));
        Assert.That(receiver.NextNotification, Is.EqualTo(deadline));

        await Server.WaitPost(() => SEntMan.DeleteEntity(a));
        Assert.That(firstBell.Receivers.Keys, Is.EquivalentTo(new[] { b }));
        var id = firstBell.Receivers[b];
        await Server.WaitPost(() => SEntMan.DeleteEntity(ToServer(first)));
        Assert.That(receiver.Links[id].Bell, Is.Null);
        Assert.That(receiver.Links[id].Entry.Available, Is.False);
        Assert.That(receiver.Links[secondBell.Receivers[b]].Entry.Available, Is.True);
    }

    [Test]
    public async Task EditingUnlinkAndMasterSwitchViaRealPda()
    {
        var bell = await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("PassengerPDA");
        var pda = ToServer(handset);
        await Interact();
        var receiver = SEntMan.GetComponent<RingsReceiverComponent>(pda);
        var original = receiver.Links.Single().Value.Entry;
        var loader = SEntMan.System<CartridgeLoaderSystem>();
        var program = loader.TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);

        async Task Edit(string note, bool enabled)
        {
            await SendBui(PdaUiKey.Key, new CartridgeUiMessage(
                new RingsEditMessage(original.Id, note, RingsColor.Blue, RingsTone.Pda, enabled)), handset);
        }

        await Edit(new string('x', RingsEntry.MaxNoteLength + 1), false);
        await Edit("line\nbreak", false);
        Assert.That(receiver.Links[original.Id].Entry, Is.EqualTo(original));
        await Edit("  Cargo  ", false);
        var row = receiver.Links[original.Id].Entry;
        Assert.That(row.Note, Is.EqualTo("Cargo"));
        Assert.That(row.Enabled, Is.False);
        Assert.That(row.Color, Is.EqualTo(RingsColor.Blue));
        Assert.That(row.Tone, Is.EqualTo(RingsTone.Pda));
        await Activate(bell);
        Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));

        await Edit("Cargo", true);
        await SendBui(PdaUiKey.Key, new RingsSettingsMessage(false), handset);
        Assert.That(receiver.Enabled, Is.False);
        await RunSeconds(3.1f);
        await Activate(bell);
        Assert.That(receiver.NextNotification, Is.EqualTo(TimeSpan.Zero));

        await SendBui(PdaUiKey.Key, new RingsSettingsMessage(true), handset);
        await RunSeconds(3.1f);
        await Activate(bell);
        Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.True);

        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new RingsUnlinkMessage(original.Id)), handset);
        Assert.That(receiver.Links, Is.Empty);
        Assert.That(SEntMan.GetComponent<RingsBellComponent>(ToServer(bell)).Receivers, Is.Empty);
        await CloseBui(PdaUiKey.Key, handset);
        await Interact();
        var restored = receiver.Links.Single().Value.Entry;
        Assert.That(restored.Id, Is.Not.EqualTo(original.Id));
        Assert.That(restored, Is.EqualTo(original with { Id = restored.Id }));
    }

    [Test]
    public async Task SilentLoaderSuppressesEvenTheBellOverride()
    {
        await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("NavyCaptainPDA");
        var pda = ToServer(handset);
        await Interact();
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).Links, Has.Count.EqualTo(1));
        Assert.That(SEntMan.GetComponent<CartridgeLoaderComponent>(pda).NotificationsEnabled, Is.False);
        await RunSeconds(1.1f);
        await Activate();
        Assert.That(SEntMan.GetComponent<RingsBellComponent>(STarget!.Value).NextBroadcast, Is.GreaterThan(STiming.CurTime));
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).NextNotification, Is.EqualTo(TimeSpan.Zero));
        Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.False);

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        var program = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(window!.RingsNotifications.Visible, Is.True);
            Assert.That(window.RingsNotifications.Disabled, Is.True);
            Assert.That(window.RingsNotifications.Pressed, Is.False);
            Assert.That(window.RingsNotifications.ToolTip, Is.EqualTo(Loc.GetString("rings-notifications-unavailable")));
        });
        await SendBui(PdaUiKey.Key, new RingsSettingsMessage(false), handset);
        Assert.That(SEntMan.GetComponent<RingsReceiverComponent>(pda).Enabled, Is.True,
            "The unavailable control must not change the stored preference.");
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            var labels = Descendants<Label>(window!.ProgramView).Select(label => label.Text).ToArray();
            Assert.That(labels, Does.Contain(Loc.GetString("rings-notifications-unavailable")));
            Assert.That(labels, Does.Contain(Loc.GetString("rings-off")));
            Assert.That(labels, Does.Not.Contain(Loc.GetString("rings-on")));
        });
    }

    [Test]
    public async Task SettingsRecoverFromRejectedEditAndTrackCartridge()
    {
        var handset = await PlaceInHands("PassengerPDA");
        var pda = ToServer(handset);
        var cartridge = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            cartridge = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;
            SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer);
        });
        await RunTicks(15);
        CheckBox checkBox = null!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            checkBox = window!.RingsNotifications;
            Assert.That(checkBox.Visible, Is.True);
            Assert.That(checkBox.Pressed, Is.True);
            checkBox.Mode = BaseButton.ActionMode.Press;
        });

        await Server.WaitPost(() => SEntMan.EnsureComponent<StunnedComponent>(SPlayer));
        await ClickControl(checkBox);
        await RunTicks(8);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(window!.RingsNotifications.Pressed, Is.True);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<StunnedComponent>(SPlayer);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(cartridge, out var container), Is.True);
            Assert.That(containers.Remove(cartridge, container!, force: true), Is.True);
        });
        await RunTicks(8);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(window!.RingsNotifications.Visible, Is.False);
        });

        await CloseBui(PdaUiKey.Key, handset);
        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(window!.RingsNotifications.Visible, Is.False);
        });
    }

    [Test]
    public async Task BellToneDoesNotOverlapAnActivePdaRingtone()
    {
        var pda = ToServer(await PlaceInHands("PassengerPDA"));
        const string bell = "/Audio/Items/desk_bell_ring.ogg";

        int BellSounds() => SEntMan.EntityQuery<AudioComponent, TransformComponent>()
            .Count(pair => pair.Item1.FileName == bell && pair.Item2.ParentUid == pda);

        async Task WaitForRingtoneToEnd()
        {
            // Ringtone scheduling may finish before the last audio entity is retired.
            // That entity can still play on clients during the network audio buffer.
            var maxTicks = (int) Math.Ceiling(5f / TickPeriod);
            const int tickStep = 5;
            for (var elapsed = 0; elapsed <= maxTicks; elapsed += tickStep)
            {
                var ready = false;
                await Server.WaitAssertion(() =>
                {
                    var ringer = SEntMan.GetComponent<RingerComponent>(pda);
                    ready = !ringer.Active &&
                            !SEntMan.System<SharedAudioSystem>().IsPlaying(ringer.LastRingtoneNote);
                });
                if (ready)
                    return;

                if (elapsed + tickStep <= maxTicks)
                    await RunTicks(tickStep);
            }

            Assert.Fail("The previous PDA alert did not finish in five seconds of game time.");
        }

        await Server.WaitAssertion(() =>
        {
            var ringer = SEntMan.System<RingerSystem>();
            ringer.RingerPlayRingtone(pda);
            Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.True);

            ringer.RingerPlayRingtone(pda, new SoundPathSpecifier(bell));
            Assert.That(BellSounds(), Is.Zero);
        });

        await WaitForRingtoneToEnd();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<RingerComponent>(pda).Active, Is.False);
            SEntMan.System<RingerSystem>().RingerPlayRingtone(pda, new SoundPathSpecifier(bell));
            Assert.That(BellSounds(), Is.EqualTo(1));
            SEntMan.System<RingerSystem>().RingerPlayRingtone(pda, new SoundPathSpecifier(bell));
            Assert.That(BellSounds(), Is.EqualTo(1), "A playing one-shot must not overlap a second one.");
            var component = SEntMan.GetComponent<RingerComponent>(pda);
            SEntMan.System<RingerSystem>().RingerPlayRingtone(pda);
            Assert.That(component.Active, Is.True, "The usual notification must take priority over the one-shot.");
            Assert.That(component.OverrideAudio, Is.Null, "Starting the ringtone must stop the one-shot.");
        });

        await RunTicks(8);
        await Server.WaitAssertion(() => Assert.That(BellSounds(), Is.Zero));
    }

    [Test]
    public async Task RowsReachOpenRingsWithoutEnteringReplicatedPdaState()
    {
        await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("PassengerPDA");
        await Interact();
        var pda = ToServer(handset);
        var row = SEntMan.GetComponent<RingsReceiverComponent>(pda).Links.Single().Value.Entry;
        var program = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);
        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(
            new RingsEditMessage(row.Id, "Maintenance counter", row.Color, row.Tone, row.Enabled)), handset);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.TryGetUiState<BoundUserInterfaceState>(pda, PdaUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.InstanceOf<CartridgeLoaderUiState>());
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(Descendants<Label>(window!.ProgramView).Any(label => label.Text == "Maintenance counter"), Is.True);
        });

        // Closing and reopening still obtains current data without saving it in the shell's state.
        await CloseBui(PdaUiKey.Key, handset);
        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
            Assert.That(Descendants<Label>(window!.ProgramView).Any(label => label.Text == "Maintenance counter"), Is.True);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.TryGetUiState<BoundUserInterfaceState>(pda, PdaUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.InstanceOf<CartridgeLoaderUiState>());
        });
    }

    [Test]
    public async Task ChangingLanguageUpdatesPdaSettingsAndProgramBeforeOpeningRings()
    {
        var handset = await PlaceInHands("PassengerPDA");
        var pda = ToServer(handset);
        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);

        var cfg = Client.CfgMan;
        var oldCulture = "ru-RU";
        try
        {
            await Client.WaitAssertion(() =>
            {
                oldCulture = cfg.GetCVar(CVars.LocCultureName);
                Assert.That(TryFindWindow<PdaMenu>(out var window), Is.True);
                var menu = window!;
                cfg.SetCVar(CVars.LocCultureName, "en-US");
                var tile = Descendants<PdaProgramItem>(menu).Single(item => item.ToolTip == "Rings");
                Assert.That(menu.RingsNotifications.Text, Is.EqualTo("Rings notifications"));
                cfg.SetCVar(CVars.LocCultureName, "ru-RU");
                Assert.That(tile.ToolTip, Is.EqualTo("Звонки"));
                Assert.That(menu.RingsNotifications.Text, Is.EqualTo("Уведомления о звонках"));
                Assert.That(menu.RingsNotifications.Pressed, Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CVars.LocCultureName, oldCulture));
        }
    }

    [Test]
    public async Task ChangingLanguageUpdatesOpenEditorWithoutLosingDraft()
    {
        await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("PassengerPDA");
        await Interact();
        var pda = ToServer(handset);
        var program = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);
        await RunTicks(15);

        PdaMenu window = null!;
        Button row = null!;
        var cfg = Client.CfgMan;
        var oldCulture = "ru-RU";
        try
        {
            await Client.WaitAssertion(() =>
            {
                oldCulture = cfg.GetCVar(CVars.LocCultureName);
                Assert.That(TryFindWindow<PdaMenu>(out var open), Is.True);
                window = open!;
                cfg.SetCVar(CVars.LocCultureName, "en-US");
                Assert.That(Descendants<Label>(window.ProgramView).Any(label => label.Text == "My bells"), Is.True);
                row = Descendants<Button>(window.ProgramView).Single(button => button.ToolTip?.Contains("Bell", StringComparison.Ordinal) == true);
                row.Mode = BaseButton.ActionMode.Press;
            });
            await ClickControl(row);
            await Client.WaitAssertion(() =>
            {
                var note = Descendants<LineEdit>(window.ProgramView).Single();
                var tone = Descendants<OptionButton>(window.ProgramView).Single();
                var enabled = Descendants<CheckBox>(window.ProgramView).Single();
                note.Text = "Unsaved cargo label";
                tone.SelectId((int) RingsTone.Pda);
                enabled.Pressed = false;

                cfg.SetCVar(CVars.LocCultureName, "ru-RU");
                Assert.Multiple(() =>
                {
                    Assert.That(Descendants<LineEdit>(window.ProgramView).Single(), Is.SameAs(note));
                    Assert.That(note.Text, Is.EqualTo("Unsaved cargo label"));
                    Assert.That(note.PlaceHolder, Is.EqualTo("Звонок"));
                    Assert.That(window.ProgramTitle.LabelText, Is.EqualTo("Звонки"));
                    Assert.That(tone.SelectedId, Is.EqualTo((int) RingsTone.Pda));
                    Assert.That(Descendants<Label>(tone).Any(label => label.Text == "Звук КПК"), Is.True);
                    Assert.That(enabled.Pressed, Is.False);
                    Assert.That(enabled.Text, Is.EqualTo("Принимать звонки"));
                });

                window.ShowHealthScan(default);
                var medTekTitle = window.ProgramTitle.LabelText;
                cfg.SetCVar(CVars.LocCultureName, "en-US");
                Assert.That(window.IsOnHealthScanView, Is.True);
                Assert.That(window.ProgramTitle.LabelText, Is.EqualTo(medTekTitle));
            });
        }
        finally
        {
            await Client.WaitPost(() => cfg.SetCVar(CVars.LocCultureName, oldCulture));
        }
    }

    [TestCase("  Cargo  ", "rings-save")]
    [TestCase("Discard this draft", "rings-back")]
    public async Task ReturningToListWithoutChangesRefreshesNotificationStatus(string input, string exitKey)
    {
        await SpawnTarget("DeskBell");
        var handset = await PlaceInHands("PassengerPDA");
        await Interact();
        var pda = ToServer(handset);
        var receiver = SEntMan.GetComponent<RingsReceiverComponent>(pda);
        var original = receiver.Links.Single().Value.Entry;
        var program = SEntMan.System<CartridgeLoaderSystem>().TryGetProgram<RingsCartridgeComponent>(pda)!.Value.Owner;

        await Server.WaitPost(() => SUiSys.OpenUi(pda, PdaUiKey.Key, SPlayer));
        await RunTicks(15);
        await SendBui(PdaUiKey.Key,
            new CartridgeLoaderUiMessage(SEntMan.GetNetEntity(program), CartridgeUiMessageAction.Activate),
            handset);
        var saved = original with { Note = "Cargo" };
        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(
            new RingsEditMessage(saved.Id, saved.Note, saved.Color, saved.Tone, saved.Enabled)), handset);
        Assert.That(receiver.Links[saved.Id].Entry, Is.EqualTo(saved));

        PdaMenu window = null!;
        Button row = null!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PdaMenu>(out var open), Is.True);
            window = open!;
            row = Descendants<Button>(window.ProgramView)
                .Single(button => button.ToolTip?.Contains("Cargo", StringComparison.Ordinal) == true);
            row.Mode = BaseButton.ActionMode.Press;
        });
        await ClickControl(row);

        // A previously sent snapshot can carry an old setting while its edited row is unchanged.
        // Keep the authoritative preference enabled and deliver the old snapshot to the editor.
        await Server.WaitPost(() => SUiSys.ServerSendUiMessage(pda, PdaUiKey.Key,
            new RingsSnapshotMessage(false, true, [saved]), SPlayer));
        await RunTicks(15);

        Button exit = null!;
        await Client.WaitAssertion(() =>
        {
            Descendants<LineEdit>(window.ProgramView).Single().Text = input;
            exit = Descendants<Button>(window.ProgramView)
                .Single(button => button.Text == Loc.GetString(exitKey));
            exit.Mode = BaseButton.ActionMode.Press;
        });
        await ClickControl(exit);
        await RunTicks(15);

        await Client.WaitAssertion(() =>
        {
            Assert.That(Descendants<LineEdit>(window.ProgramView), Is.Empty);
            var labels = Descendants<Label>(window.ProgramView).Select(label => label.Text).ToArray();
            Assert.That(labels, Does.Contain(Loc.GetString("rings-on")));
            Assert.That(labels, Does.Not.Contain(Loc.GetString("rings-muted")));
        });
        Assert.That(receiver.Enabled, Is.True);
        Assert.That(receiver.Links[saved.Id].Entry, Is.EqualTo(saved));
    }

    private static IEnumerable<T> Descendants<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T candidate)
                yield return candidate;

            foreach (var nested in Descendants<T>(child))
                yield return nested;
        }
    }
}
