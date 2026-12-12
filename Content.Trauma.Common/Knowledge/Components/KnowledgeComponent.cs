// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Knowledge.Prototypes;

namespace Content.Trauma.Common.Knowledge.Components;

/// <summary>
/// Stores information about a set of knowledge units, assigned
/// to a dummy entity that is parented to some entity with <see cref="KnowledgeContainerComponent"/>, usually a brain.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, EntityCategory("Knowledge")]
public sealed partial class KnowledgeComponent : Component
{
    // Arcane-Start
    public const int MinSkillLevel = 0;
    public const int MaxSkillLevel = 5;
    public const int NeutralSkillLevel = 2;
    public const int CharacterPointLimit = 2;

    /// <summary>
    /// Maximum proficiency for this knowledge; languages use two levels.
    /// </summary>
    [DataField]
    public int MaxLevel = MaxSkillLevel;
    // Arcane-End

    /// <summary>
    /// Category of that knowledge.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<KnowledgeCategoryPrototype> Category;

    /// <summary>
    /// Current learned level of this knowledge from zero to its maximum. <!-- Arcane-Edit: 0-100 > bounded levels -->
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public int LearnedLevel;

    /// <summary>
    /// Current Stored experience.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Experience;

    /// <summary>
    /// Experience required to reach the next learned level. <!-- Arcane-Edit: random roll > next level -->
    /// </summary>
    // Arcane-Edit-Start
    public int ExperienceCost => ExperienceThreshold(LearnedLevel);

    public static int ExperienceThreshold(int level) => level switch
    {
        0 => 40,
        1 => 60,
        2 => 90,
        3 => 135,
        _ => 200,
    };
    // Arcane-Edit-End

    /// <summary>
    /// If true, this knowledge will become permanent, unless a system removes them forcefully.
    /// Used only for debug or admin abuse.
    /// </summary>
    [DataField]
    public bool Unremoveable;

    /// <summary>
    /// If true, the knowledge won't get displayed in the Memory tab of the character menu.
    /// </summary>
    [DataField]
    public bool Hidden;

    /// <summary>
    /// Color of the sidebar in the character UI.
    /// </summary>
    [DataField]
    public Color Color = Color.White;

    /// <summary>
    /// Sprite to display in the character UI.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Sprite;

    /// <summary>
    /// Temporary levels that are granted by certain equipment and skillchips.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int TemporaryLevel;

    // Arcane-Start
    /// <summary>
    /// Modifiers from worn equipment and borg chassis, independent of physical chips.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int EquipmentLevel;

    /// <summary>
    /// The current role's bonus, projected from the knowledge container.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int RoleBonus;

    /// <summary>
    /// The current antagonist's bonus, projected from the knowledge container.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int AntagBonus;
    // Arcane-End

    /// <summary>
    /// The combined learned + temporary levels.
    /// </summary>
    [ViewVariables]
    public int NetLevel => Math.Clamp(LearnedLevel + RoleBonus + AntagBonus + TemporaryLevel + EquipmentLevel, MinSkillLevel, MaxLevel); // Arcane-Edit: learned + temporary, 0..100 > independent bonuses, bounded levels

    /// <summary>
    /// Temporary experience boosts that are granted by certain equipment.
    /// </summary>
    [DataField]
    public int BonusExperience;

    /// <summary>
    /// Stores the next time this component will allow gaining XP.
    /// </summary>
    [DataField, AutoNetworkedField] // Arcane-Edit: [DataField] > [DataField, AutoNetworkedField]
    public TimeSpan TimeToNextExperience = TimeSpan.Zero;

    /// <summary>
    /// Stores what should be used to calculate the next xp timestamp.
    /// </summary>
    [DataField]
    public TimeSpan TimeBetweenExperience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Array of point costs for each mastery level, including 0.
    /// There are 5 of them total by default, removing will decrease the max mastery you can buy.
    /// If this is null, you can't opt in to this knowledge.
    /// </summary>
    [DataField(required: true)]
    public int[]? Costs = null;

    /// <summary>
    /// Determines if the skill can be learned by doing or if it needs formal training.
    /// </summary>
    [DataField]
    public bool Complex = false;
}
