// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Medical.Common.Body;
using Content.Medical.Common.Surgery;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Medical.Shared.Surgery.Steps;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Buckle.Components;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Mobs.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Standing;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Medical.Shared.Surgery;

public sealed partial class SurgerySystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RotateToFaceSystem _rotateToFace = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TraumaSystem _trauma = default!;
    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;

    private CompName _surgeryName;

    /// <summary>
    /// Cache of all surgery prototypes' singleton entities.
    /// Cleared after a prototype reload.
    /// </summary>
    private readonly Dictionary<EntProtoId, EntityUid> _surgeries = new();

    private readonly List<EntProtoId> _allSurgeries = new();

    /// <summary>
    /// Every surgery entity prototype id.
    /// Kept in sync with prototype reloads.
    /// </summary>
    public IReadOnlyList<EntProtoId> AllSurgeries => _allSurgeries;

    public override void Initialize()
    {
        base.Initialize();

        _surgeryName = Factory.CompName<SurgeryComponent>();

        SubscribeLocalEvent<HandsComponent, SurgerySanitizationEvent>(_hands.RefRelayEvent);
        SubscribeLocalEvent<HandsComponent, SurgeryIgnorePreviousStepsEvent>(_hands.RefRelayEvent);

        InitializeSteps();
        InitializeStart();

        LoadPrototypes();
    }

    [SubscribeLocalEvent]
    private void OnHeldSanitization(Entity<SanitizedComponent> ent, ref HeldRelayedEvent<SurgerySanitizationEvent> args)
    {
        if (ent.Comp.WorksInHands)
            args.Args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnSanitization(Entity<SanitizedComponent> ent, ref SurgerySanitizationEvent args)
    {
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _surgeries.Clear();
    }

    [SubscribeLocalEvent]
    private void OnBodyMapInit(Entity<BodyComponent> ent, ref MapInitEvent args)
    {
        EnsureComp<SurgeryTargetComponent>(ent);
        // raise the event for organ-less bodies...
        if (!HasComp<InitialBodyComponent>(ent))
        {
            var ev = new BodyInitEvent();
            RaiseLocalEvent(ent, ref ev);
        }
    }

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<SurgeryTargetComponent> ent, ref MapInitEvent args)
    {
        var data = new InterfaceData("ArcaneSurgeryBui"); // Arcane-Edit: SurgeryBui > ArcaneSurgeryBui
        _ui.SetUi(ent.Owner, SurgeryUIKey.Key, data);
    }

    [SubscribeLocalEvent]
    private void OnBeforeTargetDoAfter(Entity<SurgeryTargetComponent> ent,
        ref DoAfterAttemptEvent<SurgeryDoAfterEvent> args)
    {
        if (_net.IsClient
            || !args.Event.Repeat) // We only wanna do this laggy shit on repeatables. One-time stuff idc.
            return;

        if (args.Event.Target is not { } target
            || !IsSurgeryValid(ent, target, args.Event.Surgery, args.Event.Step, args.Event.User, out var surgery, out var part, out var _)
            || IsStepComplete(ent, part, args.Event.Step, surgery))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnTargetDoAfter(Entity<SurgeryTargetComponent> ent, ref SurgeryDoAfterEvent args)
    {
        if (args.Cancelled || args.RequireAttachedPart && args.Target is { } attached && _body.GetBody(attached) != ent.Owner) // Arcane-Edit: a detached or transferred part interrupts the step
        {
            var failEv = new SurgeryStepFailedEvent(args.User, ent, args.Surgery, args.Step);
            RaiseLocalEvent(args.User, ref failEv);
            return;
        }

        var tool = _hands.GetActiveItemOrSelf(args.User);
        if (args.Handled
            || args.Target is not { } target
            || !IsSurgeryValid(ent, target, args.Surgery, args.Step, args.User, out var surgery, out var part, out var step)
            || !PreviousStepsComplete(ent, part, surgery, args.Step, args.User)) // Arcane-Edit: Tool readiness is checked separately below.
        {
            Log.Warning($"{ToPrettyString(args.User)} tried to start invalid surgery.");
            return;
        }

        // Arcane-Start: Switching off or losing a usable tool during a step is an ordinary interruption.
        if (!CanPerformStep(args.User, ent, part, step, tool, false))
            return;
        // A botched step does not apply its normal effects
        var outcome = new SurgeryStepOutcomeEvent(args.User, ent, part, args.FailureChance, args.Penalty);
        RaiseLocalEvent(step, ref outcome);
        if (outcome.Botched)
        {
            var botched = new SurgeryStepBotchedEvent(args.User, ent, part);
            RaiseLocalEvent(step, ref botched);
            args.Repeat = HasComp<SurgeryRepeatableStepComponent>(step);
            RefreshRepeatRisk(ent, part, step, tool, ref args);
            if (!args.Repeat)
            {
                var failEv = new SurgeryStepFailedEvent(args.User, ent, args.Surgery, args.Step);
                RaiseLocalEvent(args.User, ref failEv);
            }
            return;
        }
        // Arcane-End
        var complete = IsStepComplete(ent, part, args.Step, surgery);
        var ev = new SurgeryStepEvent(args.User, ent, part, tool, surgery, step, complete);
        RaiseLocalEvent(step, ref ev);
        // Arcane-Start: Effects may complete the final step, including removing a cavity item.
        ev.Complete |= IsStepComplete(ent, part, args.Step, surgery);
        args.Repeat = HasComp<SurgeryRepeatableStepComponent>(step) && !ev.Complete;
        RefreshRepeatRisk(ent, part, step, tool, ref args);
        // Arcane-End
        RaiseLocalEvent(args.User, ref ev);

        // consume the tool if it's something like using LV cable as stitches
        if (args.ToolUsed)
        {
            if (_stackQuery.TryComp(tool, out var stack))
                _stack.TryUse((tool, stack), 1);
            else
                QueueDel(tool);
        }
    }

    // Arcane-Start: A repeated cycle uses current conditions while keeping its original do-after duration.
    private void RefreshRepeatRisk(EntityUid body, EntityUid part, EntityUid step, EntityUid tool,
        ref SurgeryDoAfterEvent args)
    {
        if (!args.Repeat || !CanPerformStep(args.User, body, part, step, tool, false, out _, out _, out var data))
            return;
        var speed = data?.Speed ?? 0.5f;
        var duration = GetSurgeryDuration(step, args.User, body, speed);
        var ideal = (_stepQuery.CompOrNull(step)?.Duration ?? duration) / (data == null ? speed : 1f);
        var timing = new SurgeryStepTimingEvent(args.User, body, part, ideal, duration);
        RaiseLocalEvent(step, ref timing);
        args.FailureChance = timing.FailureChance;
        args.Penalty = timing.Penalty;
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnCloseIncisionValid(Entity<SurgeryCloseIncisionConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (!HasComp<IncisionOpenComponent>(args.Part) ||
            !HasComp<BleedersClampedComponent>(args.Part) ||
            !HasComp<SkinRetractedComponent>(args.Part) ||
            !HasComp<OrganReattachedComponent>(args.Part) ||
            !HasComp<InternalBleedersClampedComponent>(args.Part))
        {
            args.Cancelled = true;
        }
    }

    [SubscribeLocalEvent]
    private void OnWoundedValid(Entity<SurgeryWoundedConditionComponent> ent, ref SurgeryValidEvent args)
    {
        // Arcane-Edit-Start
        var wounded = _wounds.GetWoundableSeverityPoint(args.Part, ent.Comp.DamageGroup, healable: true) > 0;
        foreach (var group in ent.Comp.AdditionalGroups)
            wounded |= _wounds.GetWoundableSeverityPoint(args.Part, group, healable: true) > 0;
        // Arcane-Edit-End
        args.HasHealableWounds = wounded; // Arcane
        if (!wounded)
        {
            args.Cancelled = true;
            // Arcane-Edit-Start
            args.Reason = Loc.GetString(args.User == args.Body
                ? "surgery-condition-no-treatable-wounds-self" : "surgery-condition-no-treatable-wounds-target");
            // Arcane-Edit-End
        }
    }

    [SubscribeLocalEvent]
    private void OnBodyComponentConditionValid(Entity<SurgeryBodyComponentConditionComponent> ent, ref SurgeryValidEvent args)
    {
        args.Cancelled |= !_whitelist.CheckBoth(args.Body, blacklist: ent.Comp.Blacklist, whitelist: ent.Comp.Whitelist);
    }

    [SubscribeLocalEvent]
    private void OnPartComponentConditionValid(Entity<SurgeryPartComponentConditionComponent> ent, ref SurgeryValidEvent args)
    {
        var present = true;
        foreach (var reg in ent.Comp.Components.Values)
        {
            var compType = reg.Component.GetType();
            if (!HasComp(args.Part, compType))
                present = false;
        }

        args.Cancelled |= present == ent.Comp.Inverse;
    }

    // This is literally a duplicate of the checks in OnToolCheck for SurgeryStepComponent.AddOrganOnAdd
    [SubscribeLocalEvent]
    private void OnOrganOnAddConditionValid(Entity<SurgeryOrganOnAddConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (_body.GetBody(args.Part) != args.Body)
        {
            args.Cancelled = true;
            return;
        }

        var organs = _part.GetPartOrgans(args.Part);

        var allOnAddFound = true;
        var zeroOnAddFound = true;

        foreach (var (category, components) in ent.Comp.Components)
        {
            if (!organs.TryGetValue(category, out var organ) ||
                !TryComp<OrganComponentsComponent>(organ, out var comps))
                continue;

            foreach (var key in components.Keys)
            {
                if (!comps.AddedKeys.Contains(key))
                    allOnAddFound = false;
                else
                    zeroOnAddFound = false;
            }
        }

        args.Cancelled |= ent.Comp.Inverse ? allOnAddFound : zeroOnAddFound;
    }

    [SubscribeLocalEvent]
    private void OnHasBodyConditionValid(Entity<SurgeryHasBodyConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (_body.GetBody(args.Part) == null)
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("surgery-condition-part-detached"); // Arcane-Edit: "The part must be attached to a body!" > surgery-condition-part-detached
        }
    }

    [SubscribeLocalEvent]
    private void OnPartConditionValid(Entity<SurgeryPartConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (!TryComp<BodyPartComponent>(args.Part, out var part))
        {
            args.Cancelled = true;
            return;
        }

        var typeMatch = ent.Comp.Parts.Contains(part.PartType);
        var symmetryMatch = ent.Comp.Symmetry == null || part.Symmetry == ent.Comp.Symmetry;
        var valid = typeMatch && symmetryMatch;

        if (ent.Comp.Inverse ? valid : !valid)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnOrganConditionValid(Entity<SurgeryOrganConditionComponent> ent, ref SurgeryValidEvent args)
    {
        var category = ent.Comp.Organ;
        if (_part.GetOrgan(args.Part, category) is not {} organ)
        {
            // no organ, invalid unless condition is inverted
            args.Cancelled |= !ent.Comp.Inverse;
            return;
        }

        if (!ent.Comp.Inverse)
            return; // organ found, good to go

        // organ found but inverted, do reattaching logic
        args.Cancelled |= !ent.Comp.Reattaching || !HasComp<OrganReattachedComponent>(organ);
    }

    [SubscribeLocalEvent]
    private void OnOrganSlotConditionValid(Entity<SurgeryOrganSlotConditionComponent> ent, ref SurgeryValidEvent args)
    {
        args.Cancelled |= _part.HasOrganSlot(args.Part, ent.Comp.OrganSlot) ^ !ent.Comp.Inverse;
    }

    [SubscribeLocalEvent]
    private void OnPartRemovedConditionValid(Entity<SurgeryPartRemovedConditionComponent> ent, ref SurgeryValidEvent args)
    {
        // Arcane-Edit-Start
        var reattaching = _body.GetOrgan(args.Body, ent.Comp.Category) is { } installed
            && HasComp<OrganReattachedComponent>(installed)
            && _part.GetParentPart(installed) == args.Part;
        if (!reattaching && !_part.CanInsertOrgan(args.Part, ent.Comp.Category))
            args.Cancelled = true;
        // Arcane-Edit-End

        // TODO NUBODY: OrganReattachedComponent shitcode logic??? cancel if there are parts and none of them have it
    }

    [SubscribeLocalEvent]
    private void OnPartPresentConditionValid(Entity<SurgeryPartPresentConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (args.Part == EntityUid.Invalid
            || !HasComp<BodyPartComponent>(args.Part))
        {
            args.Cancelled = true;
            args.Reason = Loc.GetString("surgery-condition-no-part"); // Arcane-Edit: "You aren't operating on a part!" > surgery-condition-no-part
        }
    }

    [SubscribeLocalEvent]
    private void OnTraumaPresentConditionValid(Entity<SurgeryTraumaPresentConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (args.Cancelled)
            return;

        // not inverted = cancel if no trauma present
        // inverted = cancel if trauma present
        if (_trauma.HasWoundableTrauma(args.Part, ent.Comp.TraumaType) == ent.Comp.Inverted)
        {
            // Arcane-Edit-Start
            var name = Loc.GetString("surgery-condition-trauma-kind", ("kind", ent.Comp.TraumaType.ToString()));
            var message = (ent.Comp.Inverted, args.User == args.Body) switch
            {
                (true, true) => "surgery-condition-trauma-present-self",
                (true, false) => "surgery-condition-trauma-present-target",
                (false, true) => "surgery-condition-trauma-missing-self",
                (false, false) => "surgery-condition-trauma-missing-target",
            };
            // Arcane-Edit-End
            args.Cancelled = true;
            args.Reason = Loc.GetString(message, ("trauma", name)); // Arcane-Edit: ent.Comp.Inverted ? $"{verb} a {name} trauma!" : $"{verb} no {name} traumas" > Loc.GetString(message, ("trauma", name))
        }
    }

    [SubscribeLocalEvent]
    private void OnBleedsPresentConditionValid(Entity<SurgeryBleedsPresentConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (!TryComp<WoundableComponent>(args.Part, out var woundable))
        {
            args.Cancelled = true;
            return;
        }

        if (ent.Comp.Inverted == woundable.Bleeds > 0
            && !HasComp<BleedersClampedComponent>(args.Part))
        {
            args.Cancelled = true;
            args.Reason = (ent.Comp.Inverted, args.User == args.Body) switch
            {
                // Arcane-Edit-Start
                (false, false) => Loc.GetString("surgery-condition-no-bleeding-target"),
                (false, true) => Loc.GetString("surgery-condition-no-bleeding-self"),
                (true, false) => Loc.GetString("surgery-condition-stop-bleeding-target"),
                (true, true) => Loc.GetString("surgery-condition-stop-bleeding-self"),
                // Arcane-Edit-End
            };
        }
    }

    private bool IsSurgeryValid(EntityUid body, EntityUid targetPart, EntProtoId surgery, EntProtoId stepId,
        EntityUid user, out Entity<SurgeryComponent> surgeryEnt, out EntityUid part, out EntityUid step)
    {
        surgeryEnt = default;
        part = default;
        step = default;

        if (!_targetQuery.HasComp(body) ||
            !IsLyingDown(body, user) ||
            targetPart != body && _body.GetBody(targetPart) != body || // Arcane-Edit: The selected part must belong to this patient.
            GetSingleton(surgery) is not { } surgeryEntId ||
            !TryComp(surgeryEntId, out SurgeryComponent? surgeryComp) ||
            !surgeryComp.Steps.Contains(stepId) ||
            GetSingleton(stepId) is not { } stepEnt
            || !HasComp<BodyPartComponent>(targetPart)
            && !_bodyQuery.HasComp(targetPart))
            return false;

        var ev = new SurgeryValidEvent(body, targetPart, user);
        RaiseLocalEvent(stepEnt, ref ev);
        if (!ev.Cancelled)
            RaiseLocalEvent(surgeryEntId, ref ev);

        if (ev.Cancelled)
        {
            if (ev.Reason is { } reason)
                _popup.PopupEntity(reason, user, user, PopupType.Medium);
            return false;
        }

        surgeryEnt = (surgeryEntId, surgeryComp);
        part = targetPart;
        step = stepEnt;
        return true;
    }

    public EntityUid? GetSingleton(EntProtoId surgeryOrStep)
    {
        if (!ProtoMan.HasIndex(surgeryOrStep))
            return null;

        // This (for now) assumes that surgery entity data remains unchanged between client
        // and server
        // if it does not you get the bullet
        if (!_surgeries.TryGetValue(surgeryOrStep, out var ent) || TerminatingOrDeleted(ent))
        {
            ent = Spawn(surgeryOrStep, MapCoordinates.Nullspace);
            _surgeries[surgeryOrStep] = ent;
        }

        return ent;
    }

    /// <summary>
    /// Checks if someone is lying down (and is able to)
    /// Shows a popup if this is run on the user's client.
    /// </summary>
    public bool IsLyingDown(EntityUid entity, EntityUid user, bool popup = true) // Arcane-Edit
    {
        if (_standing.IsDown(entity))
            return true;

        // you can't otherwise operate on something with no buckle
        // just let people do surgery on goliaths and shit
        if (!TryComp<BuckleComponent>(entity, out var buckle))
            return true;

        if (TryComp<StrapComponent>(buckle.BuckledTo, out var strap))
        {
            var rotation = strap.Rotation;
            if (rotation.GetCardinalDir() is Direction.West or Direction.East)
                return true;
        }

        if (popup) // Arcane-Edit
            _popup.PopupEntity(Loc.GetString("surgery-error-laying"), user, user);
        return false;
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>())
            return;

        LoadPrototypes();
    }

    private void LoadPrototypes()
    {
        // Cache is probably invalid so delete it
        foreach (var uid in _surgeries.Values)
        {
            Del(uid);
        }
        _surgeries.Clear();

        _allSurgeries.Clear();
        foreach (var entity in ProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (entity.HasComp(_surgeryName))
                _allSurgeries.Add(new EntProtoId(entity.ID));
        }
    }
}
