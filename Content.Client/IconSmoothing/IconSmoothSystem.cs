// <Trauma>
using Content.Trauma.Common.Heretic;
// </Trauma>
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Enumerators;
// Arcane-Edit-Start
// using System.Numerics;
// using Content.Shared.IconSmoothing;
// using Robust.Shared.Map;
// using static Robust.Client.GameObjects.SpriteComponent;
// Arcane-Edit-End
// Arcane-Start
using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Collections;
using Robust.Shared.Utility;
// Arcane-End

namespace Content.Client.IconSmoothing;

// Arcane-Edit-Start
/// <summary>
/// This handles the inner workings of <see cref="IconSmoothComponent"/>
/// </summary>
public sealed partial class IconSmoothSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    [Dependency] private EntityQuery<MapGridComponent> _mapGridQuery;
    [Dependency] private EntityQuery<IconSmoothComponent> _iconSmoothQuery;
    [Dependency] private EntityQuery<IconSmoothGridComponent> _iconSmoothGridQuery;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery;

    // The direction count is stored as a byte.
    public static readonly byte Directions = (byte)DirectionExtensions.AllDirections.Length;

    // The smoothing cache uses its own 16-tile chunks, independently of the grid chunk size.
    private const ushort ChunkSize = MapGridComponent.DefaultChunkSize;

    private readonly Queue<Entity<IconSmoothComponent>> _dirtyEntities = new();
    /* // Arcane-Edit-Start: Pending state now lives on the component.
    private readonly HashSet<Entity<IconSmoothComponent>> _queuedEntities = new();
    */ // Arcane-Edit-End

    // Storage for similar key hashsets which exist. Entries form a free linked list when not occupied by a set of real values.
    [ViewVariables]
    private ValueList<KeyCache> _keyCaches;

    private HashSet<string> _workingKeyRing = new(4);
    private readonly HashSet<string>?[] _adjacentKeys = new HashSet<string>[Directions];

    // First free position in _toleranceData.
    // -1 indicates there are no free slots left and the storage must be expanded.
    private int _freeListHead = -1;

    /// <summary>
    /// Tiles store their cache index as a ushort, so this many different key sets can exist at once.
    /// </summary>
    private const int MaxCacheEntries = ushort.MaxValue + 1;

    public override void Initialize()
    {
        base.Initialize();

        ExpandCache();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // Next, update actual sprites.
        if (_dirtyEntities.Count == 0)
            return;

        // Right now performance for this isn't a huge issue.
        // If it ever does become an issue, make this a parallel job.
        // However, I'm pretty sure the caching behavior is more taxing, although that can't be made parallel without engine changes.
        while (_dirtyEntities.TryDequeue(out var entity))
        {
            // Arcane-Edit-Start
            // Clear before processing so reentrant invalidation can enqueue again.
            entity.Comp.SpriteUpdateQueued = false;
            if (entity.Comp.Deleted)
                continue;
            // Arcane-Edit-End

            CalculateNewSprite(entity);
        }
    }

    private void CalculateNewSprite(Entity<IconSmoothComponent> entity)
    {
        // Don't update our state if we can't :(
        if (!_spriteQuery.TryComp(entity, out var sprite))
            return;

        // Whoever disabled smoothing now owns the sprite, such as puddles picking a small state. An update queued
        // before that must not overwrite it.
        if (!entity.Comp.Enabled)
            return;

        // If this entity is not eligible for IconSmooth, or the grid stores no IconSmooth data for us to use, then skip populating the array.
        var xform = Transform(entity);
        if (xform.GridUid is not { } grid
            || !xform.Anchored
            || !entity.Comp.Enabled
            || !_mapGridQuery.TryComp(grid, out var mapGrid)
            || !EnsureComp<IconSmoothGridComponent>(grid, out var iconGrid))
        {
            Array.Clear(_adjacentKeys);
            ApplyStates((entity, entity.Comp, sprite));
            return;
        }

        var tile = _map.TileIndicesFor(grid, mapGrid, xform.Coordinates);
        PopulateAdjacentKeys((grid, iconGrid, mapGrid), xform.LocalRotation, tile);
        ApplyStates((entity, entity.Comp, sprite));
    }

    private void ApplyStates(Entity<IconSmoothComponent, SpriteComponent> entity)
    {
        foreach (var spriteSmooth in entity.Comp1.States)
        {
            ApplyState((entity, entity.Comp2), spriteSmooth);
        }
    }

    private void ApplyState<T>(Entity<SpriteComponent> entity, T smoothState) where T : ISpriteSmoothState
    {
        foreach (var (key, state) in smoothState.EnumerateStates(_adjacentKeys, entity, _sprite))
        {
            _sprite.LayerSetRsiState(entity.AsNullable(), key, state);
        }
    }

    /// <summary>
    /// Whether this entity has its own smoothing layers, rather than only contributing to neighbors.
    /// </summary>
    public bool HasSpriteStates(Entity<IconSmoothComponent?> entity)
    {
        return _iconSmoothQuery.Resolve(entity, ref entity.Comp, logMissing: false) && entity.Comp.States.Length > 0;
    }

    /// <summary>
    /// Enables or disables this <see cref="IconSmoothComponent"/>
    /// </summary>
    /// <param name="entity">Entity whose IconSmooth we're changing the status of.</param>
    /// <param name="enabled">Status we are changing to.</param>
    /// <param name="update">Should we also update ourselves immediately?</param>
    [PublicAPI]
    public void SetEnabled(Entity<IconSmoothComponent?> entity, bool enabled, bool update = true)
    {
        if (!_iconSmoothQuery.Resolve(entity, ref entity.Comp) || entity.Comp.Enabled == enabled)
            return;

        entity.Comp.Enabled = enabled;
        var xform = Transform(entity);

        if (enabled)
        {
            AddTile((entity, entity.Comp, xform), entity.Comp.Key, update);
            return;
        }

        RemoveTile((entity, entity.Comp, xform), update);

        // Queued updates skip disabled smoothing, so reset the sprite here when asked to.
        if (update && _spriteQuery.TryComp(entity, out var sprite))
        {
            Array.Clear(_adjacentKeys);
            ApplyStates((entity, entity.Comp, sprite));
        }
    }

    /// <summary>
    /// Sets the base state of a given <see cref="ISpriteSmoothState"/> at a given index
    /// </summary>
    /// <param name="entity">Entity whose <see cref="IconSmoothComponent"/> we're updating</param>
    /// <param name="index">Index of the state we're updating</param>
    /// <param name="state">The new base state</param>
    public void SetStateBase(Entity<IconSmoothComponent?> entity, int index, string state)
    {
        if (!_iconSmoothQuery.Resolve(entity, ref entity.Comp))
            return;

        entity.Comp.States[index].Base = state;
        QueueSpriteUpdate((entity, entity.Comp));
        var ev = new IconSmoothCornersInitializedEvent();
        RaiseLocalEvent(entity.Owner, ref ev);
    }

    [SubscribeLocalEvent]
    private void OnIconSmoothGridShutdown(Entity<IconSmoothGridComponent> entity, ref ComponentRemove args)
    {
        foreach (var (_, chunkData) in entity.Comp.Chunks)
        {
            foreach (var cache in chunkData.Tiles)
            {
                if (cache is not null)
                    DecrementRefCount(cache.Value);
            }
        }

        entity.Comp.Chunks.Clear();
    }

    [SubscribeLocalEvent]
    private void OnAnchorChanged(Entity<IconSmoothComponent> entity, ref AnchorStateChangedEvent args)
    {
        if (!entity.Comp.Enabled || Deleted(entity)) // If deleted this will be handled by the shutdown event
            return;

        UpdateTile((entity, entity.Comp, args.Transform));
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<IconSmoothComponent> entity, ref ComponentInit args)
    {
        StartupLayers(entity);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<IconSmoothComponent> entity, ref ComponentShutdown args)
    {
        RemoveTile((entity, entity.Comp, Transform(entity)));
    }

    private void StartupLayers(Entity<IconSmoothComponent> entity)
    {
        if (!_spriteQuery.TryComp(entity, out var sprite))
        {
            Log.Error($"Entity {ToPrettyString(entity)} did not have a {nameof(SpriteComponent)}");
            return;
        }

        foreach (var state in entity.Comp.States)
        {
            state.Initialize((entity, sprite), _sprite);
        }

        var ev = new IconSmoothCornersInitializedEvent();
        RaiseLocalEvent(entity.Owner, ref ev);
    }

    private void UpdateNeighbors(Entity<IconSmoothComponent, TransformComponent> entity, Entity<MapGridComponent> grid, Vector2i pos, bool updateSelf = true)
    {
        if (updateSelf)
            QueueSpriteUpdate(entity);

        foreach (var direction in DirectionExtensions.AllDirections)
        {
            UpdateAnchored(_map.GetAnchoredEntities(grid, grid, pos + direction.ToIntVec()));
        }
    }
    private void UpdateAnchored(AnchoredEntitiesEnumerator entities)
    {
        // Only anchored entities with enabled smoothing get queued. One TryComp both checks for the component and
        // fetches it, so the queued entry already carries it.
        while (entities.MoveNext(out var entity))
        {
            if (_iconSmoothQuery.TryComp(entity, out var iconSmooth) && iconSmooth.Enabled)
                QueueSpriteUpdate((entity.Value, iconSmooth));
        }
    }

    private void QueueSpriteUpdate(Entity<IconSmoothComponent> entity)
    {
        // Arcane-Edit-Start
        if (entity.Comp.Deleted || entity.Comp.SpriteUpdateQueued)
            return;

        entity.Comp.SpriteUpdateQueued = true;
        _dirtyEntities.Enqueue(entity);
        // Arcane-Edit-End
    }

    private void PopulateAdjacentKeys(Entity<IconSmoothGridComponent, MapGridComponent> grid, Angle localRot, Vector2i pos)
    {
        Array.Clear(_adjacentKeys);

        var offset = AngleToOffset(localRot);
        var bounds = new Box2i(pos + Vector2i.DownLeft, pos + Vector2i.UpRight);
        var chunkEnumerator = new ChunkIndicesEnumerator(bounds, ChunkSize);
        while (chunkEnumerator.MoveNext(out var chunk))
        {
            if (!grid.Comp1.Chunks.TryGetValue(chunk.Value, out var cache))
                continue;

            var chunkOrigin = chunk.Value * ChunkSize;
            var left = Math.Max(chunkOrigin.X, bounds.Left);
            var bottom = Math.Max(chunkOrigin.Y, bounds.Bottom);
            var top = Math.Min(chunkOrigin.Y + ChunkSize - 1, bounds.Top);
            var right = Math.Min(chunkOrigin.X + ChunkSize - 1, bounds.Right);

            for (var y = bottom; y <= top; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    var gridCoords = new Vector2i(x, y);
                    var vector = gridCoords - pos;
                    if (vector == Vector2i.Zero
                        || !cache.TryGetTileCache(SharedMapSystem.GetChunkRelative(gridCoords, ChunkSize), out var index))
                        continue;

                    var i = (int)vector.AsDirection() + offset;
                    if (i > 7)
                        i -= 8;

                    _adjacentKeys[i] = _keyCaches[(int)index].Keys;
                }
            }
        }
    }

    /// <summary>
    /// Converts the input angle to an offset for our Directions.
    /// We invert the angle because Direction goes Counter-Clockwise
    /// </summary>
    private byte AngleToOffset(Angle angle)
    {
        angle *= -1;
        return (byte)angle.GetCardinalDir();
    }

    private void UpdateTile(Entity<IconSmoothComponent, TransformComponent> entity)
    {
        // Wasn't attached to a grid, no tile to update :)
        if (entity.Comp2.GridUid is not { } grid || !_mapGridQuery.TryComp(grid, out var mapGrid))
            return;

        UpdateTile(entity, (grid, mapGrid));
    }

    private void UpdateTile(Entity<IconSmoothComponent, TransformComponent> entity, Entity<MapGridComponent> grid)
    {
        var pos = _map.TileIndicesFor(grid, entity.Comp2.Coordinates);

        if (entity.Comp2.Anchored)
            AddTileKey(grid, pos, entity.Comp1.Key);
        else
            RemoveTileKey(grid, entity, pos);

        UpdateNeighbors(entity, (grid, grid.Comp), pos);
    }

    private void AddTile(Entity<IconSmoothComponent, TransformComponent> entity, string key, bool update = true)
    {
        if (entity.Comp2.GridUid is { } grid)
            AddTile(entity, grid, key, update);
    }

    private void AddTile(Entity<IconSmoothComponent, TransformComponent> entity, Entity<MapGridComponent?> grid, string key, bool update = true)
    {
        if (!_mapGridQuery.Resolve(grid, ref grid.Comp))
            return;

        var pos = _map.TileIndicesFor((grid, grid.Comp), entity.Comp2.Coordinates);
        AddTileKey((grid, grid.Comp), pos, key);
        UpdateNeighbors(entity, (grid, grid.Comp), pos, update);
    }

    private void AddTileKey(Entity<MapGridComponent> grid, Vector2i tile, string key)
    {
        var (chunk, relative) = (SharedMapSystem.GetChunkIndices(tile, ChunkSize), SharedMapSystem.GetChunkRelative(tile, ChunkSize));
        if (!EnsureComp<IconSmoothGridComponent>(grid, out var cacheComp))
        {
            // Arcane-Edit-Start
            _workingKeyRing.Clear();
            _workingKeyRing.Add(key);
            // Arcane-Edit-End
            AddTileCache((grid,cacheComp), (chunk, relative));
            return;
        }

        if (!TryGetCache((grid, cacheComp), (chunk, relative), out var chunkData, out var cache))
        {
            // Arcane-Edit-Start
            _workingKeyRing.Clear();
            _workingKeyRing.Add(key);
            // Arcane-Edit-End
            AddTileCache((grid,cacheComp), (chunk, relative), chunkData);
            return;
        }

        if (_keyCaches[(ushort)cache].Keys is not { } keys)
        {
            // Arcane-Edit-Start
            _workingKeyRing.Clear();
            _workingKeyRing.Add(key);
            // Arcane-Edit-End
            SetTileCache((grid,cacheComp), (chunk, relative), chunkData, cache.Value);
            Log.Error($"Cache {cache} for grid {ToPrettyString(grid)}, at {tile} chunk: {chunk}, relative {relative} did not correlate to a cached value!");
            return;
        }

        if (keys.Contains(key))
            return;

        // Arcane-Edit-Start
        _workingKeyRing.Clear();
        _workingKeyRing.UnionWith(keys);
        _workingKeyRing.Add(key);
        // Arcane-Edit-End
        SetTileCache((grid, cacheComp), (chunk, relative), chunkData);
        // Properly remove the old cache!
        DecrementRefCount(cache.Value);
    }

    private void RemoveTile(Entity<IconSmoothComponent, TransformComponent> entity, bool update = true)
    {
        if (entity.Comp2.GridUid is { } grid)
            RemoveTile(entity, grid, update);
    }

    private void RemoveTile(Entity<IconSmoothComponent, TransformComponent> entity, Entity<MapGridComponent?> grid, bool update = true)
    {
        if (!_mapGridQuery.Resolve(grid, ref grid.Comp))
            return;

        var tile = _map.TileIndicesFor((grid, grid.Comp), entity.Comp2.Coordinates);

        RemoveTileKey((grid, grid.Comp), entity, tile);
        UpdateNeighbors(entity, (grid, grid.Comp), tile, update);
    }

    private void RemoveTileKey(Entity<MapGridComponent> grid, EntityUid removed, Vector2i tile)
    {
        if (!_iconSmoothGridQuery.TryComp(grid, out var cacheComp))
            return;

        var (chunk, relative) = (SharedMapSystem.GetChunkIndices(tile, ChunkSize), SharedMapSystem.GetChunkRelative(tile, ChunkSize));
        if (!TryGetCache((grid, cacheComp), (chunk, relative), out var chunkData, out var tileEntry))
        {
            /*
             * This is info and not a warning or error because PVS will sometimes apply the Anchoring event twice to an entity in some circumstances.
             * This exists before we DecrementRefCount so we should be fine, if DecrementRefCount ever doesn't represent the actual count, then we'll get real test fails!
             */
            Log.Info($"{tile} on grid {ToPrettyString(grid)} was not cached despite an entity {ToPrettyString(removed)} with {nameof(IconSmoothComponent)} existing there.");
            return;
        }

        var tileEnumerator = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        _workingKeyRing.Clear(); // Arcane-Edit: Allocate scratch set > Reuse scratch set
        while (tileEnumerator.MoveNext(out var uid))
        {
            if (uid == removed || !_iconSmoothQuery.TryComp(uid, out var iconSmooth) || !iconSmooth.Enabled)
                continue;

            _workingKeyRing.Add(iconSmooth.Key);
        }

        if (_workingKeyRing.Count > 0)
        {
            // Tile has not changed, don't do anything!
            if (SetMatches(tileEntry.Value))
                return;

            DecrementRefCount(tileEntry.Value);
            SetTileCache((grid, cacheComp), (chunk, relative), chunkData);
            return;
        }

        DecrementRefCount(tileEntry.Value);
        RemoveTileCache((grid, cacheComp), (chunk, relative), chunkData);
    }

    private void RemoveTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, IconChunkData chunkData)
    {
        if (chunkData.RemoveTileCache(index.Relative))
            grid.Comp.Chunks.Remove(index.Chunk);
        else
            grid.Comp.Chunks[index.Chunk] = chunkData;
    }

    private void AddTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index)
    {
        AddTileCache(grid, index, new IconChunkData());
    }

    private void AddTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, IconChunkData chunkData)
    {
        AddTileCache(grid, index, chunkData, AddOrCreateCacheIndex());
    }

    private void AddTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, IconChunkData chunkData, ushort cache)
    {
        chunkData.AddTileCache(index.Relative, cache);
        grid.Comp.Chunks[index.Chunk] = chunkData;
    }

    private void SetTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, IconChunkData chunkData)
    {
        SetTileCache(grid, index, chunkData, AddOrCreateCacheIndex());
    }

    private void SetTileCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, IconChunkData chunkData, ushort cache)
    {
        chunkData.SetTileCache(index.Relative, cache);
        grid.Comp.Chunks[index.Chunk] = chunkData;
    }

    private bool TryGetCache(Entity<IconSmoothGridComponent> grid, (Vector2i Chunk, Vector2i Relative) index, out IconChunkData chunkData, [NotNullWhen(true)] out ushort? cache)
    {
        cache = null;
        if (!grid.Comp.Chunks.TryGetValue(index.Chunk, out chunkData))
        {
            chunkData = new IconChunkData();
            return false;
        }

        return chunkData.TryGetTileCache(index.Relative, out cache);
    }

    private bool SetMatches(int i)
    {
        return _keyCaches[i].Keys?.SetEquals(_workingKeyRing) ?? false;
    }

    private ushort CreateCacheIndex()
    {
        if (_freeListHead < 0)
            ExpandCache();

        var index = _freeListHead;
        _freeListHead = _keyCaches[index].RefCount;
        _keyCaches[index] = new KeyCache(_workingKeyRing);
        // Arcane-Start
        // The cache now owns the set. Later tile updates must never clear it.
        _workingKeyRing = new(4);
        // Arcane-End

        return (ushort)index;
    }

    /// <summary>
    /// Searches for an existing Cache in our keyIndex, and creates a new one if it does not already exist.
    /// </summary>
    /// <returns>The index of the Hashset in our cache.</returns>
    private ushort AddOrCreateCacheIndex()
    {
        // Faster to iterate backwards since our cache populates top down!
        for (var i = _keyCaches.Count - 1; i >= 0; i--)
        {
            if (!SetMatches(i))
                continue;

            // Cache found, increment ref count
            _keyCaches[i].RefCount++;
            return (ushort)i;
        }

        return CreateCacheIndex();
    }

    private void DecrementRefCount(ushort index)
    {
        ref var cacheEntry = ref _keyCaches[index];

        DebugTools.Assert(cacheEntry.RefCount > 0, $"Cache entry ref count was not greater than zero. Cache count: {cacheEntry.RefCount}");
        cacheEntry.RefCount--;
        if (cacheEntry.RefCount > 0)
            return;

        cacheEntry.Keys = null;
        cacheEntry.RefCount = _freeListHead;
        _freeListHead = index;
    }

    private void ExpandCache()
    {
        var curSize = _keyCaches.Count;

        // Going past this would hand out indices that wrap around onto ones already in use.
        if (curSize >= MaxCacheEntries)
            throw new InvalidOperationException($"{MaxCacheEntries} different icon smoothing key sets are in use at once, more than tiles can index. {DumpCache()}");

        var newCacheSize = Math.Min(Math.Max(16, curSize * 2), MaxCacheEntries);

        _keyCaches.EnsureLength(newCacheSize);
        for (var i = curSize; i < newCacheSize; i++)
        {
            _keyCaches[i].RefCount = _freeListHead;
            _freeListHead = i;
        }
    }

    /// <summary>
    /// Debug method, the keys cached for a tile, or null if nothing is cached there.
    /// </summary>
    public IReadOnlySet<string>? GetCachedKeys(Entity<IconSmoothGridComponent> grid, Vector2i tile)
    {
        var chunk = SharedMapSystem.GetChunkIndices(tile, ChunkSize);
        if (!grid.Comp.Chunks.TryGetValue(chunk, out var chunkData)
            || !chunkData.TryGetTileCache(SharedMapSystem.GetChunkRelative(tile, ChunkSize), out var cache))
        {
            return null;
        }

        return _keyCaches[cache.Value].Keys;
    }

    /// <summary>
    /// Debug method, counts the total number of tracked entities in the cache.
    /// </summary>
    public int CountTracked()
    {
        var count = 0;
        foreach (var cache in _keyCaches)
        {
            if (cache.Keys == null)
                continue;

            count += cache.RefCount;
        }

        return count;
    }

    private string DumpCache()
    {
        var log = $"Keycache in {nameof(IconSmoothSystem)} contained the following items: ";
        for (var i = 0; i < _keyCaches.Count; i++)
        {
            log += $" Cache {i}, RefCount: {_keyCaches[i].RefCount} Keys: [";
            if (_keyCaches[i].Keys is not { } keys)
            {
                log += "null";
                continue;
            }

            foreach (var key in keys)
            {
                log += $"{key} ";
            }

            log += "]";
        }

        return log;
    }

    private struct KeyCache(HashSet<string> keys)
    {
        public HashSet<string>? Keys = keys;

        /// <summary>
        /// Stores the number of tiles which have this set of keys.
        /// When empty, stores a reference to the next available index in _keyCache
        /// If there is no reference available, is set to -1
        /// </summary>
        public int RefCount = 1; // Doubles as freelist chain
    }
}

// Arcane-Edit-End

// Arcane-Start
// TODO: Move this to engine
[Flags]
public enum Direction8Flag : byte
{
    None = 0,
    South = 1 << 0,
    SouthEast = 1 << 1,
    East = 1 << 2,
    NorthEast = 1 << 3,
    North = 1 << 4,
    NorthWest = 1 << 5,
    West = 1 << 6,
    SouthWest = 1 << 7
}
// Arcane-End
