using System;
using System.Collections.Generic;
using Content.Arcane.Client.Whiteboard;
using Content.Arcane.Shared.Whiteboard;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class WhiteboardStrokeSendSystemTest
{
    [Test]
    public void StrokeQueueRetainsPacketsUntilTheSharedRateAllowsSending()
    {
        var sender = new WhiteboardStrokeSendSystem();
        var first = new Queue<WhiteboardStrokeMessage>();
        var second = new Queue<WhiteboardStrokeMessage>();
        var sent = new List<WhiteboardStrokeMessage>();
        var start = Stroke((1, 0));
        var end = Stroke((1, 0), (2, 0));
        var otherBoard = Stroke((3, 0));
        first.Enqueue(start);
        first.Enqueue(end);
        second.Enqueue(otherBoard);

        Assert.That(sender.TrySend(first, TimeSpan.Zero, sent.Add), Is.True);
        Assert.That(sender.TrySend(first, TimeSpan.FromMilliseconds(1), sent.Add), Is.False);
        Assert.That(sender.TrySend(second, TimeSpan.FromMilliseconds(1), sent.Add), Is.False);
        Assert.That(first.Peek(), Is.SameAs(end));
        Assert.That(second.Peek(), Is.SameAs(otherBoard));
        Assert.That(sender.TrySend(first, TimeSpan.FromMilliseconds(55), sent.Add), Is.True);
        Assert.That(sender.TrySend(second, TimeSpan.FromMilliseconds(110), sent.Add), Is.True);
        Assert.That(sent, Is.EqualTo(new[] { start, end, otherBoard }));
    }

    private static WhiteboardStrokeMessage Stroke(params Vector2i[] points) => new(Color.Red, points, 0);
}
