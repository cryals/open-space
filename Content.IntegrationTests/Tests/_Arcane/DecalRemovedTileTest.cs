using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DecalRemovedTileTest : GameTest
{
    [Test]
    public async Task RemovingTilesPreservesDecalsOnAdjacentTiles()
    {
        var map = await Pair.CreateTestMap();
        var tile = new Vector2i(-SharedDecalSystem.ChunkSize, 0);
        var neighbor = tile - new Vector2i(1, 1);
        var lattice = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId);
        EntityUid crossBoundary = default, onNeighbor = default;

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var decals = Server.System<DecalSystem>();
            var grid = map.Grid;
            maps.SetTiles(grid.Owner, grid.Comp, [(tile, map.Tile.Tile), (neighbor, map.Tile.Tile)]);

            // The stored origins share a chunk; the rendered centers are on different tiles.
            Assert.That(decals.TryAddDecal("line",
                new EntityCoordinates(grid.Owner, (Vector2) tile - new Vector2(0.25f)), out crossBoundary), Is.True);
            Assert.That(decals.TryAddDecal("line",
                new EntityCoordinates(grid.Owner, (Vector2) neighbor + new Vector2(0.25f)), out onNeighbor), Is.True);

            // Lattice leaves the transform attached so the decal cleanup itself is tested.
            maps.SetTile(grid, neighbor, lattice);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(onNeighbor), Is.False);
            Assert.That(SEntMan.EntityExists(crossBoundary), Is.True);
            Server.System<SharedMapSystem>().SetTile(map.Grid, tile, lattice);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(crossBoundary), Is.False));
    }
}
