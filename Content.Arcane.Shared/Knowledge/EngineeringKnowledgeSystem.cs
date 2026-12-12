using Content.Shared.Construction;
using Content.Shared.Medical.Healing;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Applies tool and construction proficiency; required levels are authored on graph steps.
/// </summary>
public sealed partial class EngineeringKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly EntProtoId Engineering = "EngineeringKnowledge";
    private static readonly ProtoId<TagPrototype> SurgicalTool = "SurgeryTool";

    [SubscribeLocalEvent]
    private void OnToolDelay(Entity<KnowledgeHolderComponent> ent, ref GetToolUseDelayEvent args)
    {
        // Improvised engineering tools also have SurgeryToolComponent; the tag identifies medical instruments.
        if (!_knowledge.SkillsEnabled || _tags.HasTag(args.Tool, SurgicalTool) || HasComp<HealingComponent>(args.Tool))
            return;

        args.Delay *= DelayMultiplier(ent);
    }

    [SubscribeLocalEvent]
    private void OnConstructionDelay(Entity<KnowledgeHolderComponent> ent, ref GetConstructionDelayEvent args)
    {
        if (_knowledge.SkillsEnabled)
            args.Delay *= DelayMultiplier(ent);
    }

    [SubscribeLocalEvent]
    private void OnConstructionAttempt(Entity<KnowledgeHolderComponent> ent, ref ConstructionStepAttemptEvent args)
    {
        if (args.Cancelled || !_knowledge.SkillsEnabled)
            return;

        foreach (var (skill, required) in args.Step.SkillRequirements)
        {
            if (_knowledge.GetKnowledgeLevel(ent.Owner, skill) >= required)
                continue;

            args.Cancelled = true;
            if (args.ShowPopup)
                _popup.PopupEntity(Loc.GetString("construction-insufficient-skill", ("skill", ProtoMan.Index(skill).Name), ("level", required)), ent, ent);
            return;
        }
    }

    private float DelayMultiplier(EntityUid user)
        => CommonKnowledgeSystem.SkillPenaltyMultiplier(_knowledge.GetKnowledgeLevel(user, Engineering));
}
