using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared.Maps;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;
using ChunkIndicesEnumerator = Robust.Shared.Map.Enumerators.ChunkIndicesEnumerator;

namespace Content.Shared.Decals;

// Trauma - completely rewrote decals to be entity based
public abstract partial class SharedDecalSystem : EntitySystem
{
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] protected SharedMapSystem Map = default!;
    [Dependency] protected SharedTransformSystem Xform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityQuery<DecalComponent> _query = default!;
    [Dependency] protected EntityQuery<DecalGridComponent> GridQuery = default!;
    [Dependency] protected EntityQuery<MapGridComponent> MapGridQuery = default!;

    public static readonly EntProtoId DecalEntity = "Decal";

    // Note that this constant is effectively baked into all map files, because of how they save the grid decal component.
    // So if this ever needs changing, the maps need converting.
    public const int ChunkSize = 32;
    private static readonly Vector2 DecalCenterOffset = new(0.5f); // Arcane
    public static Vector2i GetChunkIndices(Vector2 coordinates) => (coordinates / ChunkSize).Floored();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridInitializeEvent>(OnGridInitialize);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<DecalGridComponent, ComponentStartup>(OnGridStartup);
        SubscribeLocalEvent<DecalComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<DecalComponent, MoveEvent>(OnMove);
    }

    private void OnGridInitialize(GridInitializeEvent msg)
    {
        EnsureComp<DecalGridComponent>(msg.EntityUid);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (!GridQuery.TryComp(args.Entity, out var grid))
            return;

        foreach (var change in args.Changes)
        {
            if (!_turf.IsSpace(change.NewTile))
                continue;

            QueueDecalsOnRemovedTile(grid, change.GridIndices, args.Entity.Comp.TileSize); // Arcane-Edit: Scan one map chunk > Match the rendered tile
        }
    }

    // Arcane-Start
    private void QueueDecalsOnRemovedTile(DecalGridComponent grid, Vector2i tile, ushort tileSize)
    {
        // Chunks index the saved origin, not the position of the rendered decal.
        var origin = (Vector2) tile * tileSize - DecalCenterOffset;
        var chunks = new ChunkIndicesEnumerator(new Box2(origin, origin + new Vector2(tileSize)), ChunkSize);
        var storedChunks = grid.ChunkCollection.ChunkCollection;
        while (chunks.MoveNext(out var index))
        {
            if (!storedChunks.TryGetValue(index.Value, out var chunk))
                continue;

            foreach (var decal in chunk)
            {
                if (((decal.Coordinates + DecalCenterOffset) / tileSize).Floored() == tile)
                    PredictedQueueDel(decal.Ent.Owner);
            }
        }
    }
    // Arcane-End

    private void OnGridStartup(EntityUid uid, DecalGridComponent component, ComponentStartup args)
    {
        // Arcane-Start: drop invalid map decals before spawning so chunk entries always reference live entities
        HashSet<string>? missingPrototypes = null;
        var skippedCount = 0;
        // Arcane-End
        foreach (var (indices, chunk) in component.ChunkCollection.ChunkCollection)
        {
            List<Decal>? invalidDecals = null; // Arcane
            // spawn decal entities from the map's data
            foreach (var data in chunk) // Arcane-Edit: chunk.Decals > chunk
            {
                // Arcane-Start
                if (!ProtoMan.HasIndex<DecalPrototype>(data.Id))
                {
                    missingPrototypes ??= new HashSet<string>();
                    missingPrototypes.Add(data.Id);
                    invalidDecals ??= new List<Decal>();
                    invalidDecals.Add(data);
                    skippedCount++;
                    continue;
                }
                // Arcane-End

                AddDecal(uid, data, chunk, indices);
            }

            // Arcane-Start
            if (invalidDecals != null)
            {
                foreach (var invalid in invalidDecals)
                    chunk.Remove(invalid);
            }
            // Arcane-End
        }

        // Arcane-Start
        if (missingPrototypes is { Count: > 0 })
        {
            var ordered = new List<string>(missingPrototypes);
            ordered.Sort(StringComparer.Ordinal);
            Log.Warning($"Grid {ToPrettyString(uid)} skipped {skippedCount} decal(s) with unknown prototype(s): {string.Join(", ", ordered)}");
        }
        // Arcane-End
    }

    private void OnStartup(Entity<DecalComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Data == default)
            return; // not initialized yet

        // dont want clients to detach them for performance
        _meta.AddFlag(ent.Owner, MetaDataFlags.Undetachable);

        ent.Comp.Data.Ent = ent;
        TryAddToChunk(ent, Transform(ent));
    }

    private void OnMove(Entity<DecalComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.Data == default)
            return;

        var oldGrid = args.OldPosition.EntityId;
        var indices = ent.Comp.Chunk;
        if (oldGrid.IsValid())
            GetGridChunk(oldGrid, indices)?.Remove(ent.Comp.Data); // Arcane-Edit: Decals.Remove > Remove
        TryAddToChunk(ent, args.Component);
    }

    private void TryAddToChunk(Entity<DecalComponent> ent, TransformComponent xform)
    {
        if (xform.GridUid is { } newGrid)
            GetGridChunk(newGrid, ent.Comp.Chunk, true)?.Add(ent.Comp.Data); // Arcane-Edit: Decals.Add > Add
        else
            PredictedQueueDel(ent); // can't have decals in space
    }

    protected DecalChunk? GetChunk(Entity<DecalComponent> decal, bool create = false)
        => Transform(decal).GridUid is { } grid
            ? GetGridChunk(grid, decal.Comp.Chunk, create)
            : null;

    protected DecalChunk? GetGridChunk(EntityUid gridUid, Vector2i indices, bool create = false)
    {
        if (!GridQuery.TryComp(gridUid, out var grid))
            return null;

        var chunks = grid.ChunkCollection.ChunkCollection;
        if (chunks.TryGetValue(indices, out var chunk))
            return chunk;

        if (!create)
            return null;

        return chunks[indices] = new();
    }

    protected Dictionary<Vector2i, DecalChunk>? ChunkCollection(EntityUid gridEuid, DecalGridComponent? comp = null)
    {
        if (!GridQuery.Resolve(gridEuid, ref comp, false))
            return null;

        return comp.ChunkCollection.ChunkCollection;
    }

    public bool TryAddDecal(string id, EntityCoordinates coordinates, out EntityUid decalId, Color? color = null, Angle? rotation = null, int zIndex = 0, bool cleanable = false)
    {
        rotation ??= Angle.Zero;
        var decal = new Decal(coordinates.Position, id, color, rotation.Value, zIndex, cleanable);

        return TryAddDecal(decal, coordinates, out decalId);
    }

    public bool TryAddDecal(Decal decal, EntityCoordinates coordinates, out EntityUid decalId)
    {
        decalId = EntityUid.Invalid;

        if (!ProtoMan.HasIndex<DecalPrototype>(decal.Id))
        {
            Log.Error($"Tried to spawn decal with invalid prototype {decal.Id} at {coordinates}!");
            return false;
        }

        var gridId = Xform.GetGrid(coordinates);
        if (!MapGridQuery.TryComp(gridId, out var grid))
            return false;

        if (_turf.IsSpace(Map.GetTileRef(gridId.Value, grid, coordinates)))
            return false;

        if (!GridQuery.TryComp(gridId, out var comp))
            return false;

        var chunkIndices = GetChunkIndices(decal.Coordinates);
        var chunk = comp.ChunkCollection.ChunkCollection.GetOrNew(chunkIndices);
        decalId = AddDecal(gridId.Value, decal, chunk, chunkIndices);
        return true;
    }

    private EntityUid AddDecal(EntityUid grid, Decal decal, DecalChunk chunk, Vector2i chunkIndices)
    {
        // maps and all code that adds decals have coords as the bottom left of the tile, move it to the center
        var coords = new EntityCoordinates(grid, decal.Coordinates + DecalCenterOffset); // Arcane-Edit: Inline offset > Shared decal center offset
        var decalId = PredictedSpawnAtPosition(DecalEntity, coords);
        Xform.SetLocalRotation(decalId, decal.Angle);
        chunk.Add(decal); // Arcane-Edit: Decals.Add > Add

        var decalComp = _query.Comp(decalId);
        decal.Ent = (decalId, decalComp);
        decalComp.Data = decal;
        decalComp.Chunk = chunkIndices;
        Dirty(decalId, decalComp);

        return decalId;
    }

    /// <summary>
    /// Get all decals on a given grid in range of some position on it, that optionally match a delegate.
    /// This will not work across chunk boundaries, so keep distances small to make this less noticable.
    /// </summary>
    public HashSet<Entity<DecalComponent>> GetDecalsInRange(EntityUid gridId, Vector2 position, float distance = 0.75f, Func<Decal, bool>? validDelegate = null)
    {
        var decalIds = new HashSet<Entity<DecalComponent>>();
        var chunkCollection = ChunkCollection(gridId);
        var chunkIndices = GetChunkIndices(position);
        if (chunkCollection == null || !chunkCollection.TryGetValue(chunkIndices, out var chunk))
            return decalIds;

        var dist2 = distance * distance;
        foreach (var decal in chunk) // Arcane-Edit: chunk.Decals > chunk
        {
            var ent = decal.Ent;
            if (!TryComp(ent, out TransformComponent? xform))
                continue;

            var decalPos = xform.Coordinates.Position;
            if ((position - decalPos).LengthSquared() > dist2)
                continue;

            if (validDelegate == null || validDelegate(decal))
            {
                decalIds.Add(ent);
            }
        }

        return decalIds;
    }

    public HashSet<Entity<DecalComponent>> GetDecalsIntersecting(EntityUid gridUid, Box2 bounds, DecalGridComponent? component = null)
    {
        var decalIds = new HashSet<Entity<DecalComponent>>();
        var chunkCollection = ChunkCollection(gridUid, component);

        if (chunkCollection == null)
            return decalIds;

        var chunks = new ChunkIndicesEnumerator(bounds, ChunkSize);

        while (chunks.MoveNext(out var chunkOrigin))
        {
            if (!chunkCollection.TryGetValue(chunkOrigin.Value, out var chunk))
                continue;

            foreach (var decal in chunk) // Arcane-Edit: chunk.Decals > chunk
            {
                if (!bounds.Contains(decal.Coordinates))
                    continue;

                decalIds.Add(decal.Ent);
            }
        }

        return decalIds;
    }
}

/// <summary>
///     Sent by clients to request that a decal is placed on the server.
/// </summary>
[Serializable, NetSerializable]
public sealed class RequestDecalPlacementEvent : EntityEventArgs
{
    public Decal Decal;
    public NetCoordinates Coordinates;

    public RequestDecalPlacementEvent(Decal decal, NetCoordinates coordinates)
    {
        Decal = decal;
        Coordinates = coordinates;
    }
}

[Serializable, NetSerializable]
public sealed class RequestDecalRemovalEvent : EntityEventArgs
{
    public NetCoordinates Coordinates;

    public RequestDecalRemovalEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }
}
