using Content.Arcane.Common.Body.Chips;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Localization;

namespace Content.Arcane.Client.Body.Chips;

public sealed partial class OrganChipPatientPopupSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeNetworkEvent]
    private void OnPatientPopup(OrganChipPatientPopupEvent args)
    {
        var user = GetEntity(args.User);
        if (!HasComp<TransformComponent>(user))
            return;

        var key = args.Removing ? "organ-chip-remove-target" : "organ-chip-insert-target";
        _popup.PopupEntity(Loc.GetString(key, ("user", Identity.Name(user, EntityManager))), user, PopupType.LargeCaution);
    }
}
