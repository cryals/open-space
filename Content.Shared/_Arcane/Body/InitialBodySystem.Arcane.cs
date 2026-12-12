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
}
