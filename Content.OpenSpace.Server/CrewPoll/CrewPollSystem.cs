using Content.OpenSpace.Shared.CrewPoll;
using Content.Server.CartridgeLoader.Cartridges;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.Containers;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.OpenSpace.Server.CrewPoll;

/// <summary>
/// Runs ballots for the station that issued the inserted ID, including crew away on shuttles.
/// </summary>
public sealed partial class CrewPollSystem : EntitySystem
{
    private static readonly EntProtoId Program = "CrewPollCartridge";
    private static readonly ProtoId<AccessLevelPrototype> Command = "Command";

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private CartridgeLoaderSystem _loader = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private TimeSpan _nextRefresh;

    [SubscribeLocalEvent]
    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        var query = EntityQueryEnumerator<StationCrewPollComponent>();
        while (query.MoveNext(out var uid, out _))
            RemCompDeferred<StationCrewPollComponent>(uid);
        _nextRefresh = default;
    }

    [SubscribeLocalEvent(after: [typeof(ContainerFillSystem)])]
    private void OnMapInit(Entity<PdaComponent> ent, ref MapInitEvent args)
    {
        if (TryComp<CartridgeLoaderComponent>(ent, out var loader)
            && _loader.HasProgram<CrewManifestCartridgeComponent>((ent, loader))
            && !_loader.HasProgram<CrewPollCartridgeComponent>((ent, loader)))
            _loader.InstallProgram((ent, loader), Program, deinstallable: false);
    }

    [SubscribeLocalEvent]
    private void OnReady(Entity<CrewPollCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        ent.Comp.UiReady = true;
        Refresh(args.Loader);
    }

    [SubscribeLocalEvent]
    private void OnDeactivated(Entity<CrewPollCartridgeComponent> ent, ref CartridgeDeactivatedEvent args)
    {
        ent.Comp.UiReady = false;
    }

    [SubscribeLocalEvent]
    private void OnClosed(Entity<PdaComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey.Equals(PdaUiKey.Key)
            && TryComp<CartridgeLoaderComponent>(ent, out var loader)
            && TryComp<CrewPollCartridgeComponent>(loader.ActiveProgram, out var cartridge))
            cartridge.UiReady = false;
    }

    /// <inheritdoc />
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextRefresh)
            return;

        // Access changes, card swaps and expiry can happen without a cartridge message.
        _nextRefresh = _timing.CurTime + TimeSpan.FromSeconds(1);
        var polls = EntityQueryEnumerator<StationCrewPollComponent>();
        while (polls.MoveNext(out var station, out var poll))
            CompleteExpired(station, poll);
        var query = EntityQueryEnumerator<ActiveUserInterfaceComponent, CartridgeLoaderComponent>();
        while (query.MoveNext(out var uid, out _, out var loader))
        {
            if (TryComp<CrewPollCartridgeComponent>(loader.ActiveProgram, out var cartridge) && cartridge.UiReady)
                Refresh((uid, loader));
        }
    }

    [SubscribeLocalEvent]
    private void OnMessage(Entity<CrewPollCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        var uid = GetEntity(args.LoaderUid);
        if (!ent.Comp.UiReady
            || !TryComp<CartridgeLoaderComponent>(uid, out var loader)
            || loader.ActiveProgram != ent.Owner
            || CompOrNull<CartridgeComponent>(ent)?.LoaderUid != uid
            || !_ui.IsUiOpen(uid, PdaUiKey.Key, args.Actor)
            || !TryComp<ActorComponent>(args.Actor, out var actor))
            return;

        if (TryGetCrew(uid, out var card, out var key))
        {
            switch (args)
            {
                case CrewPollCreateMessage create:
                    TryCreate(key.OriginStation, card, args.Actor, create);
                    break;
                case CrewPollVoteMessage vote:
                    TryVote(key, actor.PlayerSession.UserId, vote);
                    break;
                case CrewPollCancelMessage cancel:
                    TryCancel(key.OriginStation, card, args.Actor, cancel);
                    break;
            }
        }

        Refresh((uid, loader));
    }

    private bool TryGetCrew(EntityUid uid, out EntityUid card, out StationRecordKey key)
    {
        card = default;
        key = default;
        if (CompOrNull<PdaComponent>(uid)?.ContainedId is not { } id
            || CompOrNull<StationRecordKeyStorageComponent>(id)?.Key is not { } record
            || TerminatingOrDeleted(record.OriginStation)
            || !TryComp<StationRecordsComponent>(record.OriginStation, out var records)
            || !_records.TryGetRecord<GeneralStationRecord>(record, out _, records))
            return false;

        card = id;
        key = record;
        return true;
    }

    private bool CanCreate(EntityUid card, EntityUid user)
    {
        return !HasComp<BlockWritingComponent>(user) && _access.UserHasAccess(card, Command);
    }

    private void TryCreate(EntityUid station, EntityUid card, EntityUid user, CrewPollCreateMessage message)
    {
        var current = CompOrNull<StationCrewPollComponent>(station);
        if (current != null)
            CompleteExpired(station, current);
        if (message.PreviousId != (current?.Id ?? Guid.Empty)
            || current != null && current.EndsAt > _timing.CurTime
            || !CanCreate(card, user)
            || !message.IsValid())
            return;

        var poll = EnsureComp<StationCrewPollComponent>(station);
        poll.Id = Guid.NewGuid();
        poll.Question = message.Question.Trim();
        poll.DefaultOptions = message.Options.Length == 0;
        poll.Options = message.GetEffectiveOptions();
        poll.Completed = false;
        poll.CancellationReason = string.Empty;
        poll.EndsAt = _timing.CurTime + TimeSpan.FromMinutes(message.Minutes);
        poll.Counts = new int[poll.Options.Length];
        poll.Voters.Clear();
        poll.Records.Clear();

        Notify(station, "crew-poll-notification", poll.Question);
    }

    private void Notify(EntityUid station, string headerKey, string question)
    {
        var header = Loc.GetString(headerKey);
        var notified = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<CrewPollCartridgeComponent, CartridgeComponent>();
        while (query.MoveNext(out _, out _, out var cartridge))
        {
            if (cartridge.LoaderUid is { } uid
                && TryGetCrew(uid, out _, out var recipient)
                && recipient.OriginStation == station && notified.Add(uid))
                _loader.SendNotification(uid, header, question, includeNested: true);
        }
    }

    private void CompleteExpired(EntityUid station, StationCrewPollComponent poll)
    {
        if (!poll.Completed && poll.EndsAt <= _timing.CurTime)
            Complete(station, poll);
    }

    private void Complete(EntityUid station, StationCrewPollComponent poll)
    {
        poll.Completed = true;
        poll.History.Add(new CrewPollResult(poll.Id, poll.Question, poll.Options, poll.DefaultOptions,
            (int[]) poll.Counts.Clone(), poll.EndsAt, poll.CancellationReason));
        Notify(station, poll.CancellationReason.Length == 0 ? "crew-poll-finished" : "crew-poll-cancelled", poll.Question);
    }

    private void TryCancel(EntityUid station, EntityUid card, EntityUid user, CrewPollCancelMessage message)
    {
        if (!TryComp<StationCrewPollComponent>(station, out var poll)
            || poll.Completed || poll.EndsAt <= _timing.CurTime || poll.Id != message.PollId
            || !CanCreate(card, user)
            || !CrewPollCreateMessage.ValidText(message.Reason, CrewPollCancelMessage.MaxReasonLength))
            return;

        poll.CancellationReason = message.Reason.Trim();
        poll.EndsAt = _timing.CurTime;
        Complete(station, poll);
    }

    private void TryVote(StationRecordKey key, NetUserId voter, CrewPollVoteMessage message)
    {
        if (!TryComp<StationCrewPollComponent>(key.OriginStation, out var poll)
            || poll.Id != message.PollId
            || message.Option < 0
            || message.Option >= poll.Counts.Length
            || GetStatus(poll, key.Id, voter) != CrewPollStatus.Open)
            return;

        poll.Counts[message.Option]++;
        poll.Records.Add(key.Id);
        poll.Voters.Add(voter);
    }

    private void Refresh(Entity<CartridgeLoaderComponent> loader)
    {
        // BasePDA has a single-user UI. Never include the selected option in its shared state.
        foreach (var user in _ui.GetActors(loader.Owner, PdaUiKey.Key))
        {
            if (!TryComp<ActorComponent>(user, out var actor))
                continue;

            var status = CrewPollStatus.NoRecord;
            var canCreate = false;
            var canCancel = false;
            StationCrewPollComponent? poll = null;
            if (TryGetCrew(loader, out var card, out var key))
            {
                poll = CompOrNull<StationCrewPollComponent>(key.OriginStation);
                if (poll != null)
                    CompleteExpired(key.OriginStation, poll);
                status = GetStatus(poll, key.Id, actor.PlayerSession.UserId);
                var command = CanCreate(card, user);
                canCreate = (status is CrewPollStatus.Idle or CrewPollStatus.Closed or CrewPollStatus.Cancelled) && command;
                canCancel = (status is CrewPollStatus.Open or CrewPollStatus.Voted) && command;
            }

            var id = poll?.Id ?? Guid.Empty;
            if (_ui.TryGetUiState<BoundUserInterfaceState>(loader.Owner, PdaUiKey.Key, out var previous)
                && previous is CrewPollUiState old
                && old.PollId == id && old.Status == status && old.CanCreate == canCreate
                && old.CanCancel == canCancel && old.History.Length == (poll?.History.Count ?? 0))
                return;

            var state = new CrewPollUiState(status, canCreate, id, poll?.Question ?? string.Empty,
                poll?.Options, poll?.EndsAt ?? default,
                status is CrewPollStatus.Closed or CrewPollStatus.Cancelled ? poll?.Counts : null,
                poll?.DefaultOptions ?? false, canCancel, poll?.CancellationReason ?? string.Empty,
                poll?.History.ToArray());
            _loader.UpdateCartridgeUiState(loader, state, loader.Comp);
            return;
        }
    }

    private CrewPollStatus GetStatus(StationCrewPollComponent? poll, uint record, NetUserId voter)
    {
        if (poll == null)
            return CrewPollStatus.Idle;

        if (poll.EndsAt <= _timing.CurTime)
            return poll.CancellationReason.Length == 0 ? CrewPollStatus.Closed : CrewPollStatus.Cancelled;

        return poll.Records.Contains(record) || poll.Voters.Contains(voter)
            ? CrewPollStatus.Voted
            : CrewPollStatus.Open;
    }
}
