using Content.Arcane.Shared.Knowledge;
using Content.Shared.Body;
using Content.Shared.EntityEffects;

namespace Content.Arcane.Shared.EntityEffects;

public sealed partial class AntagKnowledgeBonusEffectSystem : EntityEffectSystem<BodyComponent, AntagKnowledgeBonus>
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SkillModifierSystem _modifiers = default!;

    protected override void Effect(Entity<BodyComponent> ent, ref EntityEffectEvent<AntagKnowledgeBonus> args)
    {
        if (!_net.IsServer)
            return;

        var bonuses = new Dictionary<EntProtoId, int>();
        foreach (var skill in SkillModifierSystem.MainSkills)
            bonuses[skill] = args.Effect.Bonus;
        _modifiers.SetAntagBonuses(ent, bonuses);
    }
}
