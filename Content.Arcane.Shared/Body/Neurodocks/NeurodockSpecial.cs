using Content.Shared.Roles;

namespace Content.Arcane.Shared.Body.Neurodocks;

public sealed partial class NeurodockSpecial : JobSpecial
{
    [DataField(required: true)]
    public EntProtoId<NeurodockComponent> Prototype;

    public override void AfterEquip(EntityUid mob)
        => IoCManager.Resolve<IEntityManager>().System<NeurodockSystem>().SetStartingDock(mob, Prototype);
}
