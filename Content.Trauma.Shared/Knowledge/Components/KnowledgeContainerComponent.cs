// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;

namespace Content.Trauma.Common.Knowledge.Components;

/// <summary>
/// Contains knowledge entities inside with <see cref="KnowledgeComponent"/>.
/// Assigned to some physical bodies, for example brains.
/// </summary>
[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class KnowledgeContainerComponent : Component
{
    public const string ContainerId = "knowledge";

    /// <summary>
    /// The actual container that contains all knowledge entities.
    /// </summary>
    [ViewVariables]
    public Container? Container;

    /// <summary>
    /// The knowledge holder using this container.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Holder;

    /// <summary>
    /// Contains a dictionary of prototypes to knowledge entities, which are stored inside <see cref="KnowledgeContainer"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, EntityUid> KnowledgeDict = new();

    // Arcane-Start
    /// <summary>
    /// The replaceable bonus slot belonging to the current job or outfit.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> RoleBonuses = new();

    /// <summary>
    /// The independent, replaceable antagonist bonus slot.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> AntagBonuses = new();

    /// <summary>
    /// Role resistance to each category of chip penalties, from zero to one.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<SkillChipDebuffCategory, float> ChipDebuffResistances = new();

    /// <summary>
    /// Effective modifiers recomputed from currently installed physical chips.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> ChipBonuses = new();
    // Arcane-End

    /// <summary>
    /// The currently spoken language.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActiveLanguage;

    /// <summary>
    /// The currently enabled martial art.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActiveMartialArt;
}

// Arcane-Start
/// <summary>
/// A chip's penalty category. Uncategorised penalties cannot be resisted.
/// </summary>
[Serializable, NetSerializable]
public enum SkillChipDebuffCategory : byte
{
    None,
    Medical,
    Engineering,
    Combat,
}
// Arcane-End
