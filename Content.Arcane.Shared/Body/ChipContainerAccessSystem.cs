using Content.Shared.Body;
using Content.Shared.Interaction.Components;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.Containers;

namespace Content.Arcane.Shared.Body;

public sealed partial class ChipContainerAccessSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ChipContainerAccessLockComponent, OrganChipAccessAttemptEvent>(OnAccess);
        SubscribeLocalEvent<ImplantedContainerOnlyComponent, OrganChipAccessAttemptEvent>(OnImplantedAccess);
        SubscribeLocalEvent<ImplantedContainerOnlyComponent, ContainerIsInsertingAttemptEvent>(OnInsert);
        SubscribeLocalEvent<ImplantedContainerOnlyComponent, ContainerIsRemovingAttemptEvent>(OnRemove);
    }

    private void OnAccess(Entity<ChipContainerAccessLockComponent> ent, ref OrganChipAccessAttemptEvent args)
    {
        if (args.Cancelled || HasComp<BypassInteractionChecksComponent>(args.User) ||
            _whitelist.IsWhitelistPass(ent.Comp.BypassWhitelist, args.User) ||
            _body.GetBody(ent.Owner) == args.User ||
            (args.Inserting ? ent.Comp.AllowExternalInsertion : ent.Comp.AllowExternalRemoval))
            return;
        Deny(ent, ref args, "organ-chip-access-locked");
    }

    private void OnImplantedAccess(Entity<ImplantedContainerOnlyComponent> ent, ref OrganChipAccessAttemptEvent args)
    {
        if (!args.Cancelled && TryComp<OrganChipContainerComponent>(ent, out var chips) &&
            ent.Comp.ContainerIds.Contains(chips.ContainerName) && _body.GetBody(ent.Owner) == null)
            Deny(ent, ref args, "organ-chip-access-not-implanted");
    }

    private void Deny(EntityUid organ, ref OrganChipAccessAttemptEvent args, string key)
    {
        args.Cancelled = true;
        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString(key), organ, args.User);
    }

    private void OnInsert(Entity<ImplantedContainerOnlyComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (Restricted(ent, args.Container.ID, args.EntityUid))
            args.Cancel();
    }

    private void OnRemove(Entity<ImplantedContainerOnlyComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (Restricted(ent, args.Container.ID, args.EntityUid))
            args.Cancel();
    }

    private bool Restricted(Entity<ImplantedContainerOnlyComponent> ent, string id, EntityUid item)
        => !TerminatingOrDeleted(ent) && !TerminatingOrDeleted(item) &&
            ent.Comp.ContainerIds.Contains(id) && _body.GetBody(ent.Owner) == null;
}
