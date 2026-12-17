using System.Linq;
using System.Numerics;
using Content.Client.Decals.Overlays;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Arcane;

/// <summary>
/// Verifies that unknown decal prototypes do not spawn broken entities or spam client overlay errors.
/// </summary>
public sealed class DecalMissingPrototypeTest : GameTest
{
    private sealed class CountingLogHandler : ILogHandler
    {
        public int Warnings;
        public int Errors;

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level == LogEventLevel.Warning)
                Warnings++;
            else if (message.Level >= LogEventLevel.Error)
                Errors++;
        }
    }

    [Test]
    public async Task GridStartupDropsUnknownMapDecalsAndKeepsValidOnes()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var gridEnt = SEntMan.CreateEntityUninitialized(null, new MapCoordinates(new Vector2(20, 20), map.MapId));
            var gridComp = SEntMan.AddComponent<MapGridComponent>(gridEnt);
            var mapSys = Server.System<SharedMapSystem>();
            mapSys.SetTile(gridEnt, gridComp, Vector2i.Zero, new Tile(1));

            var decalGrid = SEntMan.AddComponent<DecalGridComponent>(gridEnt);
            var chunk = new DecalGridComponent.DecalChunk();
            chunk.Add(new Decal(Vector2.Zero, "line", Color.White, Angle.Zero, 0, false));
            chunk.Add(new Decal(new Vector2(0.1f, 0.1f), "MissingDecalPrototypeAlpha", Color.White, Angle.Zero, 0, false));
            chunk.Add(new Decal(new Vector2(0.2f, 0.2f), "MissingDecalPrototypeBeta", Color.White, Angle.Zero, 0, false));
            decalGrid.ChunkCollection.ChunkCollection.Add(Vector2i.Zero, chunk);

            SEntMan.InitializeAndStartEntity(gridEnt, map.MapId);

            var decals = Server.System<DecalSystem>().GetDecalsIntersecting(gridEnt, new Box2(-1, -1, 2, 2));
            Assert.Multiple(() =>
            {
                Assert.That(chunk.Count, Is.EqualTo(1));
                var remaining = chunk.GetEnumerator();
                Assert.That(remaining.MoveNext(), Is.True);
                Assert.That(remaining.Current.Id, Is.EqualTo("line"));
                Assert.That(decals, Has.Count.EqualTo(1));
                Assert.That(decals.Single().Comp.Data.Id, Is.EqualTo("line"));
            });

            SEntMan.DeleteEntity(gridEnt);
        });
    }

    [Test]
    public async Task DecalOverlayCachesUnknownPrototypesAndWarnsOnce()
    {
        await Client.WaitAssertion(() =>
        {
            var logManager = new LogManager();
            var sawmill = logManager.GetSawmill("decal.test");
            var handler = new CountingLogHandler();
            sawmill.AddHandler(handler);
            try
            {
                var overlay = new DecalOverlay(
                    Client.System<SpriteSystem>(),
                    CEntMan,
                    CProtoMan,
                    sawmill);

                Assert.Multiple(() =>
                {
                    Assert.That(overlay.TryGetDecalTexture("MissingOverlayDecal", out _), Is.False);
                    Assert.That(overlay.TryGetDecalTexture("MissingOverlayDecal", out _), Is.False);
                    Assert.That(overlay.TryGetDecalTexture("MissingOverlayDecal", out _), Is.False);
                    Assert.That(handler.Warnings, Is.EqualTo(1));
                    Assert.That(handler.Errors, Is.EqualTo(0));

                    Assert.That(overlay.TryGetDecalTexture("line", out var valid), Is.True);
                    Assert.That(valid.Texture, Is.Not.Null);

                    overlay.ClearCache();
                    Assert.That(overlay.TryGetDecalTexture("MissingOverlayDecal", out _), Is.False);
                    Assert.That(handler.Warnings, Is.EqualTo(2));
                });
            }
            finally
            {
                sawmill.RemoveHandler(handler);
            }
        });
    }
}
