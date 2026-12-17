#nullable enable
using System.Collections.Generic;
using Content.Arcane.Server.Paint;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WhiteboardTestAudit : InteractionTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        AdminLogsEnabled = true,
    };

    [Test]
    public async Task ReplacingTheImageSeparatesEraseAuditSessions()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        var name = $"board replacement audit {Guid.NewGuid():N}";
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(STarget!.Value, name));
        await Interact();
        await Pair.RunUntilSynced();

        await Replace(Color.Red);
        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(Color.White, [(1, 0)], 1, erase: true));
        // Pixel 2 stays visible, so this first erasure does not replace the image.
        await Replace(Color.Blue);
        // A normal marker stroke with the sampled background color must also count as erasing.
        var background = Color.White;
        await Server.WaitAssertion(() =>
            background = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!.Palette[0]);
        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(background, [(1, 0)], 2, erase: false));
        await CloseBui(WhiteboardUiKey.Key);

        var filter = new LogFilter { Search = name, Types = new HashSet<LogType> { LogType.Paint } };
        var logs = Server.ResolveDependency<IAdminLogManager>();
        var previews = new List<Color>();
        await PoolManager.WaitUntil(Server, async () =>
        {
            previews.Clear();
            await foreach (var json in logs.AllJson(filter))
            {
                using (json)
                {
                    if (json.RootElement.TryGetProperty("image", out var image) &&
                        image.GetString() is { } encoded && PaintImageCodec.Decode(encoded) is { } snapshot)
                        previews.Add(snapshot.GetPixel(1));
                }
            }

            return previews.Count >= 2;
        });
        Assert.That(previews, Is.EquivalentTo(new[] { Color.Red, Color.Blue }));
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            var board = SEntMan.GetComponent<WhiteboardComponent>(target);
            Assert.That(image.Pixels[1], Is.Zero);
            Assert.That(image.GetPixel(2), Is.EqualTo(Color.Blue));
            Assert.That(board.LastEraser, Is.EqualTo(SPlayer));
            Assert.That(board.LastPainter, Is.Null);
        });

        Task Replace(Color color) => Server.WaitAssertion(() =>
        {
            var board = STarget!.Value;
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(board);
            var image = new PaintImage(surface.Size.X, surface.Size.Y, surface.Background);
            image.Pixels[1] = image.Pixels[2] = image.FindOrAddColor(color, out _);
            Assert.That(SEntMan.System<PaintSurfaceSystem>().SetImage((board, surface), image), Is.True);
        });
    }
}
