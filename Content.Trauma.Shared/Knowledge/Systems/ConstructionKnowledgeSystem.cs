// SPDX-License-Identifier: AGPL-3.0-or-later

// Arcane-Start
using System.Linq;
// Arcane-End
using Content.Factory.Common.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Popups;
using Content.Trauma.Common.Construction;
using Content.Trauma.Common.Knowledge.Components;
/* // Arcane-Edit-Start
using Content.Trauma.Common.Quality;
*/ // Arcane-Edit-End
using Content.Trauma.Shared.Forging;
/* // Arcane-Edit-Start
using Content.Trauma.Shared.Knowledge.Quality;
*/ // Arcane-Edit-End

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// Controls construction knowledge requirements.
/// </summary>
public sealed partial class ConstructionKnowledgeSystem : EntitySystem
{
    /* // Arcane-Edit-Start
    [Dependency] private QualitySystem _quality = default!;
    */ // Arcane-Edit-End
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /* // Arcane-Edit-Start
    private static readonly ProtoId<QualityPrototype> BaseQuality = "BaseQuality";
    */ // Arcane-Edit-End
    // Arcane-Start
    private static readonly EntProtoId EngineeringKnowledge = "EngineeringKnowledge";
    private const int ConstructionExperience = 5;
    private const int ForgingExperience = 10;
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnConstructAttempt(Entity<KnowledgeHolderComponent> ent, ref ConstructAttemptEvent args)
    {
        if (args.Cancelled || !_knowledge.SkillsEnabled || !ProtoMan.Resolve<ConstructionPrototype>(args.Prototype, out var proto))
            return;

        if (_knowledge.GetContainer(ent) is not { } brain)
        {
            if (args.LogError)
                _popup.PopupEntity("You have no brain!", ent, ent, PopupType.MediumCaution);
            args.Cancelled = true;
            return;
        }

        // require theory knowledge mastery, you can't make something if you cant even understand what it is
        // practical knowledge just controls how easy it is to mess up
        foreach (var (id, mastery) in proto.Theory)
        {
            if (!brain.Comp.KnowledgeDict.TryGetValue(id, out var unit) || _knowledge.GetMastery(unit) < mastery)
            {
                if (args.LogError)
                {
                    var masteryName = _knowledge.GetMasteryString(mastery);
                    var name = ProtoMan.Index(id).Name;
                    _popup.PopupEntity($"You are missing {masteryName} {name} to construct that!", ent, ent, PopupType.MediumCaution);
                }
                args.Cancelled = true;
                return;
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnConstructed(Entity<KnowledgeHolderComponent> ent, ref ConstructedEvent args)
    {
        if (!ProtoMan.Resolve<ConstructionPrototype>(args.Prototype, out var proto))
            return;

        AddExperience(ent, proto.Theory.Keys.Append(EngineeringKnowledge).Distinct(), ConstructionExperience); // Arcane-Edit: successful construction trains Engineering independently of theory gates
    }

    [SubscribeLocalEvent]
    private void OnForgingCompleted(Entity<KnowledgeHolderComponent> ent, ref ForgingCompletedEvent args)
    {
        // Arcane-Edit-Start
        if (_knowledge.GetContainer(ent) is { } brain)
            _knowledge.AddExperience(brain, EngineeringKnowledge, ForgingExperience);
        // Arcane-Edit-End
    }

    // Arcane-Start
    private void AddExperience(EntityUid user, IEnumerable<EntProtoId> skills, int experience)
    {
        if (_knowledge.GetContainer(user) is not { } brain)
            return;

        foreach (var id in skills)
        {
            _knowledge.AddExperience(brain, id, experience);
        }
    }
    // Arcane-End
}
