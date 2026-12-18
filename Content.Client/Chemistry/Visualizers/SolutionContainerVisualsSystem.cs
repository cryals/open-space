// <Trauma>
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
// </Trauma>
using Content.Client.Items.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Rounding;
using Robust.Client.GameObjects;
using Robust.Shared.Containers; // Arcane

namespace Content.Client.Chemistry.Visualizers;

public sealed partial class SolutionContainerVisualsSystem : VisualizerSystem<SolutionContainerVisualsComponent>
{
    [Dependency] private ItemSystem _itemSystem = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!; // Arcane
    [Dependency] private SharedSolutionContainerSystem _solutionContainers = default!; // Goobstation

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SolutionContainerVisualsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SolutionContainerVisualsComponent, GetInhandVisualsEvent>(OnGetHeldVisuals);
        SubscribeLocalEvent<SolutionContainerVisualsComponent, GetEquipmentVisualsEvent>(OnGetClothingVisuals);
        // Arcane-Start
        SubscribeLocalEvent<SolutionContainerVisualsComponent, EntInsertedIntoContainerMessage>(OnSlotItemInserted);
        SubscribeLocalEvent<SolutionContainerVisualsComponent, EntRemovedFromContainerMessage>(OnSlotItemRemoved);
        // Arcane-End
    }

    // Arcane-Start
    private void OnSlotItemInserted(Entity<SolutionContainerVisualsComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        QueueSlotVisualUpdate(ent, args.Container.ID);
    }

    private void OnSlotItemRemoved(Entity<SolutionContainerVisualsComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        QueueSlotVisualUpdate(ent, args.Container.ID);
    }

    private void QueueSlotVisualUpdate(Entity<SolutionContainerVisualsComponent> ent, string slotId)
    {
        if (ent.Comp.InsertedItemSlotID == slotId && TryComp(ent, out AppearanceComponent? appearance))
            AppearanceSystem.QueueUpdate(ent, appearance);
    }
    // Arcane-End

    private void OnMapInit(EntityUid uid, SolutionContainerVisualsComponent component, MapInitEvent args)
    {
        component.InitialDescription = MetaData(uid).EntityDescription;
    }

    protected override void OnAppearanceChange(EntityUid uid, SolutionContainerVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        // Check if the solution that was updated is the one set as represented
        if (component.InsertedItemSlotID == null && !string.IsNullOrEmpty(component.SolutionName) // Arcane-Edit: All layers > host-backed layers only.
            && AppearanceSystem.TryGetData(uid, SolutionContainerVisuals.SolutionName, out string name, args.Component)
            && name != component.SolutionName)
            return;

        // <Goob>
        float fraction = 0;
        SolutionComponent? solutionComponent = null;
        if (component.InsertedItemSlotID != null)
        {
            GetSolutionFromEntity(uid, component.InsertedItemSlotID, component.SolutionName, out solutionComponent); // Arcane-Edit: Slot lookup > slot and solution lookup.
            if (solutionComponent != null)
                fraction = solutionComponent.Solution.FillFraction;
        }
        else if (!AppearanceSystem.TryGetData<float>(uid, SolutionContainerVisuals.FillFraction, out fraction, args.Component))
            return;
        // </Goob>

        // C# moment; setting it as nullable (even though it's not) avoids a
        // gazillion .AsNullable calls.
        Entity<SpriteComponent?> ent = (uid, args.Sprite);
        if (!SpriteSystem.LayerMapTryGet(ent, component.Layer, out var fillLayer, false))
            return;

        var maxFillLevels = component.MaxFillLevels;
        var fillBaseName = component.FillBaseName;
        var changeColor = component.ChangeColor;
        var fillSprite = component.MetamorphicDefaultSprite;

        // Currently some solution methods such as overflowing will try to update appearance with a
        // volume greater than the max volume. We'll clamp it so players don't see
        // a giant error sign and error for debug.
        if (fraction > 1f)
        {
            Log.Error($"Attempted to set solution container visuals volume ratio on {ToPrettyString(uid)} to a "
                       + $"value greater than 1. Volume should never be greater than max volume!");
            fraction = 1f;
        }

        if (!component.Metamorphic)
            SpriteSystem.LayerSetVisible(ent, fillLayer, true);
        else
        {
            var reagentProto = MetamorphicChanged(uid, component, args, ent, fillLayer);

            if (reagentProto?.MetamorphicMaxFillLevels > 0)
            {
                SpriteSystem.LayerSetVisible(ent, fillLayer, true);
                maxFillLevels = reagentProto.MetamorphicMaxFillLevels;
                fillBaseName = reagentProto.MetamorphicFillBaseName;
                changeColor = reagentProto.MetamorphicChangeColor;
                fillSprite = reagentProto.MetamorphicSprite ?? fillSprite;
            }
            else if (reagentProto?.MetamorphicSprite == null)
                // The reagent has no metamorphic sprite, but the default one
                // will still be used. So we set the fill to visible.
                SpriteSystem.LayerSetVisible(ent, fillLayer, true);
            else
                SpriteSystem.LayerSetVisible(ent, fillLayer, false);
        }

        var closestFillSprite = ContentHelpers.RoundToLevels(fraction, 1, maxFillLevels + 1);

        if (closestFillSprite > 0)
        {
            if (fillBaseName == null)
                return;

            if (fillSprite != null)
                SpriteSystem.LayerSetSprite(ent, fillLayer, fillSprite);

            SpriteSystem.LayerSetRsiState(ent, fillLayer, fillBaseName + closestFillSprite);

            if (component.InsertedItemSlotID != null && solutionComponent != null) // <Goob>
            {
                var sol = solutionComponent.Solution;
                SpriteSystem.LayerSetColor(ent, fillLayer, sol.GetColor(ProtoMan));
            }
            else if (changeColor && AppearanceSystem.TryGetData<Color>(uid, SolutionContainerVisuals.Color, out var color, args.Component))
                SpriteSystem.LayerSetColor(ent, fillLayer, color); // </Goob>
        }
        else
        {
            if (component.EmptySpriteName == null)
                SpriteSystem.LayerSetVisible(ent, fillLayer, false);
            else
            {
                SpriteSystem.LayerSetRsiState(ent, fillLayer, component.EmptySpriteName);
                SpriteSystem.LayerSetColor(ent, fillLayer, changeColor ? component.EmptySpriteColor : Color.White);
            }
        }

        // <Goob>
        var parentuid = Transform(uid).ParentUid;
        var parentApp = CompOrNull<AppearanceComponent>(parentuid);
        if (parentApp != null && HasComp<SolutionContainerVisualsComponent>(parentuid))
            AppearanceSystem.QueueUpdate(parentuid, parentApp);
        // </Goob>

        // in-hand visuals
        _itemSystem.VisualsChanged(uid);
    }

    /// <summary>
    /// Reads the solution of the item in the visualized slot. <!-- Arcane-Edit: Cartridge-specific > slot-backed solution. -->
    /// </summary>
    private bool GetSolutionFromEntity(EntityUid containerUid, string insertedItemSlotID, string? solutionName, out SolutionComponent? solutionComponent) // Arcane-Edit: Slot only > slot and solution name.
    {
        solutionComponent = null;
        // Arcane-Edit-Start: A cartridge has a named solution but is not a dispenser container.
        if (_itemSlots.GetItemOrNull(containerUid, insertedItemSlotID) is not { } insertedUid)
            return false;
        // Arcane-Edit-End

        // Arcane-Start
        if (solutionName != null && _solutionContainers.TryGetSolution(insertedUid, solutionName, out var named))
        {
            solutionComponent = named;
            return true;
        }
        // Arcane-End

        if (!_solutionContainers.TryGetFitsInDispenser(insertedUid, out var solution, out _)) // Arcane-Edit: Dispenser lookup with separate null checks > Dispenser lookup for the resolved slot item
            return false;

        solutionComponent = solution;
        return true;
    }

    // Goobstation end

    private ReagentPrototype? MetamorphicChanged(EntityUid uid,
        SolutionContainerVisualsComponent component,
        AppearanceChangeEvent args,
        Entity<SpriteComponent?> ent,
        int fillLayer)
    {
        if (!AppearanceSystem.TryGetData(uid,
                SolutionContainerVisuals.BaseOverride,
                out string baseOverride,
                args.Component))
            return null;

        var reagentProto = ProtoMan.Index<ReagentPrototype>(baseOverride);

        if (SpriteSystem.LayerMapTryGet(ent, component.OverlayLayer, out var overlayLayer, false))
            SpriteSystem.LayerSetVisible(ent, overlayLayer, reagentProto.MetamorphicSprite is null);

        if (!SpriteSystem.LayerMapTryGet(ent, component.BaseLayer, out var baseLayer, false))
            return null;

        if (reagentProto.MetamorphicSprite is { } sprite)
            SpriteSystem.LayerSetSprite(ent, baseLayer, sprite);
        else
        {
            SpriteSystem.LayerSetVisible(ent, fillLayer, true);
            if (component.MetamorphicDefaultSprite != null)
                SpriteSystem.LayerSetSprite(ent, baseLayer, component.MetamorphicDefaultSprite);
        }

        return reagentProto;
    }

    private void OnGetHeldVisuals(Entity<SolutionContainerVisualsComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (ent.Comp.InHandsFillBaseName == null)
            return;

        if (!TryComp<ItemComponent>(ent, out var item))
            return;

        var inhandPrefix = item.HeldPrefix == null ? "inhand-" : $"{item.HeldPrefix}-inhand-";
        var layerKeyPrefix = inhandPrefix + args.Location.ToString().ToLowerInvariant() + ent.Comp.InHandsFillBaseName;

        if (GetVisualsLayer(ent, layerKeyPrefix, ent.Comp.InHandsMaxFillLevels) is { } layer)
            args.Layers.Add(layer);
    }

    private void OnGetClothingVisuals(Entity<SolutionContainerVisualsComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (ent.Comp.EquippedFillBaseName == null)
            return;

        if (!TryComp<ClothingComponent>(ent, out var clothing))
            return;

        var equippedPrefix = clothing.EquippedPrefix == null
            ? $"equipped-{args.Slot}"
            : $" {clothing.EquippedPrefix}-equipped-{args.Slot}";
        var layerKeyPrefix = equippedPrefix + ent.Comp.EquippedFillBaseName;

        if (GetVisualsLayer(ent, layerKeyPrefix, ent.Comp.EquippedMaxFillLevels) is { } layer)
            args.Layers.Add(layer);
    }

    private (string Key, PrototypeLayerData Layer)? GetVisualsLayer(Entity<SolutionContainerVisualsComponent> ent,
        string layerKeyPrefix,
        int maxFillLevels)
    {
        if (!TryComp<AppearanceComponent>(ent, out var appearance))
            return null;

        if (!AppearanceSystem.TryGetData<float>(ent,
                SolutionContainerVisuals.FillFraction,
                out var fraction,
                appearance))
            return null;

        var closestFillSprite = ContentHelpers.RoundToLevels(fraction, 1, maxFillLevels + 1);
        if (closestFillSprite <= 0)
            return null;

        var layer = new PrototypeLayerData();
        var key = layerKeyPrefix + closestFillSprite;

        // Make sure the sprite state is valid so we don't show a big red error message
        // This saves us from having to make fill level sprites for every possible slot the item could be in (including pockets).
        if (!TryComp<SpriteComponent>(ent, out var sprite)
            || sprite.BaseRSI?.TryGetState(key, out _) != true)
            return null;

        layer.State = key;

        if (ent.Comp.ChangeColor
            && AppearanceSystem.TryGetData<Color>(ent, SolutionContainerVisuals.Color, out var color, appearance))
            layer.Color = color;

        return (key, layer);

    }
}
