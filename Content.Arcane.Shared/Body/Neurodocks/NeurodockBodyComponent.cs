using Content.Shared.Body;

namespace Content.Arcane.Shared.Body.Neurodocks;

/// <summary>
/// Explicitly opts a playable body into a neural-dock slot at its anatomical location.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NeurodockBodyComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<OrganCategoryPrototype> Parent = "Head";
}
