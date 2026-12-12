using Content.Arcane.Shared.Body;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Body;
using Content.Shared.Whitelist;

namespace Content.Arcane.Server.Body;

public sealed partial class OrganImplantExplodeSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ExplosionSystem _explosion = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<OrganImplantExplodeComponent, OrganGotInsertedEvent>(OnInserted);
    }

    private void OnInserted(Entity<OrganImplantExplodeComponent> ent, ref OrganGotInsertedEvent args)
    {
        if (TerminatingOrDeleted(ent) || ent.Comp.Triggered ||
            (!_whitelist.IsWhitelistFail(ent.Comp.Whitelist, args.Target) &&
                !_whitelist.IsWhitelistPass(ent.Comp.Blacklist, args.Target)))
            return;

        ent.Comp.Triggered = true;
        _explosion.QueueExplosion(ent, ent.Comp.ExplosionPrototype.Id, ent.Comp.TotalIntensity,
            ent.Comp.Slope, ent.Comp.MaxTileIntensity);
        QueueDel(ent);
    }
}
