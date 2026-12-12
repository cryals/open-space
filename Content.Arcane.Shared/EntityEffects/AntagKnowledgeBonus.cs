using Content.Shared.EntityEffects;

namespace Content.Arcane.Shared.EntityEffects;

/// <summary>
/// Replaces the antagonist bonus slot of a selected character without installing a physical chip.
/// </summary>
public sealed partial class AntagKnowledgeBonus : EntityEffectBase<AntagKnowledgeBonus>
{
    /// <summary>
    /// Bonus granted independently to all eight main skills.
    /// </summary>
    [DataField]
    public int Bonus = 2;
}
