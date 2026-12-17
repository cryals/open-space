using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs.Components;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Flight;

[Serializable, NetSerializable]
public enum MiliraWingPose : byte
{
    Folded,
    Opening,
    Open,
    Flying,
}

[Serializable, NetSerializable]
public enum MiliraLanding : byte
{
    None,
    Voluntary,
    Exhausted,
}

public sealed partial class ToggleMiliraWingsEvent : InstantActionEvent { }

[Serializable, NetSerializable]
public sealed partial class MiliraWingOpeningDoAfterEvent : SimpleDoAfterEvent { }

public abstract partial class SharedFlightSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    [SubscribeLocalEvent]
    private void OnMiliraShoved(Entity<FlightComponent> ent, ref DisarmedEvent args)
    {
        if (_net.IsServer && ent.Comp.MiliraWingOpening is { } opening)
            _doAfter.Cancel(opening);
    }

    [SubscribeLocalEvent]
    private void OnMiliraCuffed(Entity<FlightComponent> ent, ref CuffedStateChangeEvent args)
    {
        if (!_net.IsServer ||
            ent.Comp.ToggleMiliraWingsAction == null ||
            !TryComp<CuffableComponent>(ent, out var cuffs) ||
            cuffs.CanStillInteract)
            return;

        InterruptFlight(ent, ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnMiliraContained(Entity<FlightComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (_net.IsServer && ent.Comp.ToggleMiliraWingsAction != null)
            InterruptFlight(ent, ent.Comp, gracefulStop: true);
    }

    [SubscribeLocalEvent]
    private void OnToggleMiliraWings(EntityUid uid, FlightComponent component, ToggleMiliraWingsEvent args)
    {
        if (!_net.IsServer || args.Handled || component.ToggleMiliraWingsAction == null || component.On ||
            !CanUseMiliraWings(uid))
            return;

        if (component.MiliraWingOpening is { } opening)
        {
            _doAfter.Cancel(opening);
            args.Handled = true;
            return;
        }

        if (component.MiliraWingPose == MiliraWingPose.Open)
        {
            SetMiliraWingsHeldOpen(component, false);
            SetMiliraWingPose(uid, component, MiliraWingPose.Folded);
            args.Handled = true;
            return;
        }

        args.Handled = TryStartMiliraWingOpening(uid, component, holdOpen: true);
    }

    private bool TryToggleMiliraFlight(EntityUid uid, FlightComponent component)
    {
        if (component.On)
        {
            if (component.HoldMiliraWingsOpen)
                component.MiliraNextTakeoff = _timing.CurTime + TimeSpan.FromSeconds(0.75);
            component.MiliraLanding = MiliraLanding.Voluntary;
            ToggleActive(uid, false, component);
            return true;
        }

        if (_timing.CurTime < component.MiliraNextTakeoff || !CanUseMiliraWings(uid) || !CanMiliraTakeOff(uid))
            return false;

        if (component.MiliraWingOpening != null)
        {
            // Keep the original deadline instead of starting a second action.
            component.MiliraTakeoffQueued = true;
            return true;
        }

        if (component.MiliraWingPose == MiliraWingPose.Open)
        {
            ToggleActive(uid, true, component);
            return true;
        }

        return TryStartMiliraWingOpening(uid, component, holdOpen: false);
    }

    private bool CanUseMiliraWings(EntityUid uid) =>
        !_containers.IsEntityInContainer(uid) && CanFly(uid) && _actionBlocker.CanInteract(uid, null);

    private bool CanMiliraTakeOff(EntityUid uid)
    {
        var gravityOverride = new IsWeightlessEvent();
        RaiseLocalEvent(uid, ref gravityOverride);
        return !gravityOverride.Handled || gravityOverride.IsWeightless;
    }

    private void InterruptFlight(EntityUid uid, FlightComponent component, bool gracefulStop = false)
    {
        if (component.ToggleMiliraWingsAction != null)
        {
            if (!_net.IsServer)
                return;

            _doAfter.Cancel(component.MiliraWingOpening);
            SetMiliraWingsHeldOpen(component, false);
            SetMiliraWingPose(uid, component, MiliraWingPose.Folded);
        }

        ToggleActive(uid, false, component, gracefulStop);
    }

    private bool TryStartMiliraWingOpening(EntityUid uid, FlightComponent component, bool holdOpen)
    {
        var opening = new DoAfterArgs(
            EntityManager,
            uid,
            TimeSpan.FromSeconds(component.ActivationDelay),
            new MiliraWingOpeningDoAfterEvent(),
            uid)
        {
            BreakOnDamage = true,
            DamageThreshold = 0,
        };
        // Instant do-afters raise completion before TryStartDoAfter returns.
        component.ActivationPending = true;
        component.MiliraTakeoffQueued = !holdOpen;
        SetMiliraWingsHeldOpen(component, holdOpen);
        if (!_doAfter.TryStartDoAfter(opening, out component.MiliraWingOpening))
        {
            component.MiliraWingOpening = null;
            component.ActivationPending = false;
            component.MiliraTakeoffQueued = false;
            SetMiliraWingsHeldOpen(component, false);
            return false;
        }

        if (component.MiliraWingOpening != null)
        {
            component.MiliraWingOpeningStarted = _timing.CurTime;
            SetMiliraWingPose(uid, component, MiliraWingPose.Opening);
        }
        return true;
    }

    [SubscribeLocalEvent]
    private void OnMiliraWingOpeningComplete(EntityUid uid, FlightComponent component, ref MiliraWingOpeningDoAfterEvent args)
    {
        if (!_net.IsServer || component.MiliraWingOpening != args.DoAfter.Id)
            return;

        var takeoff = component.MiliraTakeoffQueued;
        component.MiliraWingOpening = null;
        component.ActivationPending = false;
        component.MiliraTakeoffQueued = false;
        var canUseWings = !args.Cancelled && CanUseMiliraWings(uid);
        if (canUseWings && takeoff && CanMiliraTakeOff(uid))
        {
            ToggleActive(uid, true, component);
            return;
        }

        var stayOpen = canUseWings && component.HoldMiliraWingsOpen;
        SetMiliraWingsHeldOpen(component, stayOpen);
        SetMiliraWingPose(uid, component, stayOpen ? MiliraWingPose.Open : MiliraWingPose.Folded);
    }

    private void SetMiliraWingsHeldOpen(FlightComponent component, bool open)
    {
        component.HoldMiliraWingsOpen = open;
        _actionsSystem.SetToggled(component.ToggleMiliraWingsActionEntity, open);
    }

    private void SetMiliraWingPose(EntityUid uid, FlightComponent component, MiliraWingPose pose)
    {
        if (component.MiliraWingPose == pose)
            return;

        var wasFolded = component.MiliraWingPose == MiliraWingPose.Folded;
        component.MiliraWingPose = pose;
        if (component.OpenWingsEffect is { } effect && wasFolded != (pose == MiliraWingPose.Folded))
        {
            if (pose == MiliraWingPose.Folded)
                _statusEffects.TryRemoveStatusEffect(uid, effect);
            else
                _statusEffects.TrySetStatusEffectDuration(uid, effect);
        }
        Dirty(uid, component);
    }

    private void ShutdownMiliraWings(EntityUid uid, FlightComponent component)
    {
        var opening = component.MiliraWingOpening;
        component.MiliraWingOpening = null;
        component.MiliraTakeoffQueued = false;
        component.HoldMiliraWingsOpen = false;
        _actionsSystem.RemoveAction(uid, component.ToggleMiliraWingsActionEntity);
        if (TerminatingOrDeleted(uid))
            return;

        _doAfter.Cancel(opening);
        SetMiliraWingPose(uid, component, MiliraWingPose.Folded);
    }
}
