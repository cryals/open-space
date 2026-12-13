// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Shared.Buckle.Components;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Forensics.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using System.Linq;

namespace Content.Goobstation.Shared.Autosurgeon;

// There might be some goidacode inside, I warned you.
// It should also maybe be in _Shitmed instead of here, but who cares.
public sealed partial class AutoSurgeonSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private BodyPartSystem _part = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnStrapped(Entity<AutoSurgeonComponent> ent, ref StrappedEvent args)
    {
        ent.Comp.ActiveSound = _audio.Stop(ent.Comp.ActiveSound);

        var user = args.User;
        var name = Name(ent);
        if (ent.Comp.Used)
        {
            _popup.PopupEntity($"The {name} has already been used!", ent, user, PopupType.SmallCaution);
            return;
        }

        var target = args.Buckle.Owner;
        if (!HasComp<BodyComponent>(target))
        {
            _popup.PopupEntity($"{Name(target)} can't be operated on!", ent, user, PopupType.SmallCaution);
            return;
        }

        // Arcane-Start
        if (GetSingleUseImplantEntry(ent.Comp) is {} implant &&
            !HasComp<BodyPartComponent>(_body.GetOrgan(target, implant.TargetCategory)))
        {
            _popup.PopupEntity(Loc.GetString("autosurgeon-arm-missing"), ent, user, PopupType.SmallCaution);
            return;
        }
        // Arcane-End

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(
                EntityManager,
                ent.Owner,
                ent.Comp.DoAfterTime,
                new AutoSurgeonDoAfterEvent(),
                ent.Owner,
                target: target,
                used: ent.Owner)
            {
                BreakOnMove = true,
                DistanceThreshold = 0.1f,
                MovementThreshold = 0.1f,
            }))
            return;

        _popup.PopupEntity($"You start up the {name}...", ent, user, PopupType.Medium);

        _forensics.TransferDna(ent.Owner, target);

        if (_net.IsClient) // Fuck sound networking
            return;

        if (_audio.PlayPvs(ent.Comp.Sound, ent) is {} sound)
            ent.Comp.ActiveSound = sound.Entity;
    }

    [SubscribeLocalEvent]
    private void OnUnstrapped(Entity<AutoSurgeonComponent> ent, ref UnstrappedEvent args)
    {
        // no sound spamming idc about the doafter, just run away
        _audio.Stop(ent.Comp.ActiveSound);
        ent.Comp.ActiveSound = null;
    }

    [SubscribeLocalEvent]
    private void OnDoAfter(Entity<AutoSurgeonComponent> ent, ref AutoSurgeonDoAfterEvent args)
    {
        _audio.Stop(ent.Comp.ActiveSound);
        ent.Comp.ActiveSound = null;

        if (args.Cancelled || ent.Comp.Used || args.Target is not {} target)
            return;

        var installed = false; // Arcane
        var coords = Transform(target).Coordinates;
        foreach (var entry in ent.Comp.Entries)
        {
            if (_body.GetOrgan(target, entry.TargetCategory) is not {} organ)
                continue;

            if (entry.NewOrganProto is {} proto)
            {
                if (!TryComp<BodyPartComponent>(organ, out var part))
                {
                    Log.Error($"{ToPrettyString(ent)} had non-part {ToPrettyString(organ)} for {entry.TargetCategory} it tried to add {proto} to!");
                    continue;
                }

                var parent = (organ, part);
                var newPart = PredictedSpawnAtPosition(proto, coords);
                // Arcane-Edit-Start: optionally open the required augment slot before implanting.
                if (_body.GetCategory(newPart) is not {} category)
                {
                    Del(newPart);
                    continue;
                }

                var addedSlot = false;
                if (!_part.HasOrganSlot(parent, category))
                {
                    if (!entry.CreateMissingSlot || !_part.TryAddSlot(parent, category))
                    {
                        Del(newPart);
                        continue;
                    }
                    addedSlot = true;
                }
                // Arcane-Edit-End

                if (_part.GetOrgan(parent, category) is {} oldPart)
                    _part.RemoveOrgan(parent, oldPart);

                // Arcane-Edit-Start: don't leave a failed augmentation or an empty new slot behind.
                if (!_part.InsertOrgan(parent, newPart))
                {
                    if (addedSlot)
                        _part.TryRemoveSlot(parent, category);
                    Del(newPart);
                    Log.Error($"{ToPrettyString(ent)} failed to install {proto} into {ToPrettyString(target)}!");
                    continue;
                }
                installed = true;
                // Arcane-Edit-End
                continue;
            }

            // If we didn't replace it, then we try to upgrade it.

            // TODO: continue if all OrganComponents are present on the organ
            if (entry.OrganComponents is { Count: > 0 } organComps) // Arcane-Edit: {} > { Count: > 0 }
            { // Arcane
                EntityManager.AddComponents(organ, organComps);
                // Arcane-Start
                installed = true;
            }
            // Arcane-End

            if (entry.UserComponents is {} comps)
            {
                var components = EnsureComp<OrganComponentsComponent>(organ);
                // add any extra components to the user and update the organ so if it's transplanted to someone else they get it too
                var added = new ComponentRegistry();
                components.OnAdd ??= new();
                foreach (var (name, data) in comps)
                {
                    if (components.OnAdd.TryAdd(name, data))
                        added.Add(name, data);
                }
                Dirty(organ, components);
                EntityManager.AddComponents(target, added);
                installed |= added.Count > 0; // Arcane
            }
        }

        // Arcane-Start
        if (!installed) // Do not spend the device on an operation that applied nothing.
            return;
        // Arcane-End

        if (ent.Comp.OneTimeUse)
            ent.Comp.Used = true;
        Dirty(ent);
    }

    // Arcane-Start
    private static AutoSurgeonEntry? GetSingleUseImplantEntry(AutoSurgeonComponent comp)
        => comp.OneTimeUse && comp.Entries is [{ CreateMissingSlot: true, NewOrganProto: not null } entry]
            ? entry
            : null;
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnExamined(Entity<AutoSurgeonComponent> ent, ref ExaminedEvent args)
    {
        // Arcane-Edit-Start
        var key = ent.Comp.Used ? "gun-cartridge-spent" : "gun-cartridge-unspent";
        args.PushMarkup(Loc.GetString(key));
        // Arcane-Edit-End
    }
}

[Serializable, NetSerializable]
public sealed partial class AutoSurgeonDoAfterEvent : SimpleDoAfterEvent;
