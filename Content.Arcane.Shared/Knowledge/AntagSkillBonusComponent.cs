namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// An antagonist mind role's replacement bonus slot. Zombification roles do not carry this component.
/// </summary>
[RegisterComponent]
public sealed partial class AntagSkillBonusComponent : Component
{
    /// <summary>
    /// Bonus applied independently to each of the eight main skills.
    /// </summary>
    [DataField]
    public int Bonus = 1;
}
