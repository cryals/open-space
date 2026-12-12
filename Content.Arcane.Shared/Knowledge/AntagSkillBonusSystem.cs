using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Roles;
using Content.Trauma.Common.Wizard;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Applies the current antagonist's slot on role assignment, including assignments before a body exists.
/// </summary>
public sealed partial class AntagSkillBonusSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SkillModifierSystem _modifiers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AntagSkillBonusComponent, RoleGotAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<AntagSkillBonusComponent, RoleGotRemovedEvent>(OnRoleRemoved);
        SubscribeLocalEvent<SkillModifiersComponent, MindAddedMessage>(OnMindAdded,
            after: [typeof(SharedKnowledgeSystem)]);
    }

    private void OnRoleAdded(Entity<AntagSkillBonusComponent> ent, ref RoleGotAddedEvent args)
    {
        if (args.Mob is { } body)
            Apply(body, ent.Comp.Bonus);
    }

    private void OnRoleRemoved(Entity<AntagSkillBonusComponent> ent, ref RoleGotRemovedEvent args)
    {
        if (args.Mob is not { } body || !TryComp<MindComponent>(args.Mind, out var mind))
            return;

        var bonus = 0;
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (role != ent.Owner && !Deleted(role) && TryComp<AntagSkillBonusComponent>(role, out var remaining))
                bonus = remaining.Bonus;
        }
        Apply(body, bonus);
    }

    private void OnMindAdded(Entity<SkillModifiersComponent> ent, ref MindAddedMessage args)
    {
        if (!_net.IsServer || HasComp<MindSwappingComponent>(ent))
            return;

        foreach (var role in args.Mind.Comp.MindRoleContainer.ContainedEntities)
        {
            if (TryComp<AntagSkillBonusComponent>(role, out var bonus))
                Apply(ent, bonus.Bonus);
        }
    }

    private void Apply(EntityUid body, int bonus)
    {
        if (!_net.IsServer || HasComp<MindSwappingComponent>(body))
            return;

        var bonuses = new Dictionary<EntProtoId, int>();
        foreach (var skill in SkillModifierSystem.MainSkills)
            bonuses[skill] = bonus;
        _modifiers.SetAntagBonuses(body, bonuses);
    }
}
