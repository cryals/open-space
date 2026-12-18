using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Content.Shared.Stealth.Components;
using Content.Shared.Body;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Storage.Components;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedStorageSystem
{
    [Dependency] private INetManager _visualNet = default!;
    [Dependency] private IGameTiming _gameTiming = default!;

    public bool CanAnimateInsertion(EntityUid storage, EntityUid user, EntityUid? source = null)
    {
        if (!_gameTiming.IsFirstTimePredicted || !CanShowStorageVisual(storage, user) ||
            (source is { } sourceUid && !CanShowStorageVisual(sourceUid, user)))
            return false;

        return AllowsInsertionFlight(storage, source);
    }

    private bool AllowsInsertionFlight(EntityUid storage, EntityUid? source)
    {
        if (source is { } origin && Transform(origin).MapID != Transform(storage).MapID)
            return false;

        var ev = new StorageInsertionAnimationAttemptEvent();
        RaiseLocalEvent(storage, ref ev);
        return !ev.Cancelled;
    }

    private bool CanShowStorageVisual(EntityUid storage, EntityUid user)
    {
        return !TerminatingOrDeleted(storage) && !TerminatingOrDeleted(user) && !_thieving.IsStealthy(user) &&
            !(TryComp<StealthComponent>(user, out var stealth) && stealth.Enabled) &&
            !(TryComp<StealthComponent>(storage, out var storageStealth) && storageStealth.Enabled) &&
            !(TryComp<StorageComponent>(storage, out var component) && _tag.HasTag(user, component.SilentStorageUserTag));
    }

    internal bool CanShowItemVisual(EntityUid item, EntityUid actor)
    {
        return !TerminatingOrDeleted(item) && !TerminatingOrDeleted(actor) &&
            MetaData(item).VisibilityMask == MetaData(actor).VisibilityMask &&
            !(TryComp<StealthComponent>(item, out var stealth) && stealth.Enabled);
    }

    /// <summary>
    /// Checks whether the server can animate a stack pickup before merging removes the source entity.
    /// </summary>
    public bool CanAnimateStackPickup(EntityUid source, EntityUid actor)
    {
        if (!_visualNet.IsServer || !CanShowStorageVisual(source, actor) ||
            !CanShowItemVisual(source, actor))
            return false;

        if (ContainerSystem.TryGetContainingContainer(source, out var container) &&
            !CanShowStorageVisual(container.Owner, actor))
            return false;

        var sourcePosition = TransformSystem.GetMapCoordinates(source);
        var actorPosition = TransformSystem.GetMapCoordinates(actor);
        const float range = Content.Shared.Hands.EntitySystems.SharedHandsSystem.MaxAnimationRange;
        return sourcePosition.MapId == actorPosition.MapId &&
            (sourcePosition.Position - actorPosition.Position).LengthSquared() <= range * range;
    }

    /// <summary>
    /// Checks whether the entity is inside a container carried by the user, including nested containers.
    /// </summary>
    public bool IsInUserInventory(EntityUid entity, EntityUid user)
    {
        while (ContainerSystem.TryGetContainingContainer(entity, out var container))
        {
            entity = container.Owner;
            if (entity == user)
                return true;
        }

        return false;
    }

    private void AnimateFailedStorageTransfer(EntityUid source, EntityUid user, EntityUid item,
        EntityCoordinates initial, Angle rotation)
    {
        if (!CanShowStorageVisual(source, user) ||
            !CanShowItemVisual(item, user) ||
            !_sharedHandsSystem.IsHolding(user, item))
            return;

        PlayPickupAnimation(item, initial, Transform(user).Coordinates, rotation, user, source, IsInUserInventory(source, user));
    }

    public void NotifyStorageVisuals(EntityUid storage, EntityUid? user, bool removing = false, bool opening = false, bool animateUser = false)
    {
        if (user is not { } actor || !CanShowStorageVisual(storage, actor))
            return;

        RaiseStorageFeedback(storage, actor, removing, opening, animateUser);
    }

    private void RaiseStorageFeedback(EntityUid storage, EntityUid user, bool removing = false, bool opening = false, bool animateUser = false)
    {
        var ev = new StorageVisualFeedbackEvent(user, removing, opening, animateUser);
        RaiseLocalEvent(storage, ref ev);
    }

    private void NotifyInsertVisuals(EntityUid storage, EntityUid user, EntityUid item, EntityCoordinates initial, Angle rotation, EntityUid? sourceStorage = null, int? stackCount = null)
    {
        if (!CanShowItemVisual(item, user) || !CanShowStorageVisual(storage, user) ||
            (sourceStorage is { } source && !CanShowStorageVisual(source, user)))
            return;

        PublishVisibleInsertion(storage, user, item, initial, rotation, sourceStorage, stackCount: stackCount);
    }

    private void PublishVisibleInsertion(EntityUid storage, EntityUid user, EntityUid item, EntityCoordinates initial, Angle rotation, EntityUid? sourceStorage = null, bool animateUser = false, int? stackCount = null)
    {
        if (!_gameTiming.IsFirstTimePredicted || TerminatingOrDeleted(item) || !AllowsInsertionFlight(storage, sourceStorage))
            return;

        SendVisibleInsertion(storage, user, new AnimateInsertingEntitiesEvent(
            GetNetEntity(storage),
            new(1) { GetInsertionVisual(item, initial, rotation, stackCount) }), animateUser);
    }

    /// <summary>
    /// Sends insertion feedback after an item has entered its container.
    /// </summary>
    public void NotifyContainerInsertion(EntityUid owner, EntityUid item, EntityUid? user, EntityCoordinates initial, Angle rotation, bool animateUser = false)
    {
        if (user is not { } actor || !CanShowItemVisual(item, actor) || !CanShowStorageVisual(owner, actor))
            return;

        RaiseStorageFeedback(owner, actor);
        PublishVisibleInsertion(owner, actor, item, initial, rotation, animateUser: animateUser);
    }

    /// <summary>
    /// Captures the origin before a generic container insertion; containers with a dedicated visual path are excluded.
    /// </summary>
    public (EntityCoordinates Initial, Angle Rotation) GetGenericInsertionOrigin(EntityUid owner, EntityUid item, EntityUid user)
    {
        if (!_visualNet.IsServer || !HasComp<ItemComponent>(item) || HasComp<BodyComponent>(item) ||
            HasComp<StorageComponent>(owner) || HasComp<ItemSlotsComponent>(owner) ||
            HasComp<EntityStorageComponent>(owner) || HasComp<HandsComponent>(owner) || HasComp<SecretStashComponent>(owner) ||
            !CanShowItemVisual(item, user) || !CanShowStorageVisual(owner, user) ||
            Transform(owner).MapID != Transform(item).MapID || Transform(owner).MapID != Transform(user).MapID ||
            (ContainerSystem.TryGetContainingContainer(item, out var source) && source.Owner != user))
            return (EntityCoordinates.Invalid, Angle.Zero);

        var initial = GetInsertionStart(owner, item);
        return (initial, TransformSystem.GetWorldRotation(item) - TransformSystem.GetWorldRotation(initial.EntityId));
    }

    /// <summary>
    /// Captures the item's appearance before a manual transfer consumes it.
    /// </summary>
    public (EntityCoordinates Initial, Angle Rotation) GetConsumedInsertionOrigin(EntityUid owner, EntityUid item, EntityUid user)
    {
        if (!_visualNet.IsServer || owner == user || !HasComp<ItemComponent>(item) ||
            !CanShowItemVisual(item, user) || !CanAnimateInsertion(owner, user) ||
            !ContainerSystem.TryGetContainingContainer(item, out var source) || source.Owner != user ||
            Transform(owner).MapID != Transform(item).MapID || Transform(owner).MapID != Transform(user).MapID)
            return (EntityCoordinates.Invalid, Angle.Zero);

        var initial = GetInsertionStart(owner, item);
        return (initial, TransformSystem.GetWorldRotation(item) - TransformSystem.GetWorldRotation(initial.EntityId));
    }

    /// <summary>
    /// Sends feedback for a completed slot ejection even if the actor cannot pick up the item.
    /// </summary>
    public void NotifyItemSlotRemoval(EntityUid owner, EntityUid item, EntityUid? user)
    {
        if (user is not { } actor || !CanShowItemVisual(item, actor) || !CanShowStorageVisual(owner, actor))
            return;

        RaiseStorageFeedback(owner, actor, removing: true);
    }

    private void SendInsertionAnimation(EntityUid storage, EntityUid user, AnimateInsertingEntitiesEvent ev)
    {
        if (!CanShowStorageVisual(storage, user))
            return;

        SendVisibleInsertion(storage, user, ev);
    }

    private void SendVisibleInsertion(EntityUid storage, EntityUid user, AnimateInsertingEntitiesEvent ev, bool animateUser = false)
    {
        if (_visualNet.IsServer)
        {
            var recipients = Filter.Pvs(storage);
            // The actor already plays predicted actions locally.
            if (!animateUser)
                recipients.RemoveWhereAttachedEntity(e => e == user);
            RaiseNetworkEvent(ev, recipients);
        }
        else
            EntityManager.RaiseSharedEvent(ev, user);
    }

    private EntityCoordinates GetInsertionStart(EntityUid storage, EntityUid item)
    {
        var xform = Transform(storage);
        return TransformSystem.ToCoordinates(
            xform.ParentUid.IsValid() ? xform.ParentUid : storage,
            TransformSystem.GetMapCoordinates(item));
    }

    /// <summary>
    /// Uses the surviving stack to animate an insertion that consumed the incoming stack.
    /// </summary>
    private bool PlayerInsertEntityInWorld(Entity<StorageComponent?> storage, EntityUid user, EntityUid item,
        out EntityUid visualSource, bool playSound = true, bool playVisual = true)
    {
        visualSource = item;
        if (!Resolve(storage, ref storage.Comp) || !_interactionSystem.InRangeUnobstructed(user, storage.Owner))
            return false;

        if (!Insert(storage, item, out var merged, user: user, storageComp: storage.Comp, playSound: playSound, playVisual: playVisual))
        {
            _popupSystem.PopupEntity(Loc.GetString("comp-storage-cant-insert"), storage, user);
            return false;
        }

        visualSource = GetInsertionVisualSource(item, merged);
        return true;
    }

    private EntityUid GetInsertionVisualSource(EntityUid item, EntityUid? merged)
    {
        if (merged is { } survivor &&
            (EntityManager.IsQueuedForDeletion(item) || TerminatingOrDeleted(item) ||
             (_stackQuery.TryComp(item, out var stack) && stack.Count == 0)))
            return survivor;
        return item;
    }

    internal Angle GetInsertionRotation(EntityUid item, EntityCoordinates origin)
        => TransformSystem.GetWorldRotation(item) - TransformSystem.GetWorldRotation(origin.EntityId);

    internal int? GetInsertionStackCount(EntityUid item)
        => _stackQuery.TryComp(item, out var stack) ? stack.Count : null;

    internal int? GetInsertedStackCount(StorageComponent storage, EntityUid source, int? before)
    {
        if (before is not { } count)
            return null;

        // The entire donor moved if it reached storage or was fully merged.
        if (storage.Container.Contains(source) || !_stackQuery.TryComp(source, out var remaining))
            return count;

        return count - remaining.Count;
    }

    private StorageInsertionVisual GetInsertionVisual(EntityUid item, EntityCoordinates initial, Angle rotation, int? stackCount)
        => new(GetNetEntity(item), GetNetCoordinates(initial), rotation, stackCount);

    private void AppendInsertionVisual(ref AnimateInsertingEntitiesEvent? visual, EntityUid target,
        EntityUid visualSource, EntityCoordinates initial, Angle rotation, int? stackCount)
    {
        visual ??= new AnimateInsertingEntitiesEvent(GetNetEntity(target), new());
        visual.Items.Add(GetInsertionVisual(visualSource, initial, rotation, stackCount));
    }
}
