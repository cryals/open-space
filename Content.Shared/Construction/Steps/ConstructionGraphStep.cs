using Content.Shared.Examine;
using Robust.Shared.Prototypes; // Arcane

namespace Content.Shared.Construction.Steps
{
    [Serializable]
    [ImplicitDataDefinitionForInheritors]
    public abstract partial class ConstructionGraphStep
    {
        [DataField("completed", serverOnly: true)] private IGraphAction[] _completed = Array.Empty<IGraphAction>();

        [DataField("doAfter")] public float DoAfter { get; private set; }

        // Arcane-Start
        /// <summary>
        /// Minimum effective skill levels required from the actor at the start and end of this step.
        /// </summary>
        [DataField("skills")]
        public Dictionary<EntProtoId, int> SkillRequirements = new();

        // Arcane-End
        public IReadOnlyList<IGraphAction> Completed => _completed;

        public abstract void DoExamine(ExaminedEvent examinedEvent);
        public abstract ConstructionGuideEntry GenerateGuideEntry();
    }
}
