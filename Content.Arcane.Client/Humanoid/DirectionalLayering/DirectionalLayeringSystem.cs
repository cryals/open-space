using System.Linq;
using Content.Client.Eye;
using Content.Client.Humanoid;
using Content.Client.Holopad;
using Content.Client.Hands.Systems;
using Content.Client.Inventory;
using Content.Client.Body;
using Content.Client.DisplacementMap;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Robust.Shared.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Arcane.Client.Humanoid.DirectionalLayering;

/// <summary>
///     Keeps a humanoid's ears against the hair and the cloak over the bag, and moves the tail by which side of the
///     character faces the camera. Orders held items in profile and puts moth front wings below the backpack.
///     Body and clothing blocks move relative to stable base layers. In profile, existing held layers move as a group.
/// </summary>
public sealed partial class DirectionalLayeringSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private MarkingManager _markingManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly object[] LegLayers =
    {
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LFoot,
    };

    private readonly Dictionary<EntityUid, LayeringState> _states = new();
    private readonly Dictionary<(string MarkingId, string RsiState), string> _markingKeys = new();
    private static readonly ProtoId<SpeciesPrototype> HarpySpecies = "Harpy";

    private sealed class LayeringState
    {
        public DirectionalView? View;
        public DirectionalView? DummyView;
        public List<object> TailKeys = new();
        public object? TailEdgeKey;
        public bool EarsAboveHair;
        public bool MarkingsDirty = true;
        public bool HeldLayersDirty = true;
        public readonly List<List<Marking>> MarkingLists = new();
    }

    private enum DirectionalView
    {
        Front,
        East,
        West,
        Back,
    }

    public override void Initialize()
    {
        base.Initialize();

        // The view is read from the final world and eye rotation of this frame, right before the sprites render.
        UpdatesAfter.Add(typeof(TransformSystem));
        UpdatesAfter.Add(typeof(EyeLerpingSystem));

        SubscribeLocalEvent<VisualBodyComponent, VisualBodyMarkingsChangedEvent>(OnMarkingsChanged);
        SubscribeLocalEvent<VisualBodyComponent, VisualBodyLayersChangedEvent>(OnLayersChanged);
        SubscribeLocalEvent<VisualBodyComponent, ProfilePreviewSpriteDrawingEvent>(OnPreviewDrawing);
        SubscribeLocalEvent<VisualBodyComponent, HologramAppearanceCopiedEvent>(OnHologramAppearanceCopied);
        SubscribeLocalEvent<VisualBodyComponent, AfterAutoHandleStateEvent>(OnBodyState);
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
        SubscribeLocalEvent<EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
        SubscribeLocalEvent<VisualBodyComponent, ComponentRemove>(OnRemove);
    }

    public override void Shutdown()
    {
        _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        _states.Clear();
        _markingKeys.Clear();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        // Polled every frame instead of reacting to MoveEvent: parent and grid rotation, eye rotation and server
        // corrections of a predicted rotation all change the rendered direction without a reliable event.
        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var query = EntityQueryEnumerator<VisualBodyComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var humanoid, out var sprite, out var xform))
        {
            if (!HasComp<HumanoidProfileComponent>(uid) &&
                (!_states.TryGetValue(uid, out var dummyState) || dummyState.DummyView == null))
                continue;

            var state = GetState(uid);
            // Nullspace dummies are only drawn by SpriteViews, which render them with an unrotated eye.
            var eye = xform.MapID == MapId.Nullspace ? Angle.Zero : eyeRotation;
            var view = state.DummyView
                ?? (sprite.EnableDirectionOverride
                    ? GetView(sprite.DirectionOverride)
                    : GetView(_transform.GetWorldRotation(xform) + eye));

            if (state.View == view && state.EarsAboveHair == humanoid.EarsAboveHair && !state.HeldLayersDirty)
            {
                KeepTailAtEdge((uid, sprite), state, view);
                continue;
            }

            ApplyOrdering((uid, humanoid, sprite), state, view);
        }
    }

    /// <summary>
    ///     Orders a preview dummy for the direction its SpriteView is rendered with.
    /// </summary>
    public void ApplyDummyOrdering(EntityUid uid, Direction direction)
        => ApplyDummyOrdering(uid, GetView(direction));

    public void ApplyDummyOrdering(EntityUid uid, Angle rotation)
        => ApplyDummyOrdering(uid, GetView(rotation));

    private void OnPreviewDrawing(EntityUid uid, VisualBodyComponent component, ref ProfilePreviewSpriteDrawingEvent args)
    {
        if (args.Direction is { } direction)
            ApplyDummyOrdering(uid, direction);
        else
            ApplyDummyOrdering(uid, args.Rotation);
    }

    private void ApplyDummyOrdering(EntityUid uid, DirectionalView view)
    {
        if (!TryComp(uid, out VisualBodyComponent? humanoid) ||
            !TryComp(uid, out SpriteComponent? sprite))
        {
            return;
        }

        var state = GetState(uid);
        state.DummyView = view;
        if (state.View == view && state.EarsAboveHair == humanoid.EarsAboveHair && !state.MarkingsDirty && !state.HeldLayersDirty)
            return;

        ApplyOrdering((uid, humanoid, sprite), state, state.DummyView.Value);
    }

    private void OnHologramAppearanceCopied(Entity<VisualBodyComponent> source, ref HologramAppearanceCopiedEvent args)
    {
        if (!TryComp<SpriteComponent>(source.Owner, out var sprite))
            return;

        var tail = GetTailKeys((source.Owner, source.Comp, sprite));
        if (tail.Count > 0)
            InsertBlock(args.Copy, ExtractBlocks(args.Copy, tail)[0], 0);
    }

    private void Invalidate(EntityUid body)
    {
        if (!HasComp<VisualBodyComponent>(body))
            return;

        var state = GetState(body);
        state.View = null;
        state.MarkingsDirty = true;
    }

    private void OnMarkingsChanged(EntityUid uid, VisualBodyComponent component, ref VisualBodyMarkingsChangedEvent args)
        => Invalidate(uid);

    private void OnLayersChanged(EntityUid uid, VisualBodyComponent component, ref VisualBodyLayersChangedEvent args)
        => Invalidate(uid);

    private void OnBodyState(EntityUid uid, VisualBodyComponent component, ref AfterAutoHandleStateEvent args)
        => Invalidate(uid);

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<MarkingPrototype>())
            return;

        _markingKeys.Clear();
        foreach (var state in _states.Values)
        {
            state.View = null;
            state.MarkingsDirty = true;
        }
    }

    private List<List<Marking>> GetMarkingLists(EntityUid body)
    {
        var state = GetState(body);
        if (!state.MarkingsDirty)
            return state.MarkingLists;

        state.MarkingsDirty = false;
        state.MarkingLists.Clear();
        foreach (var organ in _body.GetOrgans(body))
        {
            if (TryComp<VisualOrganMarkingsComponent>(organ, out var markings))
                state.MarkingLists.AddRange(markings.Markings.Values);
        }
        return state.MarkingLists;
    }

    private void OnEquipmentVisualsUpdated(EquipmentVisualsUpdatedEvent args)
    {
        if (args.Slot != "neck" && args.Slot != "back" ||
            !TryComp(args.Equipee, out VisualBodyComponent? humanoid) ||
            !TryComp(args.Equipee, out SpriteComponent? sprite))
        {
            return;
        }

        Invalidate(args.Equipee);
    }

    private void OnHeldVisualsUpdated(HeldVisualsUpdatedEvent args)
    {
        if (_states.TryGetValue(args.User, out var state))
            state.HeldLayersDirty = true;
    }

    private void OnRemove(EntityUid uid, VisualBodyComponent component, ComponentRemove args)
    {
        _states.Remove(uid);
    }

    private LayeringState GetState(EntityUid uid)
    {
        if (!_states.TryGetValue(uid, out var state))
        {
            state = new LayeringState();
            _states[uid] = state;
        }

        return state;
    }

    private void ApplyOrdering(Entity<VisualBodyComponent, SpriteComponent> ent, LayeringState state, DirectionalView view)
    {
        var previous = state.View;
        state.View = view;
        if (!state.MarkingsDirty && state.EarsAboveHair == ent.Comp1.EarsAboveHair &&
            (previous == view || (previous is DirectionalView.East or DirectionalView.West &&
                view is DirectionalView.East or DirectionalView.West)))
        {
            ApplyHeldOrdering(ent, state, view);
            KeepTailAtEdge((ent.Owner, ent.Comp2), state, view);
            return;
        }

        state.EarsAboveHair = ent.Comp1.EarsAboveHair;
        var ears = TryGetIndex(ent, HumanoidVisualLayers.Hair, out _) ? GetEarKeys(ent) : new List<object>();
        var tail = GetTailKeys(ent);
        state.TailKeys = tail;
        state.TailEdgeKey = null;

        var cloakAnchor = GetCloakAnchor(ent);
        var cloak = cloakAnchor != null ? GetSlotKeys(ent, "neck", ears, tail) : new List<object>();
        var wings = GetWingKeys(ent, ears, tail, out var wingAnchor);

        var sprite = (ent.Owner, ent.Comp2);
        var blocks = ExtractBlocks(sprite, ears, tail, cloak, wings);
        var earLayers = blocks[0];
        var tailLayers = blocks[1];
        var cloakLayers = blocks[2];

        if (cloakLayers.Count > 0 && TryGetIndex(ent, cloakAnchor!, out var cloakAnchorIdx))
            InsertBlock(sprite, cloakLayers, cloakAnchorIdx + 1);

        // Ears sit right against the hair block: under it, or over it when the character opts in.
        if (earLayers.Count > 0)
            InsertBlock(sprite, earLayers, GetEarIndex(ent));

        if (blocks[3].Count > 0)
            InsertBlock(sprite, blocks[3], TryGetIndex(ent, wingAnchor, out var wingIndex) ? wingIndex : null);

        ApplyHeldOrdering(ent, state, view);
        if (tailLayers.Count > 0)
        {
            InsertBlock(sprite, tailLayers, GetTailIndex(ent, view));
            state.TailEdgeKey = view == DirectionalView.Back ? tailLayers[^1].Key : tailLayers[0].Key;
        }
    }

    private void ApplyHeldOrdering(Entity<VisualBodyComponent, SpriteComponent> ent, LayeringState state, DirectionalView view)
    {
        state.HeldLayersDirty = false;
        if (view is not (DirectionalView.East or DirectionalView.West) ||
            !TryComp<HandsComponent>(ent.Owner, out var hands) ||
            !_hands.TryGetHeldLayerKeys((ent.Owner, hands), HandLocation.Left, out var left) ||
            !_hands.TryGetHeldLayerKeys((ent.Owner, hands), HandLocation.Right, out var right))
            return;

        var near = view == DirectionalView.East ? right : left;
        var far = view == DirectionalView.East ? left : right;
        if (FirstHeldLayer(ent, near) is not { } firstNear)
            return;

        foreach (var key in far)
        {
            if (!TryGetIndex(ent, key, out var index) || index < firstNear)
                continue;

            // Move existing layer objects, including displacement layers. A turn is not an item visual update.
            var sprite = (ent.Owner, ent.Comp2);
            var layers = ExtractBlocks(sprite, new List<object>(far))[0];
            InsertBlock(sprite, layers, FirstHeldLayer(ent, near));
            return;
        }
    }

    private int? FirstHeldLayer(Entity<VisualBodyComponent, SpriteComponent> ent, IReadOnlyCollection<string> keys)
    {
        var first = int.MaxValue;
        foreach (var key in keys)
        {
            if (TryGetIndex(ent, key, out var index))
                first = Math.Min(first, index);
        }

        return first == int.MaxValue ? null : first;
    }

    private List<object> GetWingKeys(Entity<VisualBodyComponent, SpriteComponent> ent,
        List<object> ears, List<object> tail, out string anchor)
    {
        anchor = "back";
        if (!TryComp<HumanoidProfileComponent>(ent, out var profile))
            return new List<object>();

        var wingLayer = HumanoidVisualLayers.Wings;
        if (profile.Species == HarpySpecies)
        {
            // Harpy wings are stored as right-arm markings and sit over outerwear.
            wingLayer = HumanoidVisualLayers.RArm;
            anchor = "maskalt";
        }
        else if (profile.Species != "Moth")
        {
            return new List<object>();
        }

        if (!TryGetIndex(ent, anchor, out _))
            return new List<object>();

        // Harpy wings are right-arm markings; the arm itself keeps its normal order.
        var keys = profile.Species == HarpySpecies ? new List<object>() : new List<object> { wingLayer };
        AddMarkingLayerKeys(ent, wingLayer, keys);
        if (profile.Species == "Moth")
        {
            keys.Add(HumanoidVisualLayers.WingsOverlay);
            AddMarkingLayerKeys(ent, HumanoidVisualLayers.WingsOverlay, keys);
        }
        return FilterExisting(ent, keys, ears, tail);
    }

    private int GetEarIndex(Entity<VisualBodyComponent, SpriteComponent> ent)
    {
        var hair = new List<object> { HumanoidVisualLayers.Hair, HumanoidVisualLayers.HairSpecial };
        AddMarkingLayerKeys(ent, HumanoidVisualLayers.Hair, hair);
        AddMarkingLayerKeys(ent, HumanoidVisualLayers.HairSpecial, hair);
        var lowest = int.MaxValue;
        var highest = -1;
        foreach (var key in hair)
        {
            if (!TryGetIndex(ent, key, out var index))
                continue;

            lowest = Math.Min(lowest, index);
            highest = Math.Max(highest, index);
        }

        return ent.Comp1.EarsAboveHair ? highest + 1 : lowest == int.MaxValue ? 0 : lowest;
    }

    private int? GetTailIndex(Entity<VisualBodyComponent, SpriteComponent> ent, DirectionalView view)
    {
        switch (view)
        {
            // Facing the camera the tail points away from it, so it goes behind every layer.
            case DirectionalView.Front:
                return 0;
            case DirectionalView.East or DirectionalView.West when TryGetLowestLeg(ent, out var legIdx):
                return legIdx;
            case DirectionalView.East or DirectionalView.West:
                return TryGetIndex(ent, HumanoidVisualLayers.Wings, out var wings) ? wings : null;
            default:
                return null; // From behind, the tail is closest to the viewer.
        }
    }

    private void KeepTailAtEdge(Entity<SpriteComponent> sprite, LayeringState state, DirectionalView view)
    {
        if (view is not (DirectionalView.Front or DirectionalView.Back) || state.TailEdgeKey is not { } edge)
            return;

        var front = view == DirectionalView.Front;
        if (TryGetSpriteIndex(sprite, edge, out var index) && index == (front ? 0 : sprite.Comp.AllLayers.Count() - 1))
            return;

        // Layers can be added without a turn, for example by the combat indicator or a held item.
        var layers = ExtractBlocks(sprite, state.TailKeys)[0];
        InsertBlock(sprite, layers, front ? 0 : null);
        state.TailEdgeKey = layers.Count == 0 ? null : (front ? layers[0].Key : layers[^1].Key);
    }

    private bool TryGetIndex(Entity<VisualBodyComponent, SpriteComponent> ent, object key, out int index)
        => TryGetSpriteIndex((ent.Owner, ent.Comp2), key, out index);

    private bool TryGetSpriteIndex(Entity<SpriteComponent> sprite, object key, out int index)
    {
        index = 0;
        return key switch
        {
            Enum enumKey => _sprite.LayerMapTryGet(sprite.AsNullable(), enumKey, out index, false),
            string stringKey => _sprite.LayerMapTryGet(sprite.AsNullable(), stringKey, out index, false),
            _ => false,
        };
    }

    private void SetIndex(Entity<SpriteComponent> sprite, object key, int index)
    {
        switch (key)
        {
            case Enum enumKey:
                _sprite.LayerMapSet(sprite.AsNullable(), enumKey, index);
                break;
            case string stringKey:
                _sprite.LayerMapSet(sprite.AsNullable(), stringKey, index);
                break;
        }
    }

    private List<object> GetEarKeys(Entity<VisualBodyComponent, SpriteComponent> ent)
    {
        var keys = new List<object>();
        foreach (var markingList in GetMarkingLists(ent.Owner))
        {
            foreach (var marking in markingList)
            {
                if (!_markingManager.TryGetMarking(marking, out var prototype) || !prototype.UnderHair ||
                    prototype.BodyPart is not (HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.HeadSide))
                    continue;

                foreach (var sprite in prototype.Sprites)
                {
                    if (sprite is SpriteSpecifier.Rsi rsi)
                        keys.Add(GetMarkingKey(marking.MarkingId, rsi.RsiState));
                }
            }
        }

        return FilterExisting(ent, keys, null, null);
    }

    // Existing multi-layer moth wings remain owned by Trauma's child markings.
    private List<object> GetTailKeys(Entity<VisualBodyComponent, SpriteComponent> ent)
    {
        // Trauma's split Wings/WingsBehind already own moth layering. Move only the tail and its overlays.
        var keys = new List<object> { HumanoidVisualLayers.Tail, HumanoidVisualLayers.TailOverlay };
        AddMarkingLayerKeys(ent, HumanoidVisualLayers.Tail, keys);
        AddMarkingLayerKeys(ent, HumanoidVisualLayers.TailOverlay, keys);
        return FilterExisting(ent, keys, null, null);
    }

    private List<object> GetSlotKeys(
        Entity<VisualBodyComponent, SpriteComponent> ent,
        string slot,
        List<object> ears,
        List<object> tail)
    {
        var keys = new List<object>();
        if (TryComp(ent.Owner, out InventorySlotsComponent? slots) &&
            slots.VisualLayerKeys.TryGetValue(slot, out var slotKeys))
        {
            keys.AddRange(slotKeys);
        }

        return FilterExisting(ent, keys, ears, tail);
    }

    private List<object> FilterExisting(
        Entity<VisualBodyComponent, SpriteComponent> ent,
        List<object> keys,
        List<object>? taken,
        List<object>? takenToo)
    {
        var result = new List<object>(keys.Count);
        var withDisplacements = new List<object>(keys);
        foreach (var key in keys)
        {
            if (DisplacementMapSystem.BuildDisplacementLayerKey(key) is { } displacement)
                withDisplacements.Add(displacement);
        }

        foreach (var key in withDisplacements)
        {
            if (!result.Contains(key) &&
                taken?.Contains(key) != true &&
                takenToo?.Contains(key) != true &&
                TryGetIndex(ent, key, out _))
            {
                result.Add(key);
            }
        }

        return result;
    }

    // Current VisualBody/child markings already resolve a sprite's effective body layer.
    private void AddMarkingLayerKeys(
        Entity<VisualBodyComponent, SpriteComponent> ent,
        HumanoidVisualLayers layer,
        List<object> keys)
    {
        foreach (var markingList in GetMarkingLists(ent.Owner))
        {
            foreach (var marking in markingList)
            {
                if (!_markingManager.TryGetMarking(marking, out var prototype))
                    continue;

                foreach (var sprite in prototype.Sprites)
                {
                    if (sprite is not SpriteSpecifier.Rsi rsi)
                        continue;

                    var spriteLayer = prototype.BodyPart;

                    if (spriteLayer == layer)
                        keys.Add(GetMarkingKey(marking.MarkingId, rsi.RsiState));
                }
            }
        }
    }

    private string GetMarkingKey(string markingId, string rsiState)
    {
        if (_markingKeys.TryGetValue((markingId, rsiState), out var key))
            return key;

        key = $"{markingId}-{rsiState}";
        _markingKeys[(markingId, rsiState)] = key;
        return key;
    }

    // Above the "neck" slot, or above the worn bag for species that draw the back slot over the neck slot.
    private object? GetCloakAnchor(Entity<VisualBodyComponent, SpriteComponent> ent)
    {
        if (!TryGetIndex(ent, "neck", out var anchorIdx))
            return null;

        object anchor = "neck";
        if (TryComp(ent.Owner, out InventorySlotsComponent? slots) &&
            slots.VisualLayerKeys.TryGetValue("back", out var backKeys))
        {
            foreach (var key in backKeys)
            {
                if (!TryGetIndex(ent, key, out var index) || index <= anchorIdx)
                    continue;

                anchor = key;
                anchorIdx = index;
            }
        }

        return anchor;
    }

    private bool TryGetLowestLeg(Entity<VisualBodyComponent, SpriteComponent> ent, out int lowest)
    {
        lowest = int.MaxValue;
        foreach (var leg in LegLayers)
        {
            if (TryGetIndex(ent, leg, out var index))
                lowest = Math.Min(lowest, index);
        }

        return lowest != int.MaxValue;
    }

    // Keys that share one layer stay together, so none of them is lost from the layer map.
    private List<(object Key, Layer Layer)>[] ExtractBlocks(
        Entity<SpriteComponent> sprite,
        params List<object>[] blocks)
    {
        var entries = new List<(int Block, object Key, int Index)>();
        for (var i = 0; i < blocks.Length; i++)
        {
            foreach (var key in blocks[i])
            {
                if (TryGetSpriteIndex(sprite, key, out var index))
                    entries.Add((i, key, index));
            }
        }

        // Top-most first, so every removal leaves the indices still to remove untouched.
        entries.Sort((a, b) => b.Index.CompareTo(a.Index));

        var result = new List<(object Key, Layer Layer)>[blocks.Length];
        for (var i = 0; i < blocks.Length; i++)
        {
            result[i] = new List<(object Key, Layer Layer)>();
        }

        Layer? previous = null;
        var previousIndex = -1;
        var previousBlock = -1;
        foreach (var (block, key, index) in entries)
        {
            if (index != previousIndex)
            {
                _sprite.RemoveLayer(sprite.AsNullable(), index, out previous, false);
                previousIndex = index;
                previousBlock = block;
            }

            if (previous != null)
                result[previousBlock].Add((key, previous));
        }

        foreach (var block in result)
        {
            block.Reverse();
        }

        return result;
    }

    // A null target appends the block on top of the sprite.
    private void InsertBlock(
        Entity<SpriteComponent> sprite,
        List<(object Key, Layer Layer)> block,
        int? target)
    {
        Layer? previous = null;
        var index = -1;
        foreach (var (key, layer) in block)
        {
            if (layer != previous)
            {
                index = _sprite.AddLayer(sprite.AsNullable(), layer, target);
                if (target != null)
                    target = index + 1;

                previous = layer;
            }

            SetIndex(sprite, key, index);
        }
    }

    // Use the same four-direction rounding as the sprite renderer.
    private static DirectionalView GetView(Angle angle)
    {
        return Layer.GetDirection(RsiDirectionType.Dir4, angle.Reduced().FlipPositive()) switch
        {
            RsiDirection.East => DirectionalView.East,
            RsiDirection.West => DirectionalView.West,
            RsiDirection.North => DirectionalView.Back,
            _ => DirectionalView.Front,
        };
    }

    // 4-directional RSIs round diagonals to north or south, see DirExt.Convert.
    private static DirectionalView GetView(Direction direction)
    {
        return direction switch
        {
            Direction.South or Direction.SouthEast or Direction.SouthWest => DirectionalView.Front,
            Direction.North or Direction.NorthEast or Direction.NorthWest => DirectionalView.Back,
            Direction.East => DirectionalView.East,
            Direction.West => DirectionalView.West,
            _ => DirectionalView.Front,
        };
    }
}
