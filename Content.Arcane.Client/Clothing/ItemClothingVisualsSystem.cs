using System.Linq;
using Content.Client.Clothing;
using Content.Client.DamageState;
using Content.Arcane.Shared.Clothing.Components;
using Content.Shared.Clothing;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Whitelist;
using Robust.Client.ResourceManagement;
using Robust.Shared.Containers;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Arcane.Client.Clothing.Systems;

public sealed partial class ItemClothingVisualsSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IResourceCache _cache = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ArcaneItemClothingVisualsComponent, GetEquipmentVisualsEvent>(
            OnGetEquipmentVisuals,
            after: new[] { typeof(ClientClothingSystem) });
        SubscribeLocalEvent<CatClothingVisualsComponent, GetEquipmentVisualsEvent>(OnGetCatVisuals,
            after: [typeof(ClientClothingSystem)]);
        SubscribeLocalEvent<ArcaneItemClothingVisualsComponent, EntInsertedIntoContainerMessage>(OnContainerChanged);
        SubscribeLocalEvent<ArcaneItemClothingVisualsComponent, EntRemovedFromContainerMessage>(OnContainerChanged);
    }

    private void OnContainerChanged(Entity<ArcaneItemClothingVisualsComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (ent.Comp.ContainerWhitelist != null && !ent.Comp.ContainerWhitelist.Contains(args.Container.ID))
            return;

        _item.VisualsChanged(ent);
    }

    private void OnContainerChanged(Entity<ArcaneItemClothingVisualsComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (ent.Comp.ContainerWhitelist != null && !ent.Comp.ContainerWhitelist.Contains(args.Container.ID))
            return;

        _item.VisualsChanged(ent);
    }

    private void OnGetCatVisuals(Entity<CatClothingVisualsComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        const string head = "head";
        const string catSuffix = "-cat";

        if (args.Slot is not (ClientClothingSystem.Jumpsuit or head))
            return;

        foreach (var (key, layer) in args.Layers)
        {
            if (key != $"{args.Slot}-0" || layer.State?.EndsWith(catSuffix, StringComparison.Ordinal) != true)
                continue;

            // Reserve both bookmarks before the first item is inserted, even when the hat goes on first.
            _sprite.LayerMapReserve(args.Equipee, ClientClothingSystem.Jumpsuit);
            _sprite.LayerMapReserve(args.Equipee, head);

            // The body and worn slots are rebuilt from the same appearance value, including on initial equip.
            if (!_appearance.TryGetData<MobState>(args.Equipee, MobStateVisuals.State, out var state) ||
                state is not (MobState.Critical or MobState.Dead) ||
                layer.RsiPath == null ||
                !_cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / layer.RsiPath, out var resource))
                return;

            var down = $"{layer.State[..^catSuffix.Length]}-dead";
            if (!resource.RSI.TryGetState(down, out _))
                return;

            layer.State = down;
            AlignDownedCatClothing(args.Equipee, state, layer);
            return;
        }
    }

    private void AlignDownedCatClothing(EntityUid wearer, MobState state, PrototypeLayerData layer)
    {
        // Read the configured pose; the body visualizer may not have run yet.
        if (!TryComp<DamageStateVisualsComponent>(wearer, out var visuals) ||
            !visuals.States.TryGetValue(state, out var layers) ||
            !layers.TryGetValue(DamageStateVisualLayers.Base, out var pose))
            return;

        // The shared clothing art is aligned to cat_dead. Offsets are in pixels, Y up.
        Vector2 offset;
        switch (pose)
        {
            case "caracal_dead":
                offset = new Vector2(0, -11);
                break;
            case "spacecat_dead":
                offset = new Vector2(-1, -12);
                break;
            case "kitten_dead":
                offset = new Vector2(0, -13);
                layer.Scale = (layer.Scale ?? Vector2.One) * 0.75f;
                break;
            default:
                return;
        }

        layer.Offset = (layer.Offset ?? Vector2.Zero) + offset / EyeManager.PixelsPerMeter;
    }

    private void OnGetEquipmentVisuals(
        Entity<ArcaneItemClothingVisualsComponent> ent,
        ref GetEquipmentVisualsEvent args)
    {
        if (ent.Comp.ClothingVisuals.Count == 0)
            return;

        if (!ent.Comp.ClothingVisuals.TryGetValue(args.Slot, out var layers) || layers.Count == 0)
            return;

        var contained = _container.GetAllContainers(ent.Owner)
            .Where(c => ent.Comp.ContainerWhitelist?.Contains(c.ID) ?? true)
            .SelectMany(c => c.ContainedEntities)
            .ToArray();

        if (contained.Length == 0)
            return;

        var i = 0;
        foreach (var entry in layers)
        {
            var matched = false;
            foreach (var containedEnt in contained)
            {
                if (!_whitelist.IsWhitelistPassOrNull(entry.Whitelist, containedEnt))
                    continue;

                matched = true;
                break;
            }

            if (!matched)
                continue;

            var layer = entry.Layer;

            var key = layer.MapKeys?.FirstOrDefault();
            if (key == null)
            {
                key = $"{args.Slot}-arcane-{i}";
                i++;
            }

            args.Layers.Add((key, layer));
        }
    }
}
