using System.Linq;
using System.Numerics;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private static readonly EntProtoId<OrganComponent> HumanTailPrototype = "OrganHumanTail";

    [Dependency] private INetManager _tailNet = default!;
    [Dependency] private BodySystem _tailBody = default!;
    [Dependency] private InitialBodySystem _tailInitial = default!;

    private void InitializeOptionalHumanTail()
    {
        SubscribeLocalEvent<OptionalHumanTailComponent, OrganInsertedIntoEvent>(OnOptionalHumanOrganInserted);
        SubscribeLocalEvent<OptionalHumanTailComponent, OrganRemovedFromEvent>(OnOptionalHumanOrganRemoved);
        SubscribeLocalEvent<OptionalHumanTailComponent, InitialOrganRestoredEvent>(OnOptionalHumanOrganRestored);
    }

    /// <summary>
    /// Applies a wizard mirror's profile, allowing it to add a first tail to a human that has never had one.
    /// </summary>
    public void ApplyMirrorProfileTo(Entity<VisualBodyComponent?> ent, HumanoidCharacterProfile profile)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        PrepareProfileHumanTail(ent.Owner, profile, fromMirror: true);
        ApplyAppearanceTo(ent, profile.Appearance, profile.Sex);
    }

    private void PrepareProfileHumanTail(EntityUid target, HumanoidCharacterProfile profile, bool fromMirror = false)
    {
        if (_tailNet.IsClient || profile.Species != HumanoidCharacterProfile.DefaultSpecies ||
            !TryComp<OptionalHumanTailComponent>(target, out var optional) ||
            optional.InitialAppearanceApplied && !fromMirror)
            return;

        var hasTail = profile.Appearance.Markings.TryGetValue(OptionalHumanTailComponent.Category, out var tail) &&
            tail.TryGetValue(HumanoidVisualLayers.Tail, out var markings) && markings.Count > 0 &&
            ProtoMan.TryIndex(HumanTailPrototype, out var prototype) &&
            prototype.TryComp<VisualOrganMarkingsComponent>(out var tailVisuals, EntityManager.ComponentFactory) &&
            markings.Any(mark => _marking.TryGetMarking(mark, out var marking) &&
                marking.BodyPart == HumanoidVisualLayers.Tail &&
                _marking.CanBeApplied(tailVisuals.MarkingData.Group, profile.Sex, marking));
        PrepareHumanTail((target, optional), hasTail);
    }

    private void PrepareCopiedHumanTail(EntityUid source, EntityUid target)
    {
        if (!_tailNet.IsClient && TryComp<OptionalHumanTailComponent>(target, out var optional) && !optional.InitialAppearanceApplied)
            PrepareHumanTail((target, optional), _tailBody.GetOrgan(source, OptionalHumanTailComponent.Category) is not null);
    }

    private void PrepareHumanTail(Entity<OptionalHumanTailComponent> target, bool hasTail)
    {
        if (!HasComp<BodyComponent>(target.Owner))
            return;

        target.Comp.InitialAppearanceApplied = true;
        if (!hasTail || target.Comp.HasHadTail || _tailBody.GetOrgan(target.Owner, OptionalHumanTailComponent.Category) is not null)
            return;

        var tail = SpawnAttachedTo(HumanTailPrototype, new EntityCoordinates(target.Owner, Vector2.Zero));
        if (!_tailBody.InsertOrgan(target.Owner, tail))
        {
            Del(tail);
            return;
        }

        // Explicit regeneration restores native organs. Grafts do not enter this template.
        target.Comp.NativeTail = tail;
        _tailInitial.TryAddInitialOrgan(target.Owner, OptionalHumanTailComponent.Category, HumanTailPrototype);
    }

    private void OnOptionalHumanOrganInserted(Entity<OptionalHumanTailComponent> ent, ref OrganInsertedIntoEvent args)
    {
        if (!_tailNet.IsClient && args.Organ.Comp.Category == OptionalHumanTailComponent.Category)
            ent.Comp.HasHadTail = true;
    }

    private void OnOptionalHumanOrganRemoved(Entity<OptionalHumanTailComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (_tailNet.IsClient || ent.Comp.NativeTail != args.Organ.Owner ||
            !TryComp<VisualOrganComponent>(args.Organ.Owner, out var visual) ||
            !TryComp<VisualOrganMarkingsComponent>(args.Organ.Owner, out var markings))
            return;

        var tailMarkings = markings.Markings.GetValueOrDefault(HumanoidVisualLayers.Tail);
        ent.Comp.DetachedAppearance = new(visual.Profile, visual.Data.Color, tailMarkings == null ? [] : new(tailMarkings));
    }

    private void OnOptionalHumanOrganRestored(Entity<OptionalHumanTailComponent> ent, ref InitialOrganRestoredEvent args)
    {
        if (_tailNet.IsClient || args.Organ.Comp.Category != OptionalHumanTailComponent.Category ||
            ent.Comp.NativeTail is null)
            return;

        ent.Comp.NativeTail = args.Organ.Owner;
        if (ent.Comp.DetachedAppearance is not { } appearance)
            return;

        if (TryComp<VisualOrganComponent>(args.Organ.Owner, out var visual))
        {
            visual.Profile = appearance.Profile;
            if (appearance.Color is { } color)
                SetOrganColor((args.Organ.Owner, visual), color);
            else
                Dirty(args.Organ.Owner, visual);
        }

        if (TryComp<VisualOrganMarkingsComponent>(args.Organ.Owner, out var markings))
        {
            var restored = new Dictionary<HumanoidVisualLayers, List<Marking>>(markings.Markings);
            if (appearance.Markings.Count > 0)
                restored[HumanoidVisualLayers.Tail] = new(appearance.Markings);
            else
                restored.Remove(HumanoidVisualLayers.Tail);
            SetOrganMarkings((args.Organ.Owner, markings), restored, markings.MarkingsDisplacement);
        }
    }
}
