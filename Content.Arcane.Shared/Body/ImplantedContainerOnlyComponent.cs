namespace Content.Arcane.Shared.Body;

/// <summary>
/// These containers may only change their contents while their organ is implanted.
/// Moving the whole organ does not move items out of its own containers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImplantedContainerOnlyComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public List<string> ContainerIds = new();
}
