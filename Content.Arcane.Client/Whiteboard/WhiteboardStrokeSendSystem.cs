using Content.Arcane.Shared.Whiteboard;
using Robust.Client.Timing;

namespace Content.Arcane.Client.Whiteboard;

/// <summary>
/// Shares the send budget across all open boards, matching the server's per-player limit.
/// </summary>
public sealed partial class WhiteboardStrokeSendSystem : EntitySystem
{
    // Leave room for ordinary frame and network timing jitter at the server's rate boundary.
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1d / WhiteboardRules.MessagesPerSecond)
                                                + TimeSpan.FromMilliseconds(12);

    [Dependency] private IClientGameTiming _timing = default!;

    private readonly List<WhiteboardBoundUserInterface> _closing = new();
    private TimeSpan _nextSend;

    // Allows integration tests to advance only the send budget, not the game loop.
    internal TimeSpan? SendTimeOverride { get; set; }

    /// <summary>
    /// Sends the head packet of <paramref name="pending"/> when the shared per-player cooldown has elapsed at
    /// <paramref name="now"/>, dequeuing it and advancing the next allowed send time.
    /// When the queue is empty or the rate limit has not elapsed, leaves all queued packets intact and returns false.
    /// </summary>
    public bool TrySend(
        Queue<WhiteboardStrokeMessage> pending,
        TimeSpan now,
        Action<WhiteboardStrokeMessage> send)
    {
        now = SendTimeOverride ?? now;
        if (now < _nextSend || !pending.TryPeek(out var packet))
            return false;

        send(packet);
        pending.Dequeue();
        _nextSend = now + Interval;
        return true;
    }

    internal void ResetSendTimeOverride()
    {
        SendTimeOverride = null;
        _nextSend = TimeSpan.Zero;
    }

    internal void RegisterClosing(WhiteboardBoundUserInterface bui)
    {
        if (!_closing.Contains(bui))
            _closing.Add(bui);
    }

    internal void CancelClosing(WhiteboardBoundUserInterface bui)
    {
        _closing.Remove(bui);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_closing.Count == 0)
            return;

        var now = _timing.RealTime;
        for (var i = 0; i < _closing.Count;)
        {
            var bui = _closing[i];
            if (bui.DrainOnClose(now))
            {
                i++;
                continue;
            }

            if (i < _closing.Count && _closing[i] == bui)
                _closing.RemoveAt(i);
        }
    }

    public override void Shutdown()
    {
        _closing.Clear();
        ResetSendTimeOverride();
        base.Shutdown();
    }
}
