using Content.Arcane.Shared.Body.Neurodocks;
using Content.Goobstation.Common.Cloning;
using Content.Shared.Body;
using Content.Shared.Cloning.Events;
using Content.Shared.Emp;
using Content.Shared.Polymorph;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Common.Wizard;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Wizard;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Knowledge;

/// <summary>
/// Owns independent brain bonus slots and recomputes chip effects from physical containers.
/// </summary>
public sealed partial class SkillModifierSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public static readonly EntProtoId[] MainSkills =
    [
        "ShootingKnowledge", "ThrowingKnowledge", "MeleeKnowledge", "MeleeWeaponKnowledge",
        "ShieldKnowledge", "SurgeryKnowledge", "FirstAidKnowledge", "EngineeringKnowledge",
    ];

    private static readonly EntProtoId NativeBasic = "LanguageTauCetiBasic";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<KnowledgeHolderComponent, ComponentStartup>(OnHolderStartup);
        SubscribeLocalEvent<KnowledgeContainerComponent, ComponentInit>(OnContainerInit);
        SubscribeLocalEvent<SkillModifiersComponent, MapInitEvent>(OnHolderInit,
            after: [typeof(InitialBodySystem), typeof(SharedKnowledgeSystem)]);
        SubscribeLocalEvent<SkillChipModifiersComponent, OrganChipInsertedEvent>(OnChipInserted);
        SubscribeLocalEvent<SkillChipModifiersComponent, OrganChipRemovedEvent>(OnChipRemoved);
        SubscribeLocalEvent<SkillModifiersComponent, OrganGotInsertedEvent>(OnOrganInserted,
            after: [typeof(SharedKnowledgeSystem), typeof(OrganChipSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, OrganGotRemovedEvent>(OnOrganRemoved,
            after: [typeof(SharedKnowledgeSystem), typeof(OrganChipSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, BorgBrainInsertedEvent>(OnBorgBrainInserted,
            after: [typeof(SharedKnowledgeSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, BorgBrainRemovedEvent>(OnBorgBrainRemoved,
            after: [typeof(SharedKnowledgeSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, CloningEvent>(OnCloned, after: [typeof(SharedKnowledgeSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, TransferredToCloneEvent>(OnCloneAccepted,
            after: [typeof(NeurodockSystem)]);
        SubscribeLocalEvent<SkillModifiersComponent, PolymorphedEvent>(OnPolymorphed,
            after: [typeof(SharedKnowledgeSystem)]);
        SubscribeLocalEvent<AfterMindSwappedEvent>(OnMindSwapped, after: [typeof(SharedWizardSystem)]);
    }

    private void OnHolderStartup(Entity<KnowledgeHolderComponent> ent, ref ComponentStartup args)
        => EnsureComp<SkillModifiersComponent>(ent);

    private void OnContainerInit(Entity<KnowledgeContainerComponent> ent, ref ComponentInit args)
        => EnsureComp<SkillModifiersComponent>(ent);

    private void OnHolderInit(Entity<SkillModifiersComponent> ent, ref MapInitEvent args)
    {
        if (_timing.ApplyingState || _knowledge.GetContainer(ent) is not { } brain || brain.Comp.Container == null)
            return;

        foreach (var id in MainSkills)
            _knowledge.EnsureKnowledge(brain, id, popup: false);

        if (HasComp<LanguageSpeakerComponent>(ent))
            _knowledge.EnsureKnowledge(brain, NativeBasic, 2, popup: false);

        RecomputeChipModifiers(ent);
    }

    private void OnChipInserted(Entity<SkillChipModifiersComponent> ent, ref OrganChipInsertedEvent args)
        => RecomputeChipModifiers(args.Body ?? args.Organ);

    private void OnChipRemoved(Entity<SkillChipModifiersComponent> ent, ref OrganChipRemovedEvent args)
        => RecomputeChipModifiers(args.Body ?? args.Organ);

    private void OnOrganInserted(Entity<SkillModifiersComponent> ent, ref OrganGotInsertedEvent args)
        => RecomputeChipModifiers(args.Target);

    private void OnOrganRemoved(Entity<SkillModifiersComponent> ent, ref OrganGotRemovedEvent args)
    {
        RecomputeChipModifiers(args.Target);
        RecomputeChipModifiers(ent);
    }

    private void OnBorgBrainInserted(Entity<SkillModifiersComponent> ent, ref BorgBrainInsertedEvent args)
        => RecomputeChipModifiers(args.Chassis);

    private void OnBorgBrainRemoved(Entity<SkillModifiersComponent> ent, ref BorgBrainRemovedEvent args)
        => RecomputeChipModifiers(ent);

    /// <summary>
    /// Replaces the current role slot, including resistance, as one operation.
    /// </summary>
    public void SetRoleBonuses(EntityUid body, Dictionary<EntProtoId, int> bonuses,
        Dictionary<SkillChipDebuffCategory, float> resistances)
    {
        if (_timing.ApplyingState || TerminatingOrDeleted(body) || _knowledge.GetContainer(body) is not { } brain || TerminatingOrDeleted(brain))
            return;

        brain.Comp.RoleBonuses = new(bonuses);
        brain.Comp.ChipDebuffResistances = new();
        foreach (var (category, resistance) in resistances)
            brain.Comp.ChipDebuffResistances[category] = Math.Clamp(resistance, 0f, 1f);
        Dirty(brain);
        RecomputeChipModifiers(body);
    }

    /// <summary>
    /// Replaces the antagonist slot without modifying the character's role or learned skills.
    /// </summary>
    public void SetAntagBonuses(EntityUid body, Dictionary<EntProtoId, int> bonuses)
    {
        if (_timing.ApplyingState || TerminatingOrDeleted(body) || _knowledge.GetContainer(body) is not { } brain || TerminatingOrDeleted(brain))
            return;

        brain.Comp.AntagBonuses = new(bonuses);
        Dirty(brain);
        RecomputeChipModifiers(body);
    }

    /// <summary>
    /// Rebuilds all chip modifiers for a body, a loose brain, or a brain installed through an MMI.
    /// </summary>
    public void RecomputeChipModifiers(EntityUid body)
    {
        if (_timing.ApplyingState || TerminatingOrDeleted(body) || _knowledge.GetContainer(body) is not { } brain || TerminatingOrDeleted(brain) || brain.Comp.Container == null)
            return;

        var organs = new HashSet<EntityUid> { brain.Owner };
        foreach (var organ in _body.GetOrgans<OrganChipContainerComponent>(body))
            organs.Add(organ.Owner);

        var positives = new Dictionary<EntProtoId, int>();
        var penalties = new Dictionary<(EntProtoId Skill, SkillChipDebuffCategory Category), int>();
        foreach (var organ in organs)
        {
            if (TryComp<EmpDisabledComponent>(organ, out var disabled) && disabled.LifeStage < ComponentLifeStage.Stopping ||
                !TryComp<OrganChipContainerComponent>(organ, out var dock) || dock.Container == null)
                continue;

            foreach (var chip in dock.Container.ContainedEntities)
            {
                if (!TryComp<SkillChipModifiersComponent>(chip, out var modifiers))
                    continue;

                foreach (var (id, value) in modifiers.Skills)
                {
                    if (value >= 0)
                        positives[id] = Math.Max(positives.GetValueOrDefault(id), value);
                    else
                    {
                        var key = (id, modifiers.DebuffCategory);
                        penalties[key] = penalties.GetValueOrDefault(key) + value;
                    }
                }
            }
        }

        var result = new Dictionary<EntProtoId, int>(positives);
        foreach (var ((skill, category), rawPenalty) in penalties)
        {
            var resistance = category == SkillChipDebuffCategory.None
                ? 0f : brain.Comp.ChipDebuffResistances.GetValueOrDefault(category);
            result[skill] = result.GetValueOrDefault(skill) - (int) MathF.Ceiling(Math.Abs(rawPenalty) * (1f - resistance));
        }
        brain.Comp.ChipBonuses = result;

        var ids = new HashSet<EntProtoId>(brain.Comp.KnowledgeDict.Keys);
        ids.UnionWith(MainSkills);
        ids.UnionWith(result.Keys);
        ids.UnionWith(brain.Comp.RoleBonuses.Keys);
        ids.UnionWith(brain.Comp.AntagBonuses.Keys);
        foreach (var id in ids)
        {
            if (_knowledge.EnsureKnowledge(brain, id, popup: false) is not { } unit)
                continue;

            var wasDormant = _knowledge.IsDormantMartialArt(unit);
            unit.Comp.TemporaryLevel = result.GetValueOrDefault(id);
            unit.Comp.RoleBonus = brain.Comp.RoleBonuses.GetValueOrDefault(id);
            unit.Comp.AntagBonus = brain.Comp.AntagBonuses.GetValueOrDefault(id);
            Dirty(unit);
            _knowledge.RefreshRetainedMartialArt(brain, unit, wasDormant);

            if (Array.IndexOf(MainSkills, id) < 0 && unit.Comp.LearnedLevel == 0 && unit.Comp.TemporaryLevel == 0 &&
                unit.Comp.EquipmentLevel == 0 && unit.Comp.RoleBonus == 0 && unit.Comp.AntagBonus == 0 &&
                unit.Comp.Experience == 0)
                _knowledge.RemoveKnowledge(brain, id);
        }
        Dirty(brain);
        var holder = brain.Comp.Holder ?? body;
        if (TryComp<LanguageSpeakerComponent>(holder, out var speaker))
            _knowledge.UpdateEntityLanguages((holder, speaker));
    }

    private void OnCloned(Entity<SkillModifiersComponent> ent, ref CloningEvent args)
    {
        if (args.Settings.ID != "CloningPod")
            return;

        // The original body may be destroyed before the player accepts the clone.
        CopyCloneKnowledge(ent.Owner, args.CloneUid);
    }

    private void OnCloneAccepted(Entity<SkillModifiersComponent> ent, ref TransferredToCloneEvent args)
        => CopyCloneKnowledge(ent.Owner, args.Cloned);

    private void CopyCloneKnowledge(EntityUid original, EntityUid clone)
    {
        if (!_net.IsServer || TerminatingOrDeleted(original) || TerminatingOrDeleted(clone) ||
            _knowledge.GetContainer(original) is not { } source || TerminatingOrDeleted(source) ||
            source.Comp.Container == null)
            return;

        var target = _knowledge.EnsureKnowledgeContainer(clone);
        CopySlots(source, target);
        ApplyLearned(target, SnapshotLearned(source));
        RecomputeChipModifiers(clone);
    }

    private void OnPolymorphed(Entity<SkillModifiersComponent> ent, ref PolymorphedEvent args)
    {
        if (_net.IsServer && ent.Owner == args.OldEntity)
            RecomputeChipModifiers(args.NewEntity);
    }

    private void OnMindSwapped(ref AfterMindSwappedEvent args)
    {
        if (!_net.IsServer || _knowledge.GetContainer(args.Performer) is not { } a ||
            _knowledge.GetContainer(args.Target) is not { } b || a.Owner == b.Owner)
            return;

        var learnedA = SnapshotLearned(a);
        var learnedB = SnapshotLearned(b);
        var artA = ActiveLearnedArt(a);
        var artB = ActiveLearnedArt(b);
        _knowledge.ChangeMartialArts(a, args.Performer, null);
        _knowledge.ChangeMartialArts(b, args.Target, null);
        (a.Comp.RoleBonuses, b.Comp.RoleBonuses) = (b.Comp.RoleBonuses, a.Comp.RoleBonuses);
        (a.Comp.AntagBonuses, b.Comp.AntagBonuses) = (b.Comp.AntagBonuses, a.Comp.AntagBonuses);
        (a.Comp.ChipDebuffResistances, b.Comp.ChipDebuffResistances) = (b.Comp.ChipDebuffResistances, a.Comp.ChipDebuffResistances);
        ApplyLearned(a, learnedB);
        ApplyLearned(b, learnedA);
        RecomputeChipModifiers(args.Performer);
        RecomputeChipModifiers(args.Target);
        SelectArt(a, args.Performer, artB);
        SelectArt(b, args.Target, artA);
    }

    private EntProtoId? ActiveLearnedArt(Entity<KnowledgeContainerComponent> brain)
        => brain.Comp.ActiveMartialArt is { } art && TryComp<KnowledgeComponent>(art, out var skill) && skill.LearnedLevel > 0
            ? Prototype(art)?.ID : null;

    private void SelectArt(Entity<KnowledgeContainerComponent> brain, EntityUid holder, EntProtoId? id)
    {
        if (id is { } prototype && _knowledge.GetKnowledge(brain, prototype) is { } art)
            _knowledge.ChangeMartialArts(brain, holder, art);
    }

    private Dictionary<EntProtoId, (int Level, int Experience)> SnapshotLearned(Entity<KnowledgeContainerComponent> brain)
    {
        var result = new Dictionary<EntProtoId, (int, int)>();
        foreach (var id in brain.Comp.KnowledgeDict.Keys)
        {
            if (_knowledge.GetKnowledge(brain, id) is { } unit)
                result[id] = (unit.Comp.LearnedLevel, unit.Comp.Experience);
        }
        return result;
    }

    private void ApplyLearned(Entity<KnowledgeContainerComponent> brain, Dictionary<EntProtoId, (int Level, int Experience)> learned)
    {
        var ids = new HashSet<EntProtoId>(brain.Comp.KnowledgeDict.Keys);
        ids.UnionWith(learned.Keys);
        foreach (var id in ids)
        {
            if (_knowledge.EnsureKnowledge(brain, id, popup: false) is not { } unit)
                continue;

            var value = learned.GetValueOrDefault(id);
            unit.Comp.LearnedLevel = value.Level;
            unit.Comp.Experience = value.Experience;
            Dirty(unit);
        }
    }

    private void CopySlots(Entity<KnowledgeContainerComponent> source, Entity<KnowledgeContainerComponent> target)
    {
        target.Comp.RoleBonuses = new(source.Comp.RoleBonuses);
        target.Comp.AntagBonuses = new(source.Comp.AntagBonuses);
        target.Comp.ChipDebuffResistances = new(source.Comp.ChipDebuffResistances);
        Dirty(target);
    }
}
