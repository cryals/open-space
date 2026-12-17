using System;
using Content.Arcane.Shared.Flight;
using Content.Client.Body;
using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Flight;

/// <summary>
/// Animates the two Milira marking layers created when the body opens or folds its wings.
/// </summary>
public sealed partial class MiliraWingAnimationSystem : EntitySystem
{
    private const string Idle = "milira_wings_idle";
    private const string Lift = "milira_wings_lift";
    private const string Land = "milira_wings_land";
    private const string Fall = "milira_wings_fall";
    private const string Fold = "milira_wings_fold";
    private const string Unfold = "milira_wings_unfold";
    private const string MainState = "milira_wings";
    private const string BehindState = "milira_wings_behind";

    private static readonly ResPath OpenRsi = new("/Textures/_Arcane/Mobs/Species/Milira/wings_open.rsi");
    private static readonly ResPath FoldedRsi = new("/Textures/_Arcane/Mobs/Species/Milira/wings.rsi");

    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FlightComponent, VisualBodyLayersChangedEvent>(OnLayersChanged);
        SubscribeLocalEvent<HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
        SubscribeLocalEvent<EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<MiliraWingAnimationComponent, OrganRemovedFromEvent>(OnOrganRemoved);
    }

    private void OnLayersChanged(Entity<FlightComponent> ent, ref VisualBodyLayersChangedEvent args) =>
        SyncWingVisuals(ent);

    internal void SyncWingVisuals(Entity<FlightComponent> ent)
    {
        if (ent.Comp.ToggleMiliraWingsAction == null ||
            TerminatingOrDeleted(ent) ||
            !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        Entity<SpriteComponent?> target = (ent.Owner, sprite);
        var open = ent.Comp.MiliraWingPose != MiliraWingPose.Folded;
        if (!TryGetWingLayers(target, open, out var main, out var behind))
            return; // The visual organ and flight state may arrive in either order.

        main = BringForegroundForward(target, MainLayer(open), main);
        _sprite.LayerMapTryGet(target, BehindLayer(open), out behind, false);

        var next = ent.Comp.MiliraWingPose;
        if (!TryComp<MiliraWingAnimationComponent>(ent, out var pose))
        {
            // Entering view mid-flight must not replay takeoff or an old landing.
            pose = EnsureComp<MiliraWingAnimationComponent>(ent);
            pose.Pose = next;
        }
        else if (pose.Pose != next)
        {
            BeginTransition(ent.Comp, pose);
        }

        ApplyPose(ent.Comp, pose, target, main, behind);
    }

    private void BeginTransition(FlightComponent flight, MiliraWingAnimationComponent pose)
    {
        var previous = pose.Pose;
        pose.Pose = flight.MiliraWingPose;
        var openingTime = pose.Elapsed;
        pose.Elapsed = 0f;
        pose.Transition = (previous, pose.Pose) switch
        {
            (_, MiliraWingPose.Flying) => Lift,
            (MiliraWingPose.Flying, _) when flight.MiliraLanding == MiliraLanding.Exhausted => Fall,
            (MiliraWingPose.Flying, _) when flight.MiliraLanding == MiliraLanding.Voluntary => Land,
            (MiliraWingPose.Opening, MiliraWingPose.Folded) => Unfold,
            (_, MiliraWingPose.Folded) => Fold,
            _ => null,
        };

        if (pose.Transition == Unfold)
        {
            // Cancelled opening retraces only the frames that were actually shown.
            pose.Elapsed = openingTime;
        }
        else if (pose.Transition is Land or Fall)
        {
            // The first eight frames follow the flight stroke towards the top (land)
            // or bottom (fall). Enter at the current wing height, even on the return stroke.
            var sheet = _resources.GetResource<RSIResource>(OpenRsi).RSI;
            var cycle = sheet[MainState].DelayCount;
            var depth = Math.Min(pose.FlightFrame, cycle - pose.FlightFrame);
            var skip = pose.Transition == Land ? cycle / 2 - depth : depth;
            var transition = sheet[pose.Transition];
            for (var i = 0; i < skip; i++)
                pose.Elapsed += transition.GetDelay(i);
            pose.Elapsed += 0.001f;
        }

        pose.FlightFrame = 0;
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<MiliraWingAnimationComponent, FlightComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var pose, out var flight, out var sprite))
        {
            if (pose.Pose != flight.MiliraWingPose)
                continue;

            Entity<SpriteComponent?> target = (uid, sprite);
            if (pose.Transition == null && pose.Pose != MiliraWingPose.Opening)
            {
                if (pose.Pose == MiliraWingPose.Flying &&
                    _sprite.LayerMapTryGet(target, MainLayer(true), out var index, false))
                    pose.FlightFrame = sprite.LayerData[index].AnimationFrame;
                continue;
            }

            if (!TryGetWingLayers(target, pose.Open, out var main, out var behind))
                continue;

            if (pose.Transition == Unfold)
                pose.Elapsed -= frameTime;
            else if (pose.Transition != null)
                pose.Elapsed += frameTime;

            ApplyPose(flight, pose, target, main, behind);
        }
    }

    private void ApplyPose(FlightComponent flight, MiliraWingAnimationComponent pose,
        Entity<SpriteComponent?> target, int main, int behind)
    {
        var sheet = _resources.GetResource<RSIResource>(OpenRsi).RSI;
        while (pose.Transition is { } transition)
        {
            var length = sheet[transition].AnimationLength;
            if (pose.Elapsed >= 0f && pose.Elapsed < length)
            {
                SetPair(target, main, behind, sheet, transition, pose.Elapsed);
                return;
            }

            pose.Elapsed = Math.Max(0f, pose.Elapsed - length);
            pose.Transition = transition == Land && !pose.Open ? Fold : null;
        }

        switch (pose.Pose)
        {
            case MiliraWingPose.Opening:
                var progress = flight.ActivationDelay > 0f
                    ? (float) ((_timing.CurTime - flight.MiliraWingOpeningStarted).TotalSeconds / flight.ActivationDelay)
                    : 1f;
                var duration = sheet[Unfold].AnimationLength;
                pose.Elapsed = Math.Clamp(progress * duration, 0f, duration - 0.001f);
                SetPair(target, main, behind, sheet, Unfold, pose.Elapsed);
                break;
            case MiliraWingPose.Open:
                SetPair(target, main, behind, sheet, Idle);
                break;
            case MiliraWingPose.Flying:
                SetPair(target, main, behind, sheet, MainState);
                break;
            case MiliraWingPose.Folded:
                SetPair(target, main, behind, _resources.GetResource<RSIResource>(FoldedRsi).RSI, MainState);
                break;
        }
    }

    private void SetPair(Entity<SpriteComponent?> target, int main, int behind, RSI sheet, string state, float? time = null)
    {
        SetLayerState(target, main, sheet, state, time == null);
        var rearState = state switch
        {
            Unfold => Unfold + "_behind",
            Lift => Lift + "_behind",
            Land => Land + "_behind",
            Fall => Fall + "_behind",
            Fold => Fold + "_behind",
            Idle => Idle + "_behind",
            _ => BehindState,
        };
        SetLayerState(target, behind, sheet, rearState, time == null);
        if (time is not { } elapsed)
            return;

        _sprite.LayerSetAnimationTime(target, main, elapsed);
        _sprite.LayerSetAnimationTime(target, behind, elapsed);
    }

    private void SetLayerState(Entity<SpriteComponent?> target, int index, RSI sheet, RSI.StateId state, bool autoAnimate)
    {
        var layer = target.Comp!.LayerData[index];
        if (layer.ActualRsi != sheet || layer.State != state)
            _sprite.LayerSetRsi(target, index, sheet, state);
        _sprite.LayerSetAutoAnimated(target, index, autoAnimate);
    }

    private void OnHeldVisualsUpdated(HeldVisualsUpdatedEvent args)
    {
        if (args.RevealedLayers.Count > 0)
            UpdateForegroundOrder(args.User);
    }

    private void OnEquipmentVisualsUpdated(EquipmentVisualsUpdatedEvent args)
    {
        if (args.RevealedLayers.Count > 0)
            UpdateForegroundOrder(args.Equipee);
    }

    private void UpdateForegroundOrder(EntityUid uid)
    {
        if (!TryComp<MiliraWingAnimationComponent>(uid, out var pose) ||
            !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        Entity<SpriteComponent?> target = (uid, sprite);
        var key = MainLayer(pose.Open);
        if (_sprite.LayerMapTryGet(target, key, out var index, false))
            BringForegroundForward(target, key, index);
    }

    private int BringForegroundForward(Entity<SpriteComponent?> target, string key, int index)
    {
        var top = target.Comp!.LayerData.Count - 1;
        const string goldHalo = "MiliraHalo-nimbus_base";
        const string coloredHalo = "MiliraHaloColor-nimbus_color";
        var haloKey = _sprite.LayerMapTryGet(target, goldHalo, out var halo, false) ? goldHalo :
            _sprite.LayerMapTryGet(target, coloredHalo, out halo, false) ? coloredHalo : null;
        if (haloKey == null && index == top || haloKey != null && halo == top && index == top - 1)
            return index;

        if (!_sprite.RemoveLayer(target, index, out var layer))
            return index;

        index = _sprite.AddLayer(target, layer);
        _sprite.LayerMapSet(target, key, index);
        if (haloKey != null && _sprite.RemoveLayer(target, haloKey, out var haloLayer, false))
        {
            _sprite.LayerMapSet(target, haloKey, _sprite.AddLayer(target, haloLayer));
            index--;
        }
        return index;
    }

    private void OnOrganRemoved(Entity<MiliraWingAnimationComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (args.Organ.Comp.Category?.Id != "Wings")
            return;

        RemComp<MiliraWingAnimationComponent>(ent);
    }

    // VisualBodySystem maps marking layers as "<marking ID>-<RSI state>".
    private static string MainLayer(bool open) => open ? "MiliraWingsOpen-" + MainState : "MiliraWings-" + MainState;

    private static string BehindLayer(bool open) =>
        open ? "MiliraWingsOpenBehind-" + BehindState : "MiliraWingsBehind-" + BehindState;

    private bool TryGetWingLayers(Entity<SpriteComponent?> target, bool open, out int main, out int behind)
    {
        var hasMain = _sprite.LayerMapTryGet(target, MainLayer(open), out main, false);
        var hasBehind = _sprite.LayerMapTryGet(target, BehindLayer(open), out behind, false);
        return hasMain && hasBehind;
    }
}
