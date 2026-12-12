using Content.Arcane.Shared.Knowledge;
using Content.Goobstation.Common.Cloning;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Shared.Body;
using Content.Shared.Emp;
using Content.Shared.Polymorph;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Body.Neurodocks;

public sealed partial class NeurodockSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private BodyPartSystem _parts = default!;
    [Dependency] private BodyCacheSystem _cache = default!;
    [Dependency] private InitialBodySystem _initial = default!;
    [Dependency] private SkillModifierSystem _modifiers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public static readonly ProtoId<OrganCategoryPrototype> Category = "Neurodock";
    public static readonly EntProtoId<NeurodockComponent> Standard = "OrganNeurodockStandard";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NeurodockBodyComponent, MapInitEvent>(OnMapInit,
            before: [typeof(InitialBodySystem)]);
        SubscribeLocalEvent<NeurodockBodyComponent, BodyInitEvent>(OnBodyInit,
            before: [typeof(BodyCacheSystem)]);
        SubscribeLocalEvent<NeurodockBodyComponent, OrganInsertedIntoEvent>(OnParentInserted);
        SubscribeLocalEvent<NeurodockBodyComponent, TransferredToCloneEvent>(OnCloned,
            before: [typeof(SkillModifierSystem)]);
        SubscribeLocalEvent<NeurodockBodyComponent, PolymorphedEvent>(OnPolymorphed,
            before: [typeof(BodyCacheSystem)]);
        SubscribeLocalEvent<NeurodockComponent, EmpPulseEvent>(OnEmpPulse);
        SubscribeLocalEvent<NeurodockComponent, OrganInsertAttemptEvent>(OnInsertAttempt);
        // The client EmpSystem owns the startup subscription for visual effects.
        // Rebuild authoritative bonuses on the server and replicate the dirty knowledge.
        if (_net.IsServer)
        {
            SubscribeLocalEvent<EmpDisabledComponent, ComponentStartup>(OnEmpDisabledStartup);
            SubscribeLocalEvent<EmpDisabledComponent, ComponentShutdown>(OnEmpDisabledShutdown);
        }
    }

    private void OnMapInit(Entity<NeurodockBodyComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsServer)
            _initial.TryAddInitialOrgan(ent.Owner, Category, (EntProtoId<OrganComponent>) Standard.Id);
    }

    private void OnBodyInit(Entity<NeurodockBodyComponent> ent, ref BodyInitEvent args)
    {
        if (!_net.IsServer || _body.GetOrgan(ent.Owner, ent.Comp.Parent) is not { } parent)
            return;

        _parts.TryAddSlot(parent, Category);
        if (_body.GetOrgan(ent.Owner, Category) is not { } dock)
        {
            Log.Error($"{ToPrettyString(ent)} has a neural-dock slot but no initial neural dock.");
            return;
        }
        // InitialBody spawns the organ; select its actual parent before generic linking.
        _cache.SetParent(dock, parent);
    }

    private void OnParentInserted(Entity<NeurodockBodyComponent> ent, ref OrganInsertedIntoEvent args)
    {
        // A restored or transplanted head must have the same slot as the initial head.
        if (_net.IsServer && args.Organ.Comp.Category == ent.Comp.Parent)
            _parts.TryAddSlot(args.Organ.Owner, Category);
    }

    /// <summary>
    /// Applies a starting organ before job or antagonist chips are installed.
    /// Existing occupied organs are ejected intact rather than losing their chips.
    /// </summary>
    public EntityUid? SetStartingDock(EntityUid body, [ForbidLiteral] EntProtoId<NeurodockComponent> prototype)
        => ReplaceDock(body, prototype, freshClone: false);

    private EntityUid? ReplaceDock(EntityUid body, EntProtoId<NeurodockComponent> prototype, bool freshClone)
    {
        if (!_net.IsServer || _timing.ApplyingState || TerminatingOrDeleted(body) ||
            !TryComp<NeurodockBodyComponent>(body, out var config) ||
            _body.GetOrgan(body, config.Parent) is not { } parent)
            return null;

        var old = _body.GetOrgan(body, Category);
        if (!freshClone && old is { } current && Prototype(current)?.ID == prototype.Id)
            return current;

        _parts.TryAddSlot(parent, Category);
        var dock = SpawnAttachedTo(prototype.Id, Transform(body).Coordinates);
        if (old is { } previous && !_body.RemoveOrgan(body, previous))
        {
            Del(dock);
            return null;
        }

        if (!_parts.InsertOrgan(parent, dock))
        {
            if (old is { } previousDock)
                _parts.InsertOrgan(parent, previousDock);
            Del(dock);
            return null;
        }

        if (old is { } removed)
        {
            if (freshClone || !TryComp<OrganChipContainerComponent>(removed, out var chips) ||
                chips.Container == null || chips.Container.Count == 0)
                Del(removed);
            // BodySystem already ejects occupied removed organs with their contents.
        }

        _modifiers.RecomputeChipModifiers(body);
        return dock;
    }

    private void OnCloned(Entity<NeurodockBodyComponent> ent, ref TransferredToCloneEvent args)
    {
        if (args.Cloned != ent.Owner)
            ReplaceDock(args.Cloned, Standard, freshClone: true);
    }

    private void OnPolymorphed(Entity<NeurodockBodyComponent> ent, ref PolymorphedEvent args)
    {
        if (!_net.IsServer || ent.Owner != args.OldEntity ||
            !TryComp<NeurodockBodyComponent>(args.NewEntity, out var target) ||
            _body.GetOrgan(ent.Owner, Category) is not { } dock ||
            _body.GetOrgan(args.NewEntity, target.Parent) is not { } parent)
            return;

        // Move the physical dock before BodyCache relays polymorph events to organs.
        // This preserves capacity, shielding, locks and the same chip entities.
        var replacement = _body.GetOrgan(args.NewEntity, Category);
        if (!_body.RemoveOrgan(ent.Owner, dock))
            return;
        if (replacement is { } unused && !_body.RemoveOrgan(args.NewEntity, unused))
        {
            _body.InsertOrgan(ent.Owner, dock);
            return;
        }

        _parts.TryAddSlot(parent, Category);
        if (!_parts.InsertOrgan(parent, dock))
        {
            _body.InsertOrgan(ent.Owner, dock);
            if (replacement is { } restore)
                _parts.InsertOrgan(parent, restore);
            return;
        }
        if (replacement is { } generated)
            Del(generated);
    }

    private void OnEmpPulse(Entity<NeurodockComponent> ent, ref EmpPulseEvent args)
    {
        if (!ent.Comp.EmpSensitive)
            return;
        args.Affected = true;
        args.Disabled = true;
    }

    private void OnInsertAttempt(Entity<NeurodockComponent> ent, ref OrganInsertAttemptEvent args)
    {
        if (!HasComp<NeurodockBodyComponent>(args.Body))
            args.Cancelled = true;
    }

    private void OnEmpDisabledStartup(Entity<EmpDisabledComponent> ent, ref ComponentStartup args)
        => RecomputeForDock(ent);

    private void OnEmpDisabledShutdown(Entity<EmpDisabledComponent> ent, ref ComponentShutdown args)
        => RecomputeForDock(ent);

    private void RecomputeForDock(EntityUid dock)
    {
        if (HasComp<NeurodockComponent>(dock) && _body.GetBody(dock) is { } body)
            _modifiers.RecomputeChipModifiers(body);
    }
}
