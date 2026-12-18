// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// Provides API for working with <see cref="KnowledgeProfile"/>.
/// </summary>
public abstract partial class SharedKnowledgeSystem
{
    /* // Arcane-Edit-Start
    private List<EntProtoId> _invalid = new();

    */ // Arcane-Edit-End
    public override void EnsureProfileValid([ForbidLiteral] ProtoId<KnowledgeProfilePrototype> parentId, ref KnowledgeProfile profile)
    {
        // Arcane-Edit-Start
        var selections = new Dictionary<string, int>();
        foreach (var (id, level) in profile.Mastery)
            selections[id.Id] = level;
        // Arcane-Edit-End

        profile = KnowledgeProfile.Verify(selections, ProtoMan, Factory); // Arcane-Edit: Verify(selections, ProtoMan) > Verify(selections, ProtoMan, Factory)
    }

    public override void ApplyProfile(EntityUid target, [ForbidLiteral] ProtoId<KnowledgeProfilePrototype> parentId, KnowledgeProfile profile)
    {
        if (!SkillsEnabled || GetContainer(target) is not { } ent)
            return;

        var parent = ProtoMan.Index(parentId);
        ApplyProfile(ent, parent.Profile); // species skills first, can't be removed
        ApplyProfile(ent, profile, parent.PointsLimit); // then your extra skills, limited by species points limit
    }

    /// <summary>
    /// Applies a knowledge profile to a given knowledge container, not using points.
    /// </summary>
    public void ApplyProfile(Entity<KnowledgeContainerComponent> ent, KnowledgeProfile profile)
    {
        if (!SkillsEnabled)
            return;

        foreach (var (id, mastery) in profile.Mastery)
        {
            if (RaiseMastery(ent, id, mastery, popup: false) == null)
            {
                Log.Error($"Failed to give {ToPrettyString(ent.Comp.Holder)} knowledge {id}!");
                continue;
            }
        }
    }

    /// <summary>
    /// Applies a knowledge profile to a given knowledge container, using limited points.
    /// </summary>
    public void ApplyProfile(Entity<KnowledgeContainerComponent> ent, KnowledgeProfile profile, int points)
    {
        if (!SkillsEnabled)
            return;

        foreach (var (id, mastery) in profile.Mastery)
        {
            // Arcane-Edit-Start: a removed choice in an old profile must not discard the remaining choices
            if (SkillCost(id, mastery) is not { } cost)
                continue;

            if (points < cost)
                return;
            // Arcane-Edit-End

            if (RaiseMastery(ent, id, mastery, popup: false) == null)
            {
                Log.Error($"Failed to give {ToPrettyString(ent.Comp.Holder)} knowledge {id}!");
                continue;
            }

            points -= cost;
        }
    }

    public override int ProfileCost(KnowledgeProfile profile)
    {
        var total = 0;
        foreach (var (id, mastery) in profile.Mastery)
        {
            total += SkillCost(id, mastery) ?? 0; // this should never have locked skills so ignore if it happens
        }
        return total;
    }

    /// <summary>
    /// Gets the costs to have a skill at each allowed mastery level.
    /// Returns null if the skill cannot be picked.
    /// </summary>
    public int[]? SkillCosts(EntProtoId id)
        => AllKnowledges.TryGetValue(id, out var comp) && comp.Costs is { } costs
            ? costs
            : null;

    /// <summary>
    /// Gets the cost to have a skill at a given mastery level.
    /// Returns null if the skill cannot be picked or the mastery is invalid.
    /// </summary>
    public int? SkillCost(EntProtoId id, int mastery)
        => SkillCosts(id) is {} costs && mastery >= 0 && mastery < costs.Length
            ? costs[mastery]
            : null;
}
