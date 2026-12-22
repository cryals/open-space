namespace Content.OpenSpace.Server.CrewPoll;

[RegisterComponent, Access(typeof(CrewPollSystem))]
public sealed partial class CrewPollCartridgeComponent : Component
{
    public bool UiReady;
}
