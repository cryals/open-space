using Content.Arcane.Shared.Paint;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Crayon;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;

namespace Content.Arcane.Server.Paint;

public sealed partial class PaintSurfaceSystem : SharedPaintSurfaceSystem
{
    private const int MaxMessagesPerSecond = 40;
    private const int MaxUndoSteps = 20;

    [Dependency] private PaintLogSystem _paintLog = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedChargesSystem _charges = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private readonly Dictionary<(EntityUid Surface, EntityUid User), int> _unlogged = new();
    private readonly Dictionary<(EntityUid Surface, EntityUid User), List<UndoStep>> _undo = new();
    private readonly Dictionary<EntityUid, (TimeSpan Start, int Count)> _rate = new();
    private readonly Dictionary<(EntityUid Surface, EntityUid User), (int Sequence, int Stroke)> _sequences = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PaintSurfaceComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<PaintSurfaceComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        Subs.BuiEvents<PaintSurfaceComponent>(PaintUiKey.Key,
            subs =>
            {
                subs.Event<PaintStrokeMessage>(OnStroke);
                subs.Event<PaintUndoMessage>(OnUndo);
                subs.Event<PaintFinishMessage>(OnFinish);
            });
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _rate.Clear();
        _sequences.Clear();
        _undo.Clear();
        _unlogged.Clear();
    }

    private bool CheckRate(EntityUid user)
    {
        var now = Timing.RealTime;
        if (!_rate.TryGetValue(user, out var entry) || now - entry.Start >= TimeSpan.FromSeconds(1))
        {
            _rate[user] = (now, 1);
            return true;
        }

        if (entry.Count >= MaxMessagesPerSecond)
            return false;

        _rate[user] = (entry.Start, entry.Count + 1);
        return true;
    }

    private void OnStroke(Entity<PaintSurfaceComponent> ent, ref PaintStrokeMessage args)
    {
        var user = args.Actor;
        if (CanEdit(ent, user) && CheckRate(user) && AcceptSequence(ent.Owner, user, args))
            TryStroke(ent, user, args);

        _ui.ServerSendUiMessage(ent.Owner, PaintUiKey.Key, new PaintStrokeAckMessage(args.Sequence, Timing.CurTick), user);
    }

    private bool CanEdit(Entity<PaintSurfaceComponent> ent, EntityUid user)
        => !TerminatingOrDeleted(ent) && !TerminatingOrDeleted(user) &&
           !EntityManager.IsQueuedForDeletion(ent) && !EntityManager.IsQueuedForDeletion(user) &&
           _ui.IsUiOpen(ent.Owner, PaintUiKey.Key, user) &&
           _blocker.CanInteract(user, ent.Owner) && _interaction.IsAccessible(user, ent.Owner) &&
           _interaction.InRangeUnobstructed(user, ent.Owner);

    private bool AcceptSequence(EntityUid surface, EntityUid user, PaintStrokeMessage args)
    {
        var key = (surface, user);
        if (args.Sequence <= 0 || args.StrokeId <= 0 ||
            _sequences.TryGetValue(key, out var previous) &&
            (args.Sequence <= previous.Sequence || args.StrokeId < previous.Stroke))
            return false;

        _sequences[key] = (args.Sequence, args.StrokeId);
        return true;
    }

    private static bool ValidColor(Color color)
        => float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) &&
           float.IsFinite(color.A) && color.R is >= 0 and <= 1 && color.G is >= 0 and <= 1 &&
           color.B is >= 0 and <= 1 && color.A is >= 0 and <= 1;

    private void TryStroke(Entity<PaintSurfaceComponent> ent, EntityUid user, PaintStrokeMessage args)
    {
        if (ent.Comp.Finished
            || args.Points == null || !ValidColor(args.Color)
            || ent.Comp.Image is not { } image
            || !TryGetActiveTool(user, out var maybeTool)
            || !Enum.IsDefined(args.Shape)
            || !Enum.IsDefined(args.Style)
            || !PaintBrush.IsValidStroke(args.Points, args.Shape, image.Size))
            return;

        var tool = maybeTool.Value;
        if (args.BrushSize is < 1 or > PaintBrush.MaxBrushSize
            || args.BrushSize < tool.Comp.MinBrushSize
            || args.BrushSize > tool.Comp.MaxBrushSize
            || args.Erase && !tool.Comp.CanErase)
            return;

        var pixelBudget = GetPixelBudget(tool);
        if (HasComp<LimitedChargesComponent>(tool) && _charges.IsEmpty(tool.Owner) || !HasPaint(tool) || pixelBudget <= 0)
        {
            _popup.PopupEntity(Loc.GetString("paint-tool-empty", ("tool", tool.Owner)), user, user);
            return;
        }

        var key = (ent.Owner, user);
        var step = GetUndoStep(key, args.StrokeId);
        var color = GetToolColor(tool, args.Color);
        var changed = ApplyStroke(ent,
            args.Points,
            args.Shape,
            args.BrushSize,
            args.Style,
            args.Sequence,
            color,
            args.Erase,
            step.Changes,
            pixelBudget);

        if (changed == 0)
            return;

        CommitUndoStep(key, step);
        _unlogged[key] = _unlogged.GetValueOrDefault(key) + changed;
        UseCharges(tool, user, changed);
        UsePaint(tool, changed);
    }

    private int GetPixelBudget(Entity<PaintToolComponent> tool)
    {
        long budget = int.MaxValue;
        if (tool.Comp.PixelsPerCharge > 0 && HasComp<LimitedChargesComponent>(tool))
            budget = (long) _charges.GetCurrentCharges(tool.Owner) * tool.Comp.PixelsPerCharge - tool.Comp.PixelDebt;
        if (tool.Comp.ColorMode == PaintColorMode.Solution && tool.Comp.PixelsPerUnit > 0)
        {
            if (tool.Comp.Solution is not { } name || !Solutions.TryGetSolution(tool.Owner, name, out _, out var solution))
                return 0;
            var paintBudget = ((long) solution.Volume.Value * tool.Comp.PixelsPerUnit + tool.Comp.PaintCredit)
                              / FixedPoint2.New(1).Value;
            budget = Math.Min(budget, paintBudget);
        }
        return (int) Math.Clamp(budget, 0, int.MaxValue);
    }

    private void UsePaint(Entity<PaintToolComponent> tool, int pixels)
    {
        if (tool.Comp.ColorMode != PaintColorMode.Solution
            || tool.Comp.PixelsPerUnit <= 0
            || tool.Comp.Solution is not { } solutionName
            || !Solutions.TryGetSolution(tool.Owner, solutionName, out var solution, out _))
            return;

        var debt = (long) pixels * FixedPoint2.New(1).Value - tool.Comp.PaintCredit;
        // Round payment up, retaining prepaid fractions so transferring paint cannot reuse an unpaid stroke.
        var hundredths = (Math.Max(0, debt) + tool.Comp.PixelsPerUnit - 1) / tool.Comp.PixelsPerUnit;
        var units = FixedPoint2.FromHundredths((int) hundredths);
        tool.Comp.PaintCredit = (int) (hundredths * tool.Comp.PixelsPerUnit - debt);
        if (units > 0)
            Solutions.SplitSolution(solution.Value, units);
    }

    private UndoStep GetUndoStep((EntityUid Surface, EntityUid User) key, int strokeId)
    {
        if (_undo.TryGetValue(key, out var steps) && steps.Count > 0 && steps[^1].StrokeId == strokeId)
            return steps[^1];

        return new UndoStep(strokeId);
    }

    private void CommitUndoStep((EntityUid Surface, EntityUid User) key, UndoStep step)
    {
        if (!_undo.TryGetValue(key, out var steps))
            _undo[key] = steps = new List<UndoStep>();
        if (steps.Count > 0 && ReferenceEquals(steps[^1], step))
            return;
        steps.Add(step);
        if (steps.Count > MaxUndoSteps)
            steps.RemoveAt(0);
    }

    private void OnUndo(Entity<PaintSurfaceComponent> ent, ref PaintUndoMessage args)
    {
        var user = args.Actor;
        if (!CanEdit(ent, user) || ent.Comp.Finished || !TryGetActiveTool(user, out _) ||
            !CheckRate(user) || !_undo.TryGetValue((ent.Owner, user), out var steps))
            return;

        while (steps.Count > 0)
        {
            var step = steps[^1];
            steps.RemoveAt(steps.Count - 1);
            if (step.Changes.Count == 0)
                continue;

            RestorePixels(ent, step.Changes);
            break;
        }
    }

    private void OnFinish(Entity<PaintSurfaceComponent> ent, ref PaintFinishMessage args)
    {
        var user = args.Actor;
        if (!CanEdit(ent, user) || ent.Comp.Finished || ent.Comp.Image is not { } image ||
            !CheckRate(user) || !TryGetActiveTool(user, out _) || args.Title == null ||
            args.Title.Length > PaintFinishMessage.MaxTitleLength)
            return;

        foreach (var character in args.Title)
        {
            if (char.IsControl(character))
                return;
        }

        var trimmed = args.Title.Trim();
        string? title = trimmed.Length == 0 ? null : trimmed;
        var displayTitle = title ?? Loc.GetString("paint-untitled");

        FlushLog(ent, user);
        SetFinished(ent, title, Identity.Name(user, EntityManager), "paint-finished-name");
        _popup.PopupEntity(Loc.GetString("paint-finished-popup", ("title", displayTitle)), user, user);
        _paintLog.LogFinished(ent.Owner, user, displayTitle, image);
    }

    public void SetFinished(Entity<PaintSurfaceComponent> ent, string? title, string? artist, LocId nameFormat)
    {
        ent.Comp.Finished = true;
        ent.Comp.Title = title;
        ent.Comp.Artist = artist;
        Dirty(ent);

        ClearUndo(ent.Owner);
        _metaData.SetEntityName(ent.Owner, Loc.GetString(nameFormat, ("title", title ?? Loc.GetString("paint-untitled"))));
    }

    public override bool SetImage(Entity<PaintSurfaceComponent> ent, PaintImage image)
        => SetImage(ent, image, preserveCanvas: false);

    /// <summary>
    /// Preserve the input generation only for internal palette maintenance or initial restoration.
    /// </summary>
    internal bool SetImage(Entity<PaintSurfaceComponent> ent, PaintImage image, bool preserveCanvas)
    {
        if (!base.SetImage(ent, image))
            return false;

        ClearUndo(ent.Owner);
        var ev = new PaintSurfaceImageReplacedEvent(image, ent.Comp.Background, preserveCanvas);
        RaiseLocalEvent(ent.Owner, ref ev);
        return true;
    }

    private void ClearUndo(EntityUid surface)
    {
        var keys = new List<(EntityUid, EntityUid)>();
        foreach (var key in _undo.Keys)
        {
            if (key.Surface == surface)
                keys.Add(key);
        }

        foreach (var key in keys)
        {
            _undo.Remove(key);
        }
    }

    private void UseCharges(Entity<PaintToolComponent> tool, EntityUid user, int pixels)
    {
        if (tool.Comp.PixelsPerCharge <= 0 || !HasComp<LimitedChargesComponent>(tool))
            return;

        tool.Comp.PixelDebt += pixels;
        var cost = tool.Comp.PixelDebt / tool.Comp.PixelsPerCharge;
        tool.Comp.PixelDebt %= tool.Comp.PixelsPerCharge;
        if (cost <= 0)
            return;

        _charges.TryUseCharges(tool.Owner, cost);

        if (!_charges.IsEmpty(tool.Owner) || !TryComp<CrayonComponent>(tool, out var crayon) || !crayon.DeleteEmpty)
            return;

        _popup.PopupEntity(Loc.GetString("crayon-interact-used-up-text", ("owner", tool.Owner)), user, user);
        QueueDel(tool);
    }

    private void OnUiClosed(EntityUid uid, PaintSurfaceComponent component, BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, PaintUiKey.Key))
            return;

        FlushLog((uid, component), args.Actor);
        _undo.Remove((uid, args.Actor));
        _sequences.Remove((uid, args.Actor));
    }

    private void OnShutdown(Entity<PaintSurfaceComponent> ent, ref ComponentShutdown args)
    {
        var users = new List<EntityUid>();
        foreach (var (surface, user) in _unlogged.Keys)
        {
            if (surface == ent.Owner)
                users.Add(user);
        }

        foreach (var user in users)
        {
            FlushLog(ent, user);
        }

        ClearUndo(ent.Owner);
        var sequences = new List<(EntityUid Surface, EntityUid User)>();
        foreach (var key in _sequences.Keys)
        {
            if (key.Surface == ent.Owner)
                sequences.Add(key);
        }
        foreach (var key in sequences)
            _sequences.Remove(key);
    }

    private void FlushLog(Entity<PaintSurfaceComponent> ent, EntityUid user)
    {
        if (!_unlogged.Remove((ent.Owner, user), out var pixels) || ent.Comp.Image is not { } image)
            return;

        _paintLog.LogPainting(ent.Owner, user, pixels, image);
    }

    private sealed partial class UndoStep(int strokeId)
    {
        public readonly int StrokeId = strokeId;
        public readonly Dictionary<int, (byte Old, byte New)> Changes = new();
    }
}

[ByRefEvent]
public readonly record struct PaintSurfaceImageReplacedEvent(PaintImage Image, Color Background, bool PreserveCanvas);
