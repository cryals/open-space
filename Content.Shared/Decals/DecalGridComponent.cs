using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Generic;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;

namespace Content.Shared.Decals;

// Trauma - completely rewrote decals to be entity based
[RegisterComponent]
[Access(typeof(SharedDecalSystem))]
[NetworkedComponent]
public sealed partial class DecalGridComponent : Component
{
    [Access(Other = AccessPermissions.ReadExecute)]
    [DataField]
    public DecalGridChunkCollection ChunkCollection = new(new());

    public sealed class DecalChunk
    {
        private readonly HashSet<Decal> _decals = new(); // Arcane-Edit: Public mutable storage > Track membership changes through methods

        // Arcane-Start
        public int Count => _decals.Count;
        /// <summary>
        /// Enumerates decals without exposing mutable storage.
        /// </summary>
        public HashSet<Decal>.Enumerator GetEnumerator() => _decals.GetEnumerator();
        /// <summary>
        /// Advances only when the chunk membership changes.
        /// </summary>
        public uint Revision { get; private set; }
        /// <summary>
        /// Raised after removals so snapshots can release their references without waiting for a draw.
        /// </summary>
        public event Action<DecalChunk>? DecalsRemoved;

        /// <summary>
        /// Adds the decal and advances the revision only for a new member.
        /// </summary>
        public void Add(Decal decal)
        {
            if (_decals.Add(decal))
                Revision++;
        }

        /// <summary>
        /// Notifies snapshot owners after removing a present decal and advancing the revision.
        /// </summary>
        public void Remove(Decal decal)
        {
            if (!_decals.Remove(decal))
                return;

            Revision++;
            DecalsRemoved?.Invoke(this);
        }

        /// <summary>
        /// Removes matching decals with one revision update and one removal notification.
        /// </summary>
        public void RemoveWhere(Predicate<Decal> predicate)
        {
            if (_decals.RemoveWhere(predicate) == 0)
                return;

            Revision++;
            DecalsRemoved?.Invoke(this);
        }
        // Arcane-End
    }

    [DataRecord]
    public partial record DecalGridChunkCollection(Dictionary<Vector2i, DecalChunk> ChunkCollection);
}
