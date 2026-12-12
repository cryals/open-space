using Content.Shared.Damage.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Common.Throwing;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Scales ordinary thrown impact damage independently of explicit stamina damage.
/// </summary>
public sealed partial class ThrowingSkillSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    private static readonly EntProtoId ThrowingKnowledge = "ThrowingKnowledge";

    [SubscribeLocalEvent]
    private void OnModifyThrowDamage(Entity<DamageOtherOnHitComponent> ent, ref BeforeDamageOtherOnHitEvent args)
    {
        if (args.Cancelled || !_knowledge.SkillsEnabled || args.User is not { } user || _knowledge.GetContainer(user) == null)
            return;

        args.BaseDamage *= CommonKnowledgeSystem.SkillMultiplier(_knowledge.GetKnowledgeLevel(user, ThrowingKnowledge));
    }
}
