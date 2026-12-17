using Robust.Shared.Map;

namespace Content.Shared.Construction.Conditions
{
    public interface IConstructionCondition
    {
        // Arcane-Start
        /// <summary>
        /// Recheck conditions that depend on the target location immediately before initial structure construction completes.
        /// Opt in only when the condition also holds after the recipe's materials have been reserved.
        /// </summary>
        bool RecheckOnCompletion => false;
        // Arcane-End

        ConstructionGuideEntry? GenerateGuideEntry();
        bool Condition(EntityUid user, EntityCoordinates location, Direction direction);
    }
}
