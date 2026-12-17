using Content.Arcane.Server.Paint;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Whiteboard;

public sealed partial class WhiteboardSystem : EntitySystem
{
    private const string RagSolution = "absorbed";

    private static readonly ProtoId<TagPrototype> RagTag = "Rag";
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<ReagentPrototype> Ethanol = "Ethanol";
    private static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LogIdle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LogLimit = TimeSpan.FromSeconds(5);

    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActivatableUISystem _activation = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private PaintSurfaceSystem _paint = default!;
    [Dependency] private PaintLogSystem _logs = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, (TimeSpan Until, int Count)> _rate = new();
    private readonly Dictionary<EntityUid, PaintSession> _sessions = new();
    private readonly List<EntityUid> _flush = new();
    private readonly List<EntityUid> _expired = new();
    private TimeSpan _nextMaintenance;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WhiteboardComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WhiteboardComponent, PaintSurfaceImageReplacedEvent>(OnImageReplaced);
        SubscribeLocalEvent<WhiteboardComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WhiteboardComponent, BeforeActivatableUIOpenEvent>(OnBeforeUiOpen);
        SubscribeLocalEvent<WhiteboardComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<WhiteboardComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<WhiteboardComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.BuiEvents<WhiteboardComponent>(WhiteboardUiKey.Key, subs => subs.Event<WhiteboardStrokeMessage>(OnStroke));
    }

    private void OnStartup(Entity<WhiteboardComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.SavedPixels is not { } pixels || ent.Comp.SavedPalette is not { } palette ||
            !TryComp<PaintSurfaceComponent>(ent, out var surface))
            return;

        if (!PaintImage.IsValidSize(surface.Size) || pixels.Length != surface.Size.X * surface.Size.Y)
            return;

        var image = new PaintImage(surface.Size.X, surface.Size.Y, new List<Color>(palette), (byte[]) pixels.Clone());
        _paint.SetImage((ent.Owner, surface), image, preserveCanvas: true);
    }

    private void OnImageReplaced(Entity<WhiteboardComponent> ent, ref PaintSurfaceImageReplacedEvent args)
    {
        // A log entry describes edits made to one version of the picture.
        Flush(ent.Owner);

        if (!args.PreserveCanvas)
        {
            ent.Comp.Generation++;
            if (_ui.IsUiOpen(ent.Owner, WhiteboardUiKey.Key))
                SendGeneration(ent);
        }

        if (args.Image.Palette[0] == PaintImage.Quantize(args.Background) &&
            Array.TrueForAll(args.Image.Pixels, pixel => pixel == 0))
        {
            ent.Comp.SavedPixels = null;
            ent.Comp.SavedPalette = null;
            return;
        }

        SaveImage(ent.Comp, args.Image);
    }

    private void OnInteractUsing(Entity<WhiteboardComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !CanReach(ent, args.User))
            return;

        if (HasComp<WhiteboardMarkerComponent>(args.Used) && TryComp<ActivatableUIComponent>(ent, out var activatable))
        {
            args.Handled = _activation.InteractUI(args.User, ent.Owner, activatable);
        }
        else if (_tags.HasTag(args.Used, RagTag))
        {
            args.Handled = true;
            TryWipe(ent, args.User, args.Used);
        }
    }

    private void OnUiOpened(Entity<WhiteboardComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (Equals(args.UiKey, WhiteboardUiKey.Key))
            SendGeneration(ent);
    }

    private void SendGeneration(Entity<WhiteboardComponent> ent)
        => _ui.SetUiState(ent.Owner, WhiteboardUiKey.Key, new WhiteboardUiState(ent.Comp.Generation));

    private void OnBeforeUiOpen(Entity<WhiteboardComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        if (CanReach(ent, args.User) && _ui.IsUiOpen(ent.Owner, WhiteboardUiKey.Key, args.User))
            _ui.ServerSendUiMessage(ent.Owner, WhiteboardUiKey.Key, new WhiteboardReopenMessage(), args.User);
    }

    private bool CanReach(EntityUid board, EntityUid actor)
        => !TerminatingOrDeleted(board) && !TerminatingOrDeleted(actor) &&
           !EntityManager.IsQueuedForDeletion(board) && !EntityManager.IsQueuedForDeletion(actor) &&
           _blocker.CanInteract(actor, board) && _interaction.IsAccessible(actor, board) &&
           _interaction.InRangeUnobstructed(actor, board);

    private bool AcceptRate(EntityUid actor)
    {
        var now = _timing.RealTime;
        var bucket = _rate.GetValueOrDefault(actor);
        if (bucket.Until <= now)
            bucket = (now + RateWindow, 0);
        if (bucket.Count >= WhiteboardRules.MessagesPerSecond)
            return false;

        _rate[actor] = (bucket.Until, bucket.Count + 1);
        return true;
    }

    private void OnStroke(Entity<WhiteboardComponent> ent, ref WhiteboardStrokeMessage args)
    {
        var actor = args.Actor;
        if (args.Generation != ent.Comp.Generation || !AcceptRate(actor) || !CanReach(ent, actor) ||
            !_ui.IsUiOpen(ent.Owner, WhiteboardUiKey.Key, actor) ||
            _hands.GetActiveItem(actor) is not { } marker || TerminatingOrDeleted(marker) ||
            EntityManager.IsQueuedForDeletion(marker) || !HasComp<WhiteboardMarkerComponent>(marker) ||
            !TryComp<PaintSurfaceComponent>(ent, out var surface) || surface.Image is not { } image ||
            args.Points == null || !WhiteboardRules.ValidStroke(args.Points, args.Color, image.Size))
            return;

        if (!args.Erase && image.Palette.Count == PaintImage.MaxPaletteSize &&
            !image.Palette.Contains(PaintImage.Quantize(args.Color)) &&
            WhiteboardRules.CompactPalette(image) is { } compact &&
            _paint.SetImage((ent.Owner, surface), compact, preserveCanvas: true))
        {
            image = compact;
        }

        // The picker can sample the background; a full palette can also map nearby colors to index zero.
        // FindOrAddColor is a read-only nearest-color lookup when all slots are occupied.
        var erasing = args.Erase || (image.Palette.Count == PaintImage.MaxPaletteSize
            ? image.FindOrAddColor(args.Color, out _) == 0
            : PaintImage.Quantize(args.Color) == image.Palette[0]);

        // Palette compaction can replace the image and end the previous audit session.
        var existingSession = _sessions.TryGetValue(ent.Owner, out var session) &&
                              session.Actor == actor && session.Erase == erasing;
        var beforeErase = erasing && !existingSession ? image.Clone() : null;

        var changed = _paint.ApplyStroke((ent.Owner, surface), args.Points, PaintShape.Freehand, 1,
            PaintBrushStyle.Round, 0, args.Color, args.Erase);
        if (changed <= 0)
            return;

        if (erasing)
            ent.Comp.LastEraser = actor;
        else
            ent.Comp.LastPainter = actor;

        var now = _timing.RealTime;
        if (!existingSession)
        {
            Flush(ent.Owner);
            session = new PaintSession(actor, erasing, now, now, 0, beforeErase ?? image.Clone());
        }
        else if (!erasing)
        {
            session = session with { Snapshot = image.Clone() };
        }

        _sessions[ent.Owner] = session with { LastChange = now, Pixels = session.Pixels + changed };

        // Include the last stroke before clearing the image, which can flush this session.
        if (Array.TrueForAll(image.Pixels, pixel => pixel == 0))
            ResetEmptyPalette(ent, surface, image);
        else
            SaveImage(ent.Comp, image);
    }

    private void ResetEmptyPalette(Entity<WhiteboardComponent> ent, PaintSurfaceComponent surface, PaintImage image)
    {
        if (image.Palette.Count > 1)
            _paint.SetImage((ent.Owner, surface), new PaintImage(image.Width, image.Height, surface.Background),
                preserveCanvas: true);

        ent.Comp.SavedPixels = null;
        ent.Comp.SavedPalette = null;
    }

    private static void SaveImage(WhiteboardComponent board, PaintImage image)
    {
        board.SavedPalette = image.Palette;
        board.SavedPixels = image.Pixels;
    }

    private void TryWipe(Entity<WhiteboardComponent> ent, EntityUid actor, EntityUid rag)
    {
        if (!TryComp<PaintSurfaceComponent>(ent, out var surface) || surface.Image is not { } image)
            return;

        // Older saved boards can be blank but still have a full palette. Clearing unused ink is free.
        if (Array.TrueForAll(image.Pixels, pixel => pixel == 0))
        {
            ResetEmptyPalette(ent, surface, image);
            return;
        }

        if (!_solutions.TryGetSolution(rag, RagSolution, out var container, out var solution))
        {
            _popup.PopupEntity(Loc.GetString("whiteboard-rag-too-dry"), ent.Owner, actor);
            return;
        }

        var (water, ethanol) = WhiteboardRules.WipeCost(solution.GetTotalPrototypeQuantity(Ethanol),
            ent.Comp.MinimumWater, ent.Comp.EthanolResidue);
        if (solution.GetTotalPrototypeQuantity(Water) < water)
        {
            _popup.PopupEntity(Loc.GetString("whiteboard-rag-too-dry"), ent.Owner, actor);
            return;
        }

        // Check both quantities before touching the shared solution. Remove by prototype, including reagent metadata.
        _solutions.RemoveReagent(container.Value, Water.Id, water);
        if (ethanol > FixedPoint2.Zero)
            _solutions.RemoveReagent(container.Value, Ethanol.Id, ethanol);

        // A successful whole-board replacement invalidates pending strokes from every viewer.
        _paint.SetImage((ent.Owner, surface), new PaintImage(image.Width, image.Height, surface.Background));
        ent.Comp.LastEraser = actor;
        _logs.LogWhiteboardErased(ent.Owner, actor, image);
        _popup.PopupEntity(Loc.GetString("whiteboard-wiped"), ent.Owner, actor);
    }

    private void OnUiClosed(Entity<WhiteboardComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, WhiteboardUiKey.Key))
            return;

        if (_sessions.TryGetValue(ent.Owner, out var session) && session.Actor == args.Actor)
            Flush(ent.Owner);
    }

    private void OnShutdown(Entity<WhiteboardComponent> ent, ref ComponentShutdown args)
        => Flush(ent.Owner);

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        foreach (var board in _sessions.Keys)
            _flush.Add(board);
        FlushQueued();
        _rate.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.RealTime;
        if (now < _nextMaintenance)
            return;
        _nextMaintenance = now + RateWindow;

        foreach (var (key, session) in _sessions)
        {
            if (now - session.LastChange >= LogIdle || now - session.Start >= LogLimit)
                _flush.Add(key);
        }
        FlushQueued();

        foreach (var (actor, bucket) in _rate)
        {
            if (bucket.Until <= now)
                _expired.Add(actor);
        }
        foreach (var actor in _expired)
            _rate.Remove(actor);
        _expired.Clear();
    }

    private void FlushQueued()
    {
        foreach (var key in _flush)
            Flush(key);
        _flush.Clear();
    }

    private void Flush(EntityUid board)
    {
        if (!_sessions.Remove(board, out var session))
            return;

        if (session.Erase)
            _logs.LogWhiteboardPixelErase(board, session.Actor, session.Pixels, session.Snapshot);
        else
            _logs.LogPainting(board, session.Actor, session.Pixels, session.Snapshot);
    }

    private readonly record struct PaintSession(
        EntityUid Actor,
        bool Erase,
        TimeSpan Start,
        TimeSpan LastChange,
        int Pixels,
        PaintImage Snapshot);
}
