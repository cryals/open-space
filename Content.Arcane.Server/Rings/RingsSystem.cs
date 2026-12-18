using Content.Arcane.Common.PDA;
using Content.Arcane.Shared.Rings;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.CartridgeLoader;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Rings;

/// <summary>
/// Pairs handsets by physical interaction only. Delivery is indexed by the pressed bell,
/// independent of station, map, department, ID access and whether the app is open.
/// </summary>
public sealed partial class RingsSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private CartridgeLoaderSystem _loader = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;

    private int _lastBellNumber;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<RingsBellComponent, InteractUsingEvent>(OnPair);
        SubscribeLocalEvent<RingsBellComponent, InteractionSuccessEvent>(OnRing);
        SubscribeLocalEvent<RingsBellComponent, ComponentShutdown>(OnBellShutdown);
        SubscribeLocalEvent<RingsReceiverComponent, ComponentShutdown>(OnReceiverShutdown);
        SubscribeLocalEvent<RingsReceiverComponent, PdaRequestUpdateInterfaceMessage>(OnSettingsRequest);
        SubscribeLocalEvent<RingsReceiverComponent, RingsSettingsMessage>(OnSettingsChanged);
        SubscribeLocalEvent<RingsCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<RingsCartridgeComponent, CartridgeMessageEvent>(OnEdit);
        SubscribeLocalEvent<RingsCartridgeComponent, CartridgeAddedEvent>(OnAdded);
        SubscribeLocalEvent<RingsCartridgeComponent, CartridgeRemovedEvent>(OnRemoved);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _lastBellNumber = 0;
    }

    private void OnPair(Entity<RingsBellComponent> bell, ref InteractUsingEvent args)
    {
        if (args.Handled
            || !TryComp<RingsReceiverComponent>(args.Used, out var receiver)
            || !_loader.HasProgram<RingsCartridgeComponent>(args.Used)
            || !_hands.TryGetActiveItem(args.User, out var held)
            || held != args.Used
            || !_blocker.CanUseHeldEntity(args.User, args.Used)
            || !CanReach(args.User, bell.Owner))
            return;

        args.Handled = true;
        if (bell.Comp.Receivers.ContainsKey(args.Used))
        {
            _popup.PopupEntity(Loc.GetString("rings-already-paired"), bell.Owner, args.User);
            return;
        }

        if (receiver.Links.Count >= receiver.MaxLinks || bell.Comp.Receivers.Count >= bell.Comp.MaxReceivers)
        {
            var reason = receiver.Links.Count >= receiver.MaxLinks ? "rings-pda-full" : "rings-bell-full";
            _popup.PopupEntity(Loc.GetString(reason), bell.Owner, args.User);
            return;
        }

        // Lazily allocate a stable round-wide display number, not a remote pairing credential.
        if (bell.Comp.Number == 0)
            bell.Comp.Number = ++_lastBellNumber;

        var entry = new RingsEntry(++receiver.LastRowId, bell.Comp.Number);
        receiver.Links.Add(entry.Id, new RingsLink(bell.Owner, entry));
        bell.Comp.Receivers.Add(args.Used, entry.Id);
        _popup.PopupEntity(Loc.GetString("rings-paired", ("bell", entry.Label())), bell.Owner, args.User);
        Refresh((args.Used, receiver));
    }

    private void OnRing(Entity<RingsBellComponent> bell, ref InteractionSuccessEvent args)
    {
        var now = _timing.CurTime;
        if (bell.Comp.Receivers.Count == 0 || now < bell.Comp.NextBroadcast)
            return;

        bell.Comp.NextBroadcast = now + bell.Comp.BroadcastDelay;
        var caller = FindCallerName(args.User);
        foreach (var (uid, id) in bell.Comp.Receivers)
        {
            if (TerminatingOrDeleted(uid)
                || !TryComp<RingsReceiverComponent>(uid, out var receiver)
                || !receiver.Enabled
                || now < receiver.NextNotification
                || !receiver.Links.TryGetValue(id, out var link)
                || link.Bell != bell.Owner
                || !link.Entry.Enabled
                || !TryComp<CartridgeLoaderComponent>(uid, out var loader)
                || !loader.NotificationsEnabled)
                continue;

            receiver.NextNotification = now + receiver.NotificationDelay;
            // A notification can reach any current carrier; notes stay in the Rings UI.
            var label = Loc.GetString("rings-label",
                ("name", Loc.GetString("rings-bell")),
                ("number", link.Entry.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var text = string.IsNullOrWhiteSpace(caller)
                ? label
                : Loc.GetString("rings-caller", ("bell", label), ("name", caller));

            // The PDA formats the generic bell label and the caller's ID name as plain text.
            _loader.SendNotification(uid,
                Loc.GetString("rings-program"),
                text,
                loader,
                link.Entry.Tone == RingsTone.Bell ? receiver.BellSound : null,
                includeNested: true);
        }
    }

    private string? FindCallerName(EntityUid user)
    {
        if (_idCards.TryFindIdCard(user, out var card))
            return card.Comp.FullName;

        // The standard ID lookup does not include PDAs worn on the belt.
        return _inventory.TryGetSlotEntity(user, "belt", out var belt)
            && HasComp<PdaComponent>(belt.Value)
            && _idCards.TryGetIdCard(belt.Value, out card)
                ? card.Comp.FullName
                : null;
    }

    private bool CanReach(EntityUid user, EntityUid target)
    {
        return !TerminatingOrDeleted(user) && !TerminatingOrDeleted(target)
            && !EntityManager.IsQueuedForDeletion(target)
            && _blocker.CanInteract(user, target)
            && _interaction.IsAccessible(user, target)
            && _interaction.InRangeUnobstructed(user, target);
    }

    private bool CanEdit(EntityUid pda, EntityUid actor)
    {
        return _ui.IsUiOpen(pda, PdaUiKey.Key, actor) && CanReach(actor, pda);
    }

    private void OnSettingsRequest(Entity<RingsReceiverComponent> ent, ref PdaRequestUpdateInterfaceMessage args)
    {
        if (PdaUiKey.Key.Equals(args.UiKey) && CanEdit(ent.Owner, args.Actor))
            SendSettings(ent, args.Actor);
    }

    private void OnSettingsChanged(Entity<RingsReceiverComponent> ent, ref RingsSettingsMessage args)
    {
        if (!PdaUiKey.Key.Equals(args.UiKey) || !_ui.IsUiOpen(ent.Owner, PdaUiKey.Key, args.Actor))
            return;

        if (!CanEdit(ent.Owner, args.Actor)
            || !_loader.HasProgram<RingsCartridgeComponent>(ent.Owner)
            || !TryComp<CartridgeLoaderComponent>(ent.Owner, out var loader)
            || !loader.NotificationsEnabled)
        {
            SendSettings(ent, args.Actor);
            return;
        }

        ent.Comp.Enabled = args.Enabled;
        SendSettings(ent);
        Refresh(ent);
    }

    private void SendSettings(Entity<RingsReceiverComponent> ent, EntityUid? actor = null)
    {
        var available = _loader.HasProgram<RingsCartridgeComponent>(ent.Owner);
        var allowed = TryComp<CartridgeLoaderComponent>(ent.Owner, out var loader) && loader.NotificationsEnabled;
        var state = new RingsSettingsMessage(available && ent.Comp.Enabled, available, allowed);
        if (actor is { } recipient)
            _ui.ServerSendUiMessage(ent.Owner, PdaUiKey.Key, state, recipient);
        else if (_ui.IsUiOpen(ent.Owner, PdaUiKey.Key))
            _ui.ServerSendUiMessage(ent.Owner, PdaUiKey.Key, state);
    }

    private void OnUiReady(Entity<RingsCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        if (TryComp<RingsReceiverComponent>(args.Loader.Owner, out var receiver))
            Refresh((args.Loader.Owner, receiver));
    }

    private void OnEdit(Entity<RingsCartridgeComponent> program, ref CartridgeMessageEvent args)
    {
        var pda = GetEntity(args.LoaderUid);
        if (!TryComp<RingsReceiverComponent>(pda, out var receiver)
            || !TryComp<CartridgeLoaderComponent>(pda, out var loader)
            || loader.ActiveProgram != program.Owner
            || !CanEdit(pda, args.Actor))
            return;

        switch (args)
        {
            case RingsRefreshMessage:
                _ui.ServerSendUiMessage(pda, PdaUiKey.Key,
                    CreateSnapshot(receiver, loader.NotificationsEnabled), args.Actor);
                return;

            case RingsEditMessage edit:
                if (!receiver.Links.TryGetValue(edit.Id, out var link)
                    || link.Bell == null
                    || !Enum.IsDefined(edit.Color)
                    || !Enum.IsDefined(edit.Tone)
                    || edit.Note == null
                    || edit.Note.Length > RingsEntry.MaxNoteLength
                    || Array.Exists(edit.Note.ToCharArray(), char.IsControl))
                    return;

                receiver.Links[edit.Id] = link with
                {
                    Entry = link.Entry with
                    {
                        Note = edit.Note.Trim(),
                        Color = edit.Color,
                        Tone = edit.Tone,
                        Enabled = edit.Enabled,
                    },
                };
                break;

            case RingsUnlinkMessage unlink:
                if (!receiver.Links.Remove(unlink.Id, out var removed))
                    return;

                if (TryComp<RingsBellComponent>(removed.Bell, out var bell))
                    bell.Receivers.Remove(pda);
                break;

            default:
                return;
        }

        Refresh((pda, receiver));
    }

    private void Refresh(Entity<RingsReceiverComponent> ent)
    {
        if (TerminatingOrDeleted(ent.Owner)
            || !_ui.IsUiOpen(ent.Owner, PdaUiKey.Key)
            || !TryComp<CartridgeLoaderComponent>(ent.Owner, out var loader)
            || !HasComp<RingsCartridgeComponent>(loader.ActiveProgram))
            return;

        RingsSnapshotMessage? snapshot = null;
        foreach (var actor in _ui.GetActors(ent.Owner, PdaUiKey.Key))
        {
            if (!CanReach(actor, ent.Owner))
                continue;

            snapshot ??= CreateSnapshot(ent.Comp, loader.NotificationsEnabled);
            _ui.ServerSendUiMessage(ent.Owner, PdaUiKey.Key, snapshot, actor);
        }
    }

    private static RingsSnapshotMessage CreateSnapshot(RingsReceiverComponent receiver, bool notificationsAllowed)
    {
        var entries = new List<RingsEntry>(receiver.Links.Count);
        foreach (var link in receiver.Links.Values)
            entries.Add(link.Entry);

        return new RingsSnapshotMessage(receiver.Enabled, notificationsAllowed, entries);
    }

    private void OnBellShutdown(Entity<RingsBellComponent> bell, ref ComponentShutdown args)
    {
        foreach (var (pda, id) in bell.Comp.Receivers)
        {
            if (!TryComp<RingsReceiverComponent>(pda, out var receiver)
                || !receiver.Links.TryGetValue(id, out var link))
                continue;

            receiver.Links[id] = new RingsLink(null, link.Entry with { Available = false });
            Refresh((pda, receiver));
        }

        bell.Comp.Receivers.Clear();
    }

    private void OnAdded(Entity<RingsCartridgeComponent> program, ref CartridgeAddedEvent args)
    {
        if (TryComp<RingsReceiverComponent>(args.Loader.Owner, out var receiver))
            SendSettings((args.Loader.Owner, receiver));
    }

    private void OnRemoved(Entity<RingsCartridgeComponent> program, ref CartridgeRemovedEvent args)
    {
        var pda = args.Loader.Owner;
        if (TerminatingOrDeleted(pda) || !TryComp<RingsReceiverComponent>(pda, out var receiver))
            return;

        if (!_loader.HasProgram<RingsCartridgeComponent>(args.Loader.AsNullable()))
            ClearLinks((pda, receiver));

        SendSettings((pda, receiver));
    }

    private void OnReceiverShutdown(Entity<RingsReceiverComponent> ent, ref ComponentShutdown args)
    {
        ClearLinks(ent);
    }

    private void ClearLinks(Entity<RingsReceiverComponent> ent)
    {
        foreach (var link in ent.Comp.Links.Values)
        {
            if (TryComp<RingsBellComponent>(link.Bell, out var bell))
                bell.Receivers.Remove(ent.Owner);
        }

        ent.Comp.Links.Clear();
    }
}
