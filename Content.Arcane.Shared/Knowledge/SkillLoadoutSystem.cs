using Content.Arcane.Shared.Body.Neurodocks;
using Content.Shared.Body;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Applies a spawn profile after its body and knowledge container are available.
/// </summary>
public sealed partial class SkillLoadoutSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SkillModifierSystem _modifiers = default!;
    [Dependency] private OrganChipSystem _chips = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SkillLoadoutComponent, MapInitEvent>(OnInit,
            after: [typeof(InitialBodySystem), typeof(SharedKnowledgeSystem)]);
    }

    private void OnInit(Entity<SkillLoadoutComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer)
            return;

        if (ent.Comp.RoleBonuses is { } role)
            _modifiers.SetRoleBonuses(ent, role, ent.Comp.ChipPenaltyImmunity);
        if (ent.Comp.AntagBonuses is { } antag)
            _modifiers.SetAntagBonuses(ent, antag);
        if (ent.Comp.Neurodock is { } dock)
            EntityManager.System<NeurodockSystem>().SetStartingDock(ent, dock);
        foreach (var chip in ent.Comp.Chips)
            _chips.InstallChip(ent, chip);
    }
}
