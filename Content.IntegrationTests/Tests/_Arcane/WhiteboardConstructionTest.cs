#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Stacks;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WhiteboardConstructionTest : InteractionTest
{
    [Test]
    public async Task ConstructsBoardFromFourRodsAndFivePlasticSheets()
    {
        var secondTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(Vector2.UnitX));
        await SetTile(Plating, secondTile, MapData.Grid);
        await Pair.RunUntilSynced();
        await StartConstruction("ArcanePortableWhiteboard");

        await Client.WaitAssertion(() =>
        {
            var ghost = CTarget!.Value;
            var sprite = CEntMan.System<SpriteSystem>();
            Assert.That(sprite.TryGetLayer(ghost, "paint", out var paint, false), Is.True);
            Assert.That(paint!.Texture, Is.Not.InstanceOf<OwnedTexture>());
        });

        var rods = ToServer(await PlaceInHands(Rod, 5));
        var plastic = await SpawnEntity(("Plastic", 6), SEntMan.GetCoordinates(PlayerCoords));
        await Interact();
        AssertPrototype("ArcanePortableWhiteboard");
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.System<SpriteSystem>();
            Assert.That(sprite.TryGetLayer(CTarget!.Value, "paint", out var paint, false), Is.True);
            Assert.That(paint!.Texture, Is.InstanceOf<OwnedTexture>());
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StackComponent>(rods).Count, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StackComponent>(plastic).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RotatedPlacementRejectsAdjacentStandWithoutConsumingMaterials()
    {
        const string board = "ArcanePortableWhiteboard";
        var origin = SEntMan.GetCoordinates(TargetCoords);
        var second = SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitY));
        var beyond = SEntMan.GetNetCoordinates(origin.Offset(2 * Vector2.UnitY));
        var angle = Angle.FromDegrees(90);
        await SetTile(Plating, second, MapData.Grid);
        await SetTile(Plating, beyond, MapData.Grid);
        var obstruction = await AnchorAdjacentBoard();

        var recipe = ProtoMan.Index<Content.Shared.Construction.Prototypes.ConstructionPrototype>(board);
        await Client.WaitAssertion(() =>
            Assert.That(CConSys.TrySpawnGhost(recipe, CEntMan.GetCoordinates(TargetCoords),
                angle.GetCardinalDir(), out _), Is.False));

        await SpawnEntity((Rod, 4), SEntMan.GetCoordinates(PlayerCoords));
        await SpawnEntity((Plastic, 5), SEntMan.GetCoordinates(PlayerCoords));
        Task<bool> rejected = default!;
        await Server.WaitPost(() =>
        {
            rejected = SConstruction.TryStartStructureConstruction(SPlayer, board, origin, angle);
        });
        Assert.That(rejected.IsCompletedSuccessfully, Is.True, "Occupied space must not start a build delay.");
        Assert.That(await rejected, Is.False);
        await AssertMaterials(4, 5);

        // The same footprint must be rechecked after the delay, before the materials are consumed.
        await Delete(obstruction);
        await Pair.RunUntilSynced();
        Task<bool> started = default!;
        await Server.WaitPost(() =>
        {
            started = SConstruction.TryStartStructureConstruction(SPlayer, board, origin, angle);
        });
        Assert.That(started.IsCompleted, Is.False);
        Assert.That(ActiveDoAfters, Is.Not.Empty);
        await AnchorAdjacentBoard();
        await AwaitDoAfters();
        Assert.That(await started, Is.False);
        await AssertMaterials(4, 5);

        async Task<EntityUid> AnchorAdjacentBoard()
        {
            var adjacent = ToServer(await Spawn(board, beyond));
            await Server.WaitAssertion(() =>
            {
                var transform = SEntMan.System<SharedTransformSystem>();
                transform.SetLocalRotation(adjacent, angle + Angle.FromDegrees(180));
                Assert.That(transform.AnchorEntity(adjacent), Is.True);
            });
            await Pair.RunUntilSynced();
            return adjacent;
        }
    }

    [Test]
    public async Task WrenchRequiresBothRotatedFloorTilesToBeClear()
    {
        var rotation = Angle.FromDegrees(90);
        var secondTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(Vector2.UnitY));
        await SetTile(null, secondTile, MapData.Grid);
        await SpawnTarget("ArcanePortableWhiteboard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetLocalRotation(board, rotation));
        await PlaceInHands("Wrench");
        await Interact();
        await AssertAnchored(false);

        await SetTile(Plating, secondTile, MapData.Grid);
        var blocker = ToServer(await Spawn("WallSolid", secondTile));
        await Interact();
        await AssertAnchored(false);

        await Delete(blocker);
        await Server.WaitPost(() =>
        {
            // The obstacle can displace an unanchored board. Put it back before testing clear floor.
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(board, transform.WithEntityId(SEntMan.GetCoordinates(TargetCoords), MapData.Grid.Owner));
            transform.SetLocalRotation(board, rotation);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(board, Vector2.Zero);
        });
        await Pair.RunUntilSynced();
        await Interact(awaitDoAfters: false);
        Assert.That(ActiveDoAfters, Is.Not.Empty, "Two clear floor tiles should let the wrench start anchoring.");
        await SetTile(null, secondTile, MapData.Grid);
        await AwaitDoAfters();
        await AssertAnchored(false);

        await SetTile(Plating, secondTile, MapData.Grid);
        await Pair.RunUntilSynced();
        await Interact();
        await AssertAnchored(true);

        Task AssertAnchored(bool anchored) => Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(board).Anchored, Is.EqualTo(anchored)));
    }

    private Task AssertMaterials(int rods, int plastic)
        => Server.WaitAssertion(() =>
        {
            // Sum all stacks so duplicate drops are detected even when they merge.
            var stacks = SEntMan.EntityQuery<StackComponent>(includePaused: true).ToArray();
            Assert.That(stacks.Where(x => x.StackTypeId.Id == "MetalRod").Sum(x => x.Count), Is.EqualTo(rods));
            Assert.That(stacks.Where(x => x.StackTypeId.Id == "Plastic").Sum(x => x.Count), Is.EqualTo(plastic));
        });
}
