using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public sealed partial class InitialBodySystem
{
    /// <summary>
    /// Adds an optional initial organ before MapInit without replacing inherited anatomy.
    /// The same template is subsequently used by body restoration.
    /// </summary>
    public bool TryAddInitialOrgan(Entity<InitialBodyComponent?> body,
        [ForbidLiteral] ProtoId<OrganCategoryPrototype> category,
        [ForbidLiteral] EntProtoId<OrganComponent> prototype)
    {
        return Resolve(body.Owner, ref body.Comp, false) && body.Comp.Organs.TryAdd(category, prototype);
    }

    private void PrepareOptionalHumanTailTemplate(Entity<InitialBodyComponent> body)
    {
        if (!HasComp<OptionalHumanTailComponent>(body))
            return;

        if (!TryComp<HumanoidProfileComponent>(body, out var profile) || profile.Species != HumanoidCharacterProfile.DefaultSpecies)
        {
            // MobDwarf inherits MobHuman but keeps its own initial anatomy.
            RemComp<OptionalHumanTailComponent>(body);
            return;
        }

        // Do not change the prototype used by the character editor or other bodies.
        body.Comp.Organs = new(body.Comp.Organs);
        body.Comp.Organs.Remove(OptionalHumanTailComponent.Category);
    }
}

/// <summary>Raised on the body after the initial-organ restore path successfully inserts a replacement.</summary>
[ByRefEvent]
public readonly record struct InitialOrganRestoredEvent(Entity<OrganComponent> Organ);
