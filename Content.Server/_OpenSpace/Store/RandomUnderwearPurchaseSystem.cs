using Content.Shared.Hands.EntitySystems;
using Content.Shared.Store;
using Robust.Shared.Random;

namespace Content.Server.Store.Systems;

public sealed partial class RandomUnderwearPurchaseSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MetaDataComponent, RandomUnderwearPurchaseEvent>(OnPurchased);
    }

    private void OnPurchased(EntityUid uid, MetaDataComponent _, ref RandomUnderwearPurchaseEvent args)
    {
        if (args.Variants.Count == 0)
            return;

        var product = SpawnAttachedTo(_random.Pick(args.Variants), Transform(uid).Coordinates);

        EntityManager.AddComponents(product, args.Mechanics, removeExisting: false);
        _hands.PickupOrDrop(uid, product);
    }
}
