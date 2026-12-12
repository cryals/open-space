using Content.Shared.Construction.Prototypes;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.Construction.UI;

public sealed partial class ConstructionMenu
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntitySystemManager _system = default!;

    private readonly CommonKnowledgeSystem _knowledge = default!;

    // TODO: make this an event a trauma.client system injects with
    public void AddSkillRequirements(ConstructionPrototype proto)
    {
        /* // Arcane-Edit-Start
        var same = proto.Practical == null;
        */ // Arcane-Edit-End
        RecipeConstructionList.AddChild(new Label()
        {
            Text = Loc.GetString("construction-menu-requirement-theory", ("same", true)) // Arcane-Edit: Text = Loc.GetString("construction-menu-requirement-theory", ("same", same)) > Text = Loc.GetString("construction-menu-requirement-theory", ("same", true))
        });
        AddSkills(proto.Theory);

        /* // Arcane-Edit-Start
        if (proto.Practical is {} practical)
        {
            RecipeConstructionList.AddChild(new Label()
            {
                Text = Loc.GetString("construction-menu-requirement-practical")
            });
            AddSkills(practical);
        }
        */ // Arcane-Edit-End
    }

    private void AddSkills(Dictionary<EntProtoId, int> skills)
    {
        if (skills.Count == 0)
        {
            RecipeConstructionList.AddChild(new Label()
            {
                Text = Loc.GetString("construction-menu-requirement-none")
            });
        }

        foreach (var (id, amount) in skills)
        {
            // TODO: use AllSkills
            if (!_proto.Resolve(id, out var prototype) || !prototype.TryGetComponent<KnowledgeComponent>("Knowledge", out var skill))
                continue;

            var text = Loc.GetString("construction-menu-requirement-display",
                ("name", prototype.Name),
                ("amount", _knowledge.GetMasteryString(amount)));
            RecipeConstructionList.AddChild(new Label()
            {
                Text = text,
                Modulate = skill.Color
            });
        }
    }
}
