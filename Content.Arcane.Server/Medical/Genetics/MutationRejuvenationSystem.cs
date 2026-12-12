using System.Linq;
using Content.Shared._Arcane.Administration;
using Content.Trauma.Shared.Genetics.Mutations;

namespace Content.Arcane.Server.Medical.Genetics;

public sealed partial class MutationRejuvenationSystem : EntitySystem
{
    [Dependency] private MutationSystem _mutation = default!;

    [SubscribeLocalEvent]
    private void OnAdminRejuvenated(Entity<MutatableComponent> ent, ref AdminRejuvenatedEvent args)
    {
        if (ent.Comp.Mutations.Count == 0)
            return;

        var acquired = ent.Comp.Mutations.Keys
            .Where(id => !Enumerable.Contains(ent.Comp.DefaultMutations.Keys, id))
            .ToArray();

        // A prerequisite can only be removed after the mutation that requires it.
        for (var pass = 0; pass < acquired.Length; pass++)
        {
            if (!_mutation.RemoveMutations(ent.AsNullable(), acquired))
                break;
        }
    }
}
