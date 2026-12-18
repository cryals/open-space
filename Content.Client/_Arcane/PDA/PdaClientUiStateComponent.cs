using Content.Client.PDA;
using Content.Shared.MedicalScanner;

namespace Content.Client._Arcane.PDA;

/// <summary>
/// Preserves the client-side active PDA view and last MedTek scan across menu reopens.
/// </summary>
[RegisterComponent]
public sealed partial class PdaClientUiStateComponent : Component
{
    /// <summary>
    /// Last non-MedTek view index selected on this PDA.
    /// </summary>
    public int LastView = PdaMenu.HomeView;

    /// <summary>
    /// Whether the built-in MedTek scanner view is currently open in this PDA.
    /// </summary>
    public bool MedTekSessionActive;

    /// <summary>
    /// Most recent health analyzer scan state received by this PDA.
    /// </summary>
    public HealthAnalyzerUiState? LastHealthScan;
    public string? LastHealthScanName;
}
