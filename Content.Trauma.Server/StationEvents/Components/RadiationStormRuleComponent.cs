// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Trauma.Server.StationEvents.Components;

/// <summary>
/// Configuration for a radiation storm game rule. <!-- Arcane-Edit: Marker only > weather scheduler configuration -->
/// </summary>
[RegisterComponent]
// Arcane-Edit-Start
public sealed partial class RadiationStormRuleComponent : Component
{
    /// <summary>
    /// Map status effect that schedules the storm phases.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId WeatherScheduler;
}
// Arcane-Edit-End
