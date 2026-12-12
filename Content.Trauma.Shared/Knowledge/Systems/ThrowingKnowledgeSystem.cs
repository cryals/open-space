// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Throwing;
using Content.Trauma.Shared.Containers;
using Content.Trauma.Shared.Knowledge.Components;
using Robust.Shared.Physics.Components;
// Arcane-Start
using Content.Trauma.Common.Knowledge.Systems;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class ThrowingKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    private static readonly EntProtoId ThrowingKnowledge = "ThrowingKnowledge";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KnowledgeHolderComponent, ModifyThrowInsertChanceEvent>(_knowledge.RelayEvent);
        SubscribeLocalEvent<ThrowInsertKnowledgeComponent, ModifyThrowInsertChanceEvent>(OnModifyThrowInsertChance);
        SubscribeLocalEvent<PhysicsComponent, ModifyThrownSpeedEvent>(OnModifyThrowSpeed);
    }

    private void OnModifyThrowInsertChance(Entity<ThrowInsertKnowledgeComponent> ent, ref ModifyThrowInsertChanceEvent args)
    {
        var level = _knowledge.GetLevel(ent);
        args.Chance *= ent.Comp.Curve.GetCurve(level); // Arcane-Edit: args.Chance += ent.Comp.Curve.GetCurve(level); > args.Chance *= ent.Comp.Curve.GetCurve(level);
    }

    public void OnModifyThrowSpeed(Entity<PhysicsComponent> ent, ref ModifyThrownSpeedEvent args)
    {
        var user = args.User;
        var baseThrowSpeed = args.BaseThrowSpeed;

        if (_knowledge.GetContainer(user) is not { } brain)
            return;

        // Arcane-Edit-Start
        if (_knowledge.SkillsEnabled)
            baseThrowSpeed *= CommonKnowledgeSystem.SkillMultiplier(_knowledge.GetKnowledgeLevel(user, ThrowingKnowledge));
        // Arcane-Edit-End

        // Make it so you gotta throw it further then just at a wall in front.
        // Arcane-Edit-Start: limit distance * 5 > no limit, a too short throw still gives nothing
        if (args.Distance >= 1f)
            _knowledge.AddExperience(brain, ThrowingKnowledge, 1);
        // Arcane-Edit-End

        args.BaseThrowSpeed = baseThrowSpeed;
    }

}
