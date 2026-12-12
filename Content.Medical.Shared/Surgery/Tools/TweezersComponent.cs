// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Surgery.Tools;
using Robust.Shared.Localization; // Arcane

namespace Content.Medical.Shared.Surgery.Tools;

/// <summary>
///     Like Hemostat but lets ghetto tools be used differently for clamping and removing organs.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class TweezersComponent : BaseSurgeryToolComponent
{
    public override string ToolName => Loc.GetString("surgery-tool-tweezers"); // Arcane-Edit: "tweezers" > surgery-tool-tweezers
}
