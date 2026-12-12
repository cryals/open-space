// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization; // Arcane

namespace Content.Medical.Shared.Surgery.Tools;

[RegisterComponent, NetworkedComponent]
public sealed partial class RetractorComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-retractor"); // Arcane-Edit: "a retractor" > surgery-tool-retractor
}
