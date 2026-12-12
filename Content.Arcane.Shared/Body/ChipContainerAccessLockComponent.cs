using Content.Shared.Whitelist;

namespace Content.Arcane.Shared.Body;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ChipContainerAccessLockComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool AllowExternalRemoval = true;

    [DataField, AutoNetworkedField]
    public bool AllowExternalInsertion = true;

    [DataField]
    public EntityWhitelist? BypassWhitelist;
}
