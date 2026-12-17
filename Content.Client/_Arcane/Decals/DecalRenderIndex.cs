using System.Numerics;
using Content.Shared.Decals;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Client.Decals.Overlays;

/// <summary>
/// A spatial index that enumerates candidates in their original chunk order.
/// Network state and map data remain owned by the shared decal chunk.
/// </summary>
internal sealed class DecalRenderIndex
{
    private const int WordSize = 64;
    // Ordinary chunks are cheaper to scan than to index on their first visible frame.
    private const int DenseChunkThreshold = 2 * SharedDecalSystem.ChunkSize * SharedDecalSystem.ChunkSize;
    private const int CellsPerAxis = 4;
    private const int CellSize = SharedDecalSystem.ChunkSize / CellsPerAxis;
    private const int OverflowCell = CellsPerAxis * CellsPerAxis;
    private const int CellsPerWord = OverflowCell + 1;

    private DecalChunk? _chunk;
    private uint _revision;
    private Vector2 _origin;
    private int _count;
    private Decal[] _ordered = [];
    private ulong[] _cells = [];

    private static bool IsDense(DecalChunk chunk) => chunk.Count > DenseChunkThreshold;

    /// <summary>
    /// Appends the visible decals in the chunk's enumeration order.
    /// </summary>
    public static void CollectChunk(
        ref Dictionary<Vector2i, DecalRenderIndex>? indexes,
        Vector2i indices,
        DecalChunk? chunk,
        Box2 bounds,
        List<Decal> visible)
    {
        if (chunk == null || !IsDense(chunk))
        {
            if (indexes != null && indexes.Remove(indices, out var stale))
                stale.Reset();

            if (chunk != null)
                CollectUnindexed(chunk, bounds, visible);

            return;
        }

        var origin = (Vector2) indices * SharedDecalSystem.ChunkSize;
        if (bounds.Contains(new Box2(origin, origin + new Vector2(SharedDecalSystem.ChunkSize))))
        {
            if (indexes != null && indexes.TryGetValue(indices, out var cached) &&
                !ReferenceEquals(cached._chunk, chunk))
            {
                indexes.Remove(indices);
                cached.Reset();
            }

            CollectUnindexed(chunk, bounds, visible);
            return;
        }

        indexes ??= new();
        if (!indexes.TryGetValue(indices, out var index))
            indexes.Add(indices, index = new());

        index.Collect(chunk, origin, bounds, visible);
    }

    /// <summary>
    /// Detaches from the source chunk and releases the cached decals and cell masks.
    /// </summary>
    public void Reset()
    {
        if (_chunk != null)
            _chunk.DecalsRemoved -= OnDecalsRemoved;

        _chunk = null;
        _ordered = [];
        _cells = [];
        _count = 0;
    }

    private void Collect(DecalChunk chunk, Vector2 origin, Box2 bounds, List<Decal> visible)
    {
        if (!ReferenceEquals(_chunk, chunk) || _revision != chunk.Revision || _origin != origin)
            Rebuild(chunk, origin);

        var min = ClampCell(bounds.BottomLeft - origin);
        var max = ClampCell(bounds.TopRight - origin);
        if (min == Vector2i.Zero && max.X == CellsPerAxis - 1 && max.Y == CellsPerAxis - 1)
        {
            // Every cell is a candidate, so use the dense snapshot without walking the masks.
            foreach (var decal in _ordered.AsSpan(0, _count))
            {
                if (bounds.Contains(decal.Coordinates))
                    visible.Add(decal);
            }

            return;
        }

        var words = (_count + WordSize - 1) / WordSize;
        for (var word = 0; word < words; word++)
        {
            var firstCell = word * CellsPerWord;
            var mask = _cells[firstCell + OverflowCell];
            for (var y = min.Y; y <= max.Y; y++)
            {
                var row = firstCell + y * CellsPerAxis;
                for (var x = min.X; x <= max.X; x++)
                    mask |= _cells[row + x];
            }

            // Visit only candidates, in their original order even when sort keys tie.
            while (mask != 0)
            {
                var offset = BitOperations.TrailingZeroCount(mask);
                mask &= mask - 1;
                var decal = _ordered[word * WordSize + offset];
                if (bounds.Contains(decal.Coordinates))
                    visible.Add(decal);
            }
        }
    }

    private static void CollectUnindexed(DecalChunk chunk, Box2 bounds, List<Decal> visible)
    {
        foreach (var decal in chunk)
        {
            if (bounds.Contains(decal.Coordinates))
                visible.Add(decal);
        }
    }

    private void Rebuild(DecalChunk chunk, Vector2 origin)
    {
        if (!ReferenceEquals(_chunk, chunk))
        {
            if (_chunk != null)
                _chunk.DecalsRemoved -= OnDecalsRemoved;

            _chunk = chunk;
            chunk.DecalsRemoved += OnDecalsRemoved;
        }

        var count = chunk.Count;
        var cellCount = ((count + WordSize - 1) / WordSize) * CellsPerWord;
        if (_ordered.Length < count)
            _ordered = new Decal[Math.Max(count, _ordered.Length * 2)];
        else if (_count > count)
            Array.Clear(_ordered, count, _count - count);

        if (_cells.Length < cellCount)
            _cells = new ulong[Math.Max(cellCount, _cells.Length * 2)];
        else
            Array.Clear(_cells, 0, cellCount);

        var i = 0;
        foreach (var decal in chunk)
        {
            var relative = (decal.Coordinates - origin) / CellSize;
            var cell = OverflowCell;
            // Retain outlying decals, e.g. when a map contains a cross-chunk coordinate.
            if (relative.X >= 0 && relative.X < CellsPerAxis &&
                relative.Y >= 0 && relative.Y < CellsPerAxis)
                cell = (int) relative.Y * CellsPerAxis + (int) relative.X;

            _ordered[i] = decal;
            _cells[i / WordSize * CellsPerWord + cell] |= 1UL << (i % WordSize);
            i++;
        }

        _count = count;
        _origin = origin;
        _revision = chunk.Revision;
    }

    private void OnDecalsRemoved(DecalChunk chunk)
    {
        if (!IsDense(chunk))
        {
            Reset();
            return;
        }

        // Release removed objects even offscreen; later removals before Draw have nothing left to clear.
        if (_count != 0)
        {
            Array.Clear(_ordered, 0, _count);
            _count = 0;
        }
    }

    private static Vector2i ClampCell(Vector2 offset) =>
        new(Math.Clamp((int) MathF.Floor(offset.X / CellSize), 0, CellsPerAxis - 1),
            Math.Clamp((int) MathF.Floor(offset.Y / CellSize), 0, CellsPerAxis - 1));
}
