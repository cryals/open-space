using Content.Medical.Common.Surgery.Tools;

namespace Content.Arcane.Shared.Body.Neurodocks;

/// <summary>
/// A mechanical organ and surgery tool, without physiological organ health.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NeurodockComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-neurodock");

    [DataField, AutoNetworkedField]
    public bool EmpSensitive;
}
