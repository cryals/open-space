// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization; // Arcane

namespace Content.Medical.Shared.Surgery.Tools;

/// <summary>
///     Like Hemostat but lets ghetto tools be used differently for clamping and tending wounds.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class TendingComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-wound-tender"); // Arcane-Edit: "a wound tender" > surgery-tool-wound-tender
}
