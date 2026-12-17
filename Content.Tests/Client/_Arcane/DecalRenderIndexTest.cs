#nullable enable

using System.Collections.Generic;
using System.Numerics;
using Content.Client.Decals.Overlays;
using Content.Shared.Decals;
using NUnit.Framework;
using Robust.Shared.Maths;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class DecalRenderIndexTest
{
    [Test]
    public void ClippedViewportReflectsDecalReplacementAtUnchangedCount()
    {
        const int size = SharedDecalSystem.ChunkSize;
        const int fillerCount = 2 * size * size;
        var chunk = new DecalChunk();
        var original = NewDecal(new Vector2(1f, 4f));
        var replacement = NewDecal(new Vector2(2f, 4f));
        var outlier = NewDecal(new Vector2(-1f, 4f));
        chunk.Add(original);
        chunk.Add(outlier);
        for (var i = 0; i < fillerCount; i++)
            chunk.Add(NewDecal(new Vector2(size - 1f + i / (float) fillerCount, size - 0.5f)));

        Dictionary<Vector2i, DecalRenderIndex>? indexes = null;
        var visible = new List<Decal>();
        var narrow = new Box2(-2f, 1f, 4f, 6f);

        Check(narrow);
        chunk.Remove(original);
        chunk.Add(replacement);
        Check(narrow);

        // Intersect all index cells without covering the whole chunk.
        Check(new Box2(-2f, 1f, size - 1f, size - 1f));

        void Check(Box2 bounds)
        {
            visible.Clear();
            DecalRenderIndex.CollectChunk(ref indexes, Vector2i.Zero, chunk, bounds, visible);

            var expected = new List<Decal>();
            foreach (var decal in chunk)
            {
                if (bounds.Contains(decal.Coordinates))
                    expected.Add(decal);
            }

            Assert.That(visible, Is.EqualTo(expected));
        }
    }

    private static Decal NewDecal(Vector2 position) => new(position, "line", null, Angle.Zero, 0, false);
}
