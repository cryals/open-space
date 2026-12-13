// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityEffects;
using Content.Trauma.Shared.Genetics.Mutations;
using Content.Shared._Arcane.Genetics; // Arcane

namespace Content.Trauma.Shared.EntityEffects;

/// <summary>
/// Adds a mutation to the target entity.
/// </summary>
public sealed partial class AddMutation : EntityEffectBase<AddMutation>
{
    /// <summary>
    /// The mutation to add.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId<MutationComponent> Mutation;

    /// <summary>
    /// Hide popups for the target if true.
    /// </summary>
    [DataField]
    public bool Automatic;

    /// <summary>
    /// Multiplier on difficulty for sequencing the mutation.
    /// </summary>
    [DataField]
    public float Difficulty = 1f;

    // Arcane-Start
    /// <summary>
    /// This effect grants a starting character trait, not an acquired mutation.
    /// </summary>
    [DataField]
    public bool StartingTrait;
    // Arcane-End
}

public sealed partial class AddMutationEffectSystem : EntityEffectSystem<MutatableComponent, AddMutation>
{
    [Dependency] private MutationSystem _mutation = default!;

    protected override void Effect(Entity<MutatableComponent> ent, ref EntityEffectEvent<AddMutation> args)
    {
        var e = args.Effect;
        // Arcane-Edit-Start: Preserve the provenance of a successfully granted starting trait.
        if (_mutation.AddMutation(ent.AsNullable(), e.Mutation, user: args.User,
                automatic: e.Automatic, predicted: args.Predicted, difficulty: e.Difficulty) &&
            e.StartingTrait && _mutation.GetMutation(ent, e.Mutation) is { } granted)
            EnsureComp<StartingTraitMutationComponent>(granted);
        // Arcane-Edit-End
    }
}
