using System.Collections.Generic;
using Content.Arcane.Shared.NoticeBoard;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Content.Trauma.Shared.Paper;
using Robust.Shared.Collections;
using Robust.Shared.Containers;
using Robust.Shared.Timing;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Arcane.Server.NoticeBoard;

public sealed partial class NoticeBoardSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActivatableUISystem _activatableUi = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ISharedAdminLogManager _logs = default!;
    [Dependency] private SharedNoticeBoardInteractionSystem _notices = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private const StorageComponent.StorageUiKey BoardKey = StorageComponent.StorageUiKey.Key;
    private const PaperUiKey PaperKey = PaperUiKey.Key;

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<NoticeBoardComponent>(BoardKey, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<NoticeBoardReadMessage>(OnRead);
            subs.Event<NoticeBoardTakeMessage>(OnTake);
        });

        SubscribeLocalEvent<NoticeBoardComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<NoticeBoardComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<BlockReadingComponent, ComponentStartup>(OnReadingBlocked);
        SubscribeLocalEvent<EntityRenamedEvent>(OnRenamed);
    }

    private void OnOpened(Entity<NoticeBoardComponent> board, ref BoundUIOpenedEvent args)
        => Refresh(board);

    private void OnClosed(Entity<NoticeBoardComponent> board, ref BoundUIClosedEvent args)
    {
        if (!TerminatingOrDeleted(board) && !_ui.IsUiOpen(board.Owner, BoardKey))
            _ui.SetUiState(board.Owner, BoardKey, null);

        if (!TryComp<StorageComponent>(board, out var storage))
            return;

        foreach (var item in storage.Container.ContainedEntities)
        {
            if (!TerminatingOrDeleted(item) && CanRead(item))
                _ui.CloseUi(item, PaperKey, args.Actor);
        }
    }

    private void OnReadingBlocked(Entity<BlockReadingComponent> reader, ref ComponentStartup args)
    {
        // BlockReadingSystem prevents new opens. Close only this reader's already open pinned sheets.
        var toClose = new ValueList<EntityUid>();
        foreach (var (item, key) in _ui.GetActorUis(reader.Owner))
        {
            if (key is PaperUiKey.Key && _notices.IsPinned(item))
                toClose.Add(item);
        }

        foreach (var item in toClose)
            _ui.CloseUi(item, PaperKey, reader.Owner);
    }

    private void OnInserted(Entity<NoticeBoardComponent> board, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != StorageComponent.ContainerId)
            return;

        // A window opened while the paper was held must not keep its editable presentation after pinning.
        if (!TerminatingOrDeleted(args.Entity) && CanRead(args.Entity))
            _ui.CloseUi(args.Entity, PaperKey);

        Refresh(board);
    }

    private void OnRemoved(Entity<NoticeBoardComponent> board, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != StorageComponent.ContainerId)
            return;

        if (!TerminatingOrDeleted(args.Entity) && CanRead(args.Entity))
            _ui.CloseUi(args.Entity, PaperKey);

        Refresh(board);
    }

    private void OnRenamed(ref EntityRenamedEvent args)
    {
        if (_storage.TryGetContainingStorage(args.Uid, out var storage) && HasComp<NoticeBoardComponent>(storage.Value.Owner))
            Refresh(storage.Value.Owner);
    }

    private bool CanRead(EntityUid item)
        => HasComp<PaperComponent>(item) && _ui.HasUi(item, PaperKey);

    private void Refresh(EntityUid board)
    {
        if (TerminatingOrDeleted(board) || !TryComp<StorageComponent>(board, out var storage) ||
            !_ui.IsUiOpen(board, BoardKey))
            return;

        var entries = new List<NoticeBoardEntry>(storage.Container.ContainedEntities.Count);
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (TerminatingOrDeleted(item))
                continue;

            entries.Add(CreateEntry(item));
        }

        _ui.SetUiState(board, BoardKey, new NoticeBoardState(entries.ToArray()));
    }

    private NoticeBoardEntry CreateEntry(EntityUid item)
    {
        var metadata = MetaData(item);
        // Preserve the actual override even if it happens to match the server's default localized name.
        var literal = (EntityManager.GetComponentState(EntityManager.EventBus, metadata, null, GameTick.Zero)
            as MetaDataComponentState)?.Name;
        return new NoticeBoardEntry(GetNetEntity(item), metadata.EntityPrototype?.ID, literal, CanRead(item));
    }

    private bool Validate(EntityUid board, EntityUid user, NetEntity request, out EntityUid item)
    {
        item = default;
        if (TerminatingOrDeleted(board) || TerminatingOrDeleted(user) ||
            !_ui.IsUiOpen(board, BoardKey, user) ||
            !_blocker.CanInteract(user, board) || !_blocker.CanComplexInteract(user) ||
            !_interaction.IsAccessible(user, board) || !_interaction.InRangeUnobstructed(user, board) ||
            !TryComp<StorageComponent>(board, out var storage) ||
            !TryGetEntity(request, out var target) || target is not { } uid || TerminatingOrDeleted(uid) ||
            !storage.Container.Contains(uid) || !_blocker.CanInteract(user, uid))
            return false;

        item = uid;
        return true;
    }

    private void OnRead(Entity<NoticeBoardComponent> board, ref NoticeBoardReadMessage args)
    {
        if (!Validate(board, args.Actor, args.Item, out var item) || !CanRead(item) ||
            _ui.IsUiOpen(item, PaperKey, args.Actor) || !TryComp<ActivatableUIComponent>(item, out var activatable))
            return;

        _activatableUi.InteractUI(args.Actor, item, activatable, PaperKey);
    }

    private void OnTake(Entity<NoticeBoardComponent> board, ref NoticeBoardTakeMessage args)
    {
        if (!Validate(board, args.Actor, args.Item, out var item))
            return;

        if (!_hands.TryGetEmptyHand(args.Actor, out _))
        {
            _ui.ServerSendUiMessage(board.Owner, BoardKey, new NoticeBoardHandsFullMessage(), args.Actor);
            return;
        }

        if (!_hands.TryPickupAnyHand(args.Actor, item))
            return;

        _logs.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.Actor):player} took {ToPrettyString(item):item} down from {ToPrettyString(board):entity}");
    }
}
