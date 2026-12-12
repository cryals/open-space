using Content.Trauma.Common.Knowledge.Components;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Skill modifiers contributed while this chip is installed in an active organ.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SkillChipModifiersComponent : Component
{
    /// <summary>
    /// Positive bonuses take the maximum per skill; negative values add within a category.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<EntProtoId, int> Skills = new();

    /// <summary>
    /// Resistance category shared by this chip's negative modifiers.
    /// </summary>
    [DataField]
    public SkillChipDebuffCategory DebuffCategory;
}
