// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge.Components; // Arcane

namespace Content.Trauma.Common.Knowledge;

/// <summary>
/// Stores changes to skill masteries for either a species or character.
/// For a species it is used inside <see cref="KnowledgeProfilePrototype"/> and is absolute.
/// For a character it is relative to the species.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct KnowledgeProfile
{
    /// <summary>
    /// Each skill and the mastery level from [0, Costs.Length] (usually 5)
    /// </summary>
    public Dictionary<EntProtoId, int> Mastery;

    public KnowledgeProfile(Dictionary<EntProtoId, int> mastery)
    {
        Mastery = mastery;
    }

    /// <summary>
    /// Create an empty profile which uses the parent as-is.
    /// </summary>
    public KnowledgeProfile()
        : this(new Dictionary<EntProtoId, int>())
    {
    }

    /// <summary>
    /// Make a deep copy of another profile
    /// </summary>
    public KnowledgeProfile(KnowledgeProfile other)
        : this(new Dictionary<EntProtoId, int>(other.Mastery))
    {
    }

    /// <summary>
    /// Verify potentially outdated/untrusted profile data.
    /// </summary>
    public static KnowledgeProfile Verify(Dictionary<string, int> mastery, IPrototypeManager proto, IComponentFactory factory) // Arcane-Edit: Verify(mastery, proto) > Verify(mastery, proto, factory)
    {
        var profile = new KnowledgeProfile();
        // Arcane-Edit-Start
        var total = 0;
        foreach (var (id, level) in mastery)
        // Arcane-Edit-End
        {
            // Arcane-Edit-Start
            // Deleted skills and non-selectable knowledge do not invalidate the remaining choices.
            if (!proto.TryIndex<EntityPrototype>(id, out var entity) ||
                !entity.TryComp<KnowledgeComponent>(out var skill, factory) || skill.Costs is not { } costs)
            // Arcane-Edit-End
                continue;

            // Arcane-Edit-Start
            if (level < KnowledgeComponent.MinSkillLevel || level > KnowledgeComponent.MaxSkillLevel || level >= costs.Length)
                return new KnowledgeProfile();

            total += costs[level];
            if (total > KnowledgeComponent.CharacterPointLimit)
                return new KnowledgeProfile();

            profile.Mastery[id] = level;
            // Arcane-Edit-End
        }
        return profile;
    }

    public bool MemberwiseEquals(KnowledgeProfile other)
    {
        if (Mastery.Count != other.Mastery.Count)
            return false;

        foreach (var (id, change) in Mastery)
        {
            if (!other.Mastery.TryGetValue(id, out var otherChange) || otherChange != change)
                return false;
        }

        return true;
    }
}
