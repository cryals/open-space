using Content.Shared.Explosion;
using Content.Shared.Whitelist;

namespace Content.Arcane.Shared.Body;

[RegisterComponent]
public sealed partial class OrganImplantExplodeComponent : Component
{
    [DataField(required: true)]
    public ProtoId<ExplosionPrototype> ExplosionPrototype;

    [DataField(required: true)]
    public float TotalIntensity;

    [DataField(required: true)]
    public float Slope;

    [DataField(required: true)]
    public float MaxTileIntensity;

    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public EntityWhitelist? Blacklist;

    [ViewVariables]
    public bool Triggered;
}
