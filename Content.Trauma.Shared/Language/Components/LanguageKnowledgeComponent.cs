// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Language;

namespace Content.Trauma.Shared.Language.Components;

/// <summary>
/// Assigned to the knowledge entity that holds information about what languages the parent knows.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState] // Arcane-Edit: [RegisterComponent, NetworkedComponent] > [RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LanguageKnowledgeComponent : Component
{
    /// <summary>
    /// <!-- Arcane-Edit-Start -->
    /// Effective proficiency: zero is unknown, one understands, two also speaks.
    /// Projected from the knowledge unit after its modifiers change.
    /// <!-- Arcane-Edit-End -->
    /// </summary>
    // Arcane-Edit-Start
    [DataField, AutoNetworkedField]
    public int Level;
    // Arcane-Edit-End

    /// <summary>
    ///     Id of the language this knowledge represents.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<LanguagePrototype> LanguageId;
}
