using Content.Client.Body;
using Content.Shared.Body;

namespace Content.Arcane.Client.Humanoid;

/// <summary>
/// A pair of IPC pipes shares a colour and a torso marking. Show only the sides
/// with an attached limb, without taking any of the limb's panel slots.
/// </summary>
public sealed partial class IpcPipeVisualsSystem : EntitySystem
{
    private const string ArmState = "car_pipes_hands";
    private const string LegState = "car_pipes_legs";

    [Dependency] private BodySystem _body = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, VisualBodyLayersChangedEvent>(OnLayersChanged);
    }

    private void OnLayersChanged(Entity<BodyComponent> ent, ref VisualBodyLayersChangedEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (_sprite.TryGetLayer((ent.Owner, sprite), "IPCCarPipesHands-" + ArmState, out var arms, false))
            UpdatePair(ent, arms, "ArmLeft", "ArmRight", ArmState);

        if (_sprite.TryGetLayer((ent.Owner, sprite), "IPCCarPipesLegs-" + LegState, out var legs, false))
            UpdatePair(ent, legs, "LegLeft", "LegRight", LegState);
    }

    private void UpdatePair(
        EntityUid body,
        SpriteComponent.Layer layer,
        ProtoId<OrganCategoryPrototype> left,
        ProtoId<OrganCategoryPrototype> right,
        string state)
    {
        var hasLeft = _body.GetOrgan(body, left) != null;
        var hasRight = _body.GetOrgan(body, right) != null;
        _sprite.LayerSetRsiState(layer, (hasLeft, hasRight) switch
        {
            (true, true) => state,
            (true, false) => state + "_left",
            (false, true) => state + "_right",
            _ => RSI.StateId.Invalid,
        });
    }
}
