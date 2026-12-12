// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization; // Arcane

namespace Content.Medical.Shared.Surgery.Tools;

[RegisterComponent, NetworkedComponent]
public sealed partial class BoneSetterComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-bone-setter"); // Arcane-Edit: "a bone setter" > surgery-tool-bone-setter
}
