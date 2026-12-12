// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization; // Arcane

namespace Content.Medical.Shared.Surgery.Tools;

[RegisterComponent, NetworkedComponent]
public sealed partial class BoneGelComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-bone-gel"); // Arcane-Edit: "bone gel" > surgery-tool-bone-gel
}
