using Content.Arcane.Client.Paint;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.Shared.Hands.EntitySystems;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.Timing;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Whiteboard;

[UsedImplicitly]
public sealed partial class WhiteboardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private static readonly TimeSpan SendInterval = TimeSpan.FromMilliseconds(55);
    private const int FlushPathLength = PaintBrush.MaxStrokeLength / 2;
    private const int MaxQueuedPackets = 128;

    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientGameTiming _timing = default!;

    private SharedHandsSystem _hands = default!;
    private PaintSurfaceSystem _paint = default!;
    private WhiteboardStrokeSendSystem? _sender;
    private WhiteboardWindow? _window;
    private EntityUid? _marker;
    private uint? _generation;
    private readonly List<Vector2i> _points = new(WhiteboardRules.MaxPoints);
    private readonly Queue<WhiteboardStrokeMessage> _queued = new();
    private bool _drawing;
    private bool _bridged;
    private bool _closing;
    private TimeSpan _lastBatch;
    private Color _strokeColor;
    private bool _erasing;
    private int _length;

    internal int PendingStrokePackets => _queued.Count;

    protected override void Open()
    {
        base.Open();
        _hands = EntMan.System<SharedHandsSystem>();
        _paint = EntMan.System<PaintSurfaceSystem>();
        _sender = EntMan.System<WhiteboardStrokeSendSystem>();
        var window = this.CreateDisposableControl<WhiteboardWindow>();
        var ui = EntMan.System<UserInterfaceSystem>();
        ui.RegisterControl(this, window);
        window.OnClose += OnWindowClosed;
        window.OpenEditor(ui.TryGetPosition(Owner, UiKey, out var position) ? position : null);
        _window = window;
        if (EntMan.TryGetComponent<PaintSurfaceComponent>(Owner, out var surface))
            window.SetImageSize(surface.Size);
        window.FrameUpdated += Refresh;
        window.Canvas.StrokeStarted += StartStroke;
        window.Canvas.StrokeMoved += ContinueStroke;
        window.Canvas.StrokeEnded += EndStroke;
        Refresh();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WhiteboardUiState board || _generation == board.Generation)
            return;

        _generation = board.Generation;
        // A closing editor still receives state while the sender is draining its queue.
        DiscardStrokes();
        if (_window is { } window)
            UpdateBackpressure(window);
    }

    private void DiscardStrokes()
    {
        _drawing = false;
        _bridged = false;
        _points.Clear();
        _queued.Clear();
        _length = 0;
        _window?.Canvas.EndStroke();
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not WhiteboardReopenMessage || !IsOpened || _window is not { } window)
            return;

        if (window.IsOpen)
        {
            window.MoveToFront();
            return;
        }

        if (!_closing)
            return;

        _closing = false;
        _sender?.CancelClosing(this);
        window.OpenEditor(window.Position);
        Refresh();
    }

    private EntityUid? ActiveMarker()
    {
        if (_player.LocalEntity is not { } user || _hands.GetActiveItem(user) is not { } held ||
            !EntMan.HasComponent<WhiteboardMarkerComponent>(held))
            return null;

        return held;
    }

    private void Refresh()
    {
        if (_window is not { } window)
            return;

        window.Canvas.Texture = _paint.GetTexture(Owner);

        var marker = ActiveMarker();
        if (marker != _marker)
        {
            DiscardStrokes();
            _marker = marker;
            window.SetEditable(marker != null);
        }

        var now = _timing.RealTime;
        if (_drawing && _points.Count > 1 && now - _lastBatch >= SendInterval)
            QueuePacket(true);

        if (_marker != null)
            _sender?.TrySend(_queued, now, SendMessage);

        UpdateBackpressure(window);
    }

    private void StartStroke(Vector2i first)
    {
        if (_window is not { } window || _generation == null || _marker == null || ActiveMarker() != _marker)
            return;

        if (window.Sampling)
        {
            if (EntMan.TryGetComponent<PaintSurfaceComponent>(Owner, out var surface) && surface.Image is { } image &&
                first.X >= 0 && first.X < image.Width && first.Y >= 0 && first.Y < image.Height)
                window.SampleInk(image.GetPixel(first.Y * image.Width + first.X));

            return;
        }

        _drawing = true;
        _bridged = false;
        _length = 0;
        _points.Clear();
        _strokeColor = window.Picker.Color.WithAlpha(1f);
        _erasing = window.Erasing;
        _points.Add(first);
        QueuePacket(true);
        UpdateBackpressure(window);
    }

    private void ContinueStroke(Vector2i point)
    {
        if (!_drawing || _points.Count == 0)
            return;

        // The canvas supplies bounded margin points. Keep them so the rasterizer clips the
        // actual segment instead of projecting out-of-bounds movement onto an in-bounds edge.
        var last = _points[^1];
        if (last == point)
            return;

        var length = Math.Max(Math.Abs(point.X - last.X), Math.Abs(point.Y - last.Y));
        if (_points.Count >= WhiteboardRules.MaxPoints || _length + length > FlushPathLength)
            QueuePacket(true);

        _points.Add(point);
        _length += length;
        if (_window is { } window)
            UpdateBackpressure(window);
    }

    private void EndStroke()
    {
        if (!_drawing)
            return;

        QueuePacket(false);
        _drawing = false;
        _points.Clear();
        _length = 0;
    }

    private void QueuePacket(bool continueStroke)
    {
        if (_generation is not { } generation || _points.Count == 0 || (_bridged && _points.Count == 1))
            return;

        _queued.Enqueue(new WhiteboardStrokeMessage(_strokeColor, _points.ToArray(), generation, _erasing));
        var last = _points[^1];
        _points.Clear();
        _length = 0;
        _lastBatch = _timing.RealTime;
        // A bridge point overlaps consecutive packets; it is not its own stroke.
        _bridged = continueStroke;
        if (continueStroke)
            _points.Add(last);
    }

    private void UpdateBackpressure(WhiteboardWindow window)
    {
        // Finish the accepted stroke before pausing input so queued points are not dropped.
        if (_queued.Count >= MaxQueuedPackets)
            window.Canvas.EndStroke();

        window.Canvas.Interactive = _generation != null && _marker != null && _queued.Count < MaxQueuedPackets;
    }

    private void OnWindowClosed()
    {
        if (_closing)
            return;

        _closing = true;
        // Keep the registered editor while the BUI finishes sending. A new interaction can show it again.
        _window?.Canvas.EndStroke();

        if (DrainOnClose(_timing.RealTime))
            _sender?.RegisterClosing(this);
    }

    internal bool DrainOnClose(TimeSpan now)
    {
        if (!IsOpened ||
            !EntMan.TryGetComponent<MetaDataComponent>(Owner, out var meta) ||
            meta.EntityLifeStage >= EntityLifeStage.Terminating ||
            _player.LocalEntity is not { } user ||
            !UiSystem.IsUiOpen(Owner, UiKey, user))
        {
            _queued.Clear();
            return false;
        }

        if (_marker == null || ActiveMarker() != _marker)
        {
            _queued.Clear();
            Close();
            return false;
        }

        if (_queued.Count > 0)
            _sender?.TrySend(_queued, now, SendMessage);

        if (_queued.Count > 0)
            return true;

        Close();
        return false;
    }

    private void DetachWindow()
    {
        if (_window is not { } window)
            return;

        window.OnClose -= OnWindowClosed;
        window.FrameUpdated -= Refresh;
        window.Canvas.StrokeStarted -= StartStroke;
        window.Canvas.StrokeMoved -= ContinueStroke;
        window.Canvas.StrokeEnded -= EndStroke;
        window.Canvas.Texture = null;
        _window = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _sender?.CancelClosing(this);
            DiscardStrokes();
            DetachWindow();
        }
        base.Dispose(disposing);
    }
}
