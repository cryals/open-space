// SPDX-License-Identifier: AGPL-3.0-or-later

/* // Arcane-Edit-Start
using Content.Server.Cargo.Components;
using Content.Trauma.Shared.Knowledge.Quality;
*/ // Arcane-Edit-End
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Server.Knowledge;

public sealed class KnowledgeSystem : SharedKnowledgeSystem
{
    /* // Arcane-Edit-Start
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StaticPriceComponent, ApplyQualityEvent>(OnApplyStaticPriceQuality);
    }

    private void OnApplyStaticPriceQuality(Entity<StaticPriceComponent> ent, ref ApplyQualityEvent args)
    {
        ent.Comp.Price *= args.Modifier(args.Proto.Price);
    }
    */ // Arcane-Edit-End
}
