// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Cloning;
using Content.Trauma.Shared.Language.Systems;
using Content.Shared.Body;
using Content.Shared.Mind.Components;
using Content.Shared.Polymorph;
/* // Arcane-Edit-Start
using Content.Shared.Random.Helpers;
*/ // Arcane-Edit-End
using Content.Shared.Whitelist;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Prototypes;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Shared.MartialArts.Components;
using Content.Trauma.Shared.Mobs;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
// Arcane-Start
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Borgs;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// This handles all knowledge related entities.
/// </summary>
public abstract partial class SharedKnowledgeSystem : CommonKnowledgeSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] protected IConfigurationManager _cfg = default!;
    [Dependency] protected IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] protected ISharedPlayerManager _player = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedLanguageSystem _language = default!;
    [Dependency] private EntityQuery<AwakeMobComponent> _awakeQuery = default!;
    [Dependency] private EntityQuery<KnowledgeComponent> _query = default!;
    [Dependency] private EntityQuery<KnowledgeContainerComponent> _containerQuery = default!;
    [Dependency] private EntityQuery<KnowledgeHolderComponent> _holderQuery = default!;

    /// <summary>
    /// Every knowledge prototype and its data.
    /// </summary>
    public Dictionary<EntProtoId, KnowledgeComponent> AllKnowledges = new();
    /* // Arcane-Edit-Start
    public static readonly string[] MasteryNames = [
        "Unskilled",
        "Average",
        "Advanced",
        "Expert",
        "Master"
    ];
    */ // Arcane-Edit-End
    /// <summary>
    /// When knowledge is disabled only these skills can be added.
    /// </summary>
    public static readonly EntityWhitelist DisabledSkillWhitelist = new()
    {
        Components =
        [
            "LanguageKnowledge",
            "MartialArtsKnowledge"
        ]
    };

    private const int PracticeExperienceMultiplier = 2; // Arcane

    public bool SkillsEnabled;
    private bool _skillGain;
    /* // Arcane-Edit-Start
    private TimeSpan _nextUpdate;
    private TimeSpan _updateDelay = TimeSpan.FromSeconds(1);
    private float _learnChance = 0.2f;
    */ // Arcane-Edit-End

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        InitializeMartialArts();
        InitializeLanguage();
        InitializeOnWear();
        // Arcane-Start
        SubscribeLocalEvent<KnowledgeHolderComponent, EntInsertedIntoContainerMessage>(OnMmiBrainInserted, after: [typeof(SharedBorgSystem)]);
        SubscribeLocalEvent<KnowledgeHolderComponent, EntRemovedFromContainerMessage>(OnMmiBrainRemoved, after: [typeof(SharedBorgSystem)]);
        // Arcane-End

        Subs.CVar(_cfg, TraumaCVars.SkillsEnabled, x => SkillsEnabled = x, true);
        Subs.CVar(_cfg, TraumaCVars.SkillGain, x => _skillGain = x, true);

        LoadSkillPrototypes();
    /* // Arcane-Edit-Start
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_skillGain || _timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + _updateDelay;

        // client only predicts rolling for itself
        if (_player.LocalEntity is {} player)
        {
            UpdateHolder(player);
            return;
        }

        var query = EntityQueryEnumerator<KnowledgeHolderComponent>();
        while (query.MoveNext(out var ent, out _))
        {
            UpdateHolder(ent);
        }
    }

    private void UpdateHolder(EntityUid ent)
    {
        if (TryGetAllKnowledgeUnits(ent) is not { } knowledgeUnits)
            return;

        foreach (var knowledgeUnit in knowledgeUnits)
        {
            if (RollForLevelUp(knowledgeUnit, ent))
                return;
        }
    */ // Arcane-Edit-End
    }

    [SubscribeLocalEvent]
    private void OnContainerStartup(Entity<KnowledgeContainerComponent> ent, ref ComponentStartup args)
    {
        EnsureContainer(ent);
    }

    [SubscribeLocalEvent]
    private void OnContainerShutdown(Entity<KnowledgeContainerComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Container is { } container)
            _container.ShutdownContainer(container);
    }

    protected void LinkContainer(EntityUid target, Entity<KnowledgeContainerComponent> ent)
    {
        // its all networked
        if (_timing.ApplyingState)
            return;

        var holder = EnsureComp<KnowledgeHolderComponent>(target);
        if (holder.KnowledgeEntity == ent.Owner)
            return; // no change
        // Arcane-Start

        if (ent.Comp.Holder is { } previous && previous != target)
            UnlinkContainer(previous, ent);

        // A returning brain replaces knowledge temporarily stored on its body.
        if (ent.Owner != target && holder.KnowledgeEntity == target &&
            _containerQuery.TryComp(target, out var temporary))
            UnlinkContainer(target, (target, temporary));
        // Arcane-End

        DebugTools.Assert(ent.Comp.Holder == null,
            $"Tried to link {ToPrettyString(target)} to {ToPrettyString(ent)} but it was already linked to another holder {ToPrettyString(ent.Comp.Holder)}!");
        DebugTools.Assert(holder.KnowledgeEntity == null,
            $"Tried to link {ToPrettyString(target)} to {ToPrettyString(ent)} but it was already linked to another container {ToPrettyString(holder.KnowledgeEntity)}!");

        holder.KnowledgeEntity = ent;
        Dirty(target, holder);
        ent.Comp.Holder = target;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.Holder));
    }

    private void UnlinkContainer(EntityUid target, Entity<KnowledgeContainerComponent> ent)
    {
        // its all networked
        if (_timing.ApplyingState ||
            !_holderQuery.TryComp(target, out var holder) ||
            holder.KnowledgeEntity == null) // already unlinked
            return;

        DebugTools.Assert(ent.Comp.Holder == target,
            $"Tried to unlink {ToPrettyString(target)} from {ToPrettyString(ent)} but it was linked to a different holder {ToPrettyString(ent.Comp.Holder)}!");
        DebugTools.Assert(holder.KnowledgeEntity == ent.Owner,
            $"Tried to unlink {ToPrettyString(target)} from {ToPrettyString(ent)} but it was linked to a different container {ToPrettyString(holder.KnowledgeEntity)}!");

        holder.KnowledgeEntity = null;
        Dirty(target, holder);
        ent.Comp.Holder = null;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.Holder));
    }

    [SubscribeLocalEvent]
    private void OnOrganInserted(Entity<KnowledgeContainerComponent> ent, ref OrganGotInsertedEvent args)
    {
        LinkContainer(args.Target, ent);
    }

    [SubscribeLocalEvent]
    private void OnOrganRemoved(Entity<KnowledgeContainerComponent> ent, ref OrganGotRemovedEvent args)
    {
        UnlinkContainer(args.Target, ent);
    }

    [SubscribeLocalEvent]
    private void OnBorgBrainInserted(Entity<KnowledgeContainerComponent> ent, ref BorgBrainInsertedEvent args)
    {
        LinkContainer(args.Chassis, ent);
    }

    [SubscribeLocalEvent]
    private void OnBorgBrainRemoved(Entity<KnowledgeContainerComponent> ent, ref BorgBrainRemovedEvent args)
    {
        UnlinkContainer(args.Chassis, ent);
        // Arcane-Start
        if (TryComp<MMIComponent>(Transform(ent).ParentUid, out _))
            LinkContainer(Transform(ent).ParentUid, ent);
        // Arcane-End
    }

    private void OnMmiBrainInserted(Entity<KnowledgeHolderComponent> ent, ref EntInsertedIntoContainerMessage args) // Arcane-Edit
    {
        // Arcane-Edit-Start
        if (_timing.ApplyingState || !TryComp<MMIComponent>(ent, out var mmi) || args.Container.ID != mmi.BrainSlotId ||
            !_containerQuery.TryComp(args.Entity, out var brain))
            return;

        if (brain.Holder == null)
            LinkContainer(ent, (args.Entity, brain));
        RefreshBorgLanguages(ent);
    }

    private void OnMmiBrainRemoved(Entity<KnowledgeHolderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState || !TryComp<MMIComponent>(ent, out var mmi) || args.Container.ID != mmi.BrainSlotId ||
            !_containerQuery.TryComp(args.Entity, out var brain))
            return;

        UnlinkContainer(ent, (args.Entity, brain));
        RefreshBorgLanguages(ent);
        // Arcane-Edit-End
    }

    [SubscribeLocalEvent]
    private void OnPolymorphed(Entity<KnowledgeHolderComponent> ent, ref PolymorphedEvent args)
    {
        if (ent.Owner == args.OldEntity)
            TransferKnowledge(ent, args.NewEntity);
    }

    [SubscribeLocalEvent]
    private void OnMindAdded(Entity<KnowledgeHolderComponent> ent, ref MindAddedMessage args)
    {
        // all player-controlled mobs can use knowledge
        // carps learning how to cook..?
        EnsureKnowledgeContainer(ent);
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            LoadSkillPrototypes();
    }

    private void LoadSkillPrototypes()
    {
        AllKnowledges.Clear();
        var name = Factory.GetComponentName<KnowledgeComponent>();
        foreach (var proto in ProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            // TODO: replace with TryComp after engine update
            if (!proto.TryGetComponent<KnowledgeComponent>(name, out var comp))
                continue;

            AllKnowledges[proto.ID] = comp;
        }
    }

    /// <summary>
    /// Attempts to transfer all knowledge from one entity (container or holder) to another (holder).
    /// </summary>
    public void TransferKnowledge(EntityUid ent, EntityUid otherHolder)
    {
        if (TryGetAllKnowledgeUnits(ent) is not { } found)
            return;

        var mobContainer = EnsureKnowledgeContainer(otherHolder);
        if (mobContainer.Comp.Container is not { } container || GetContainer(ent)?.Owner == mobContainer.Owner) // Arcane-Edit: if (mobContainer.Comp.Container is not { } container) > if (mobContainer.Comp.Container is not { } container || GetContainer(ent)?.Owner == mobContainer.Owner)
            return;
        // Arcane-Start

        // The new body's native units must not remain beside the transferred units.
        foreach (var id in new List<EntProtoId>(mobContainer.Comp.KnowledgeDict.Keys))
            RemoveKnowledge(mobContainer, id, force: true);

        var activeArt = GetContainer(ent)?.Comp.ActiveMartialArt;
        if (GetContainer(ent) is { } source)
        {
            mobContainer.Comp.RoleBonuses = new(source.Comp.RoleBonuses);
            mobContainer.Comp.AntagBonuses = new(source.Comp.AntagBonuses);
            mobContainer.Comp.ChipDebuffResistances = new(source.Comp.ChipDebuffResistances);
            source.Comp.RoleBonuses.Clear();
            source.Comp.AntagBonuses.Clear();
            source.Comp.ChipDebuffResistances.Clear();
            Dirty(source);
        }
        // Arcane-End

        foreach (var knowledgeEnt in found)
        {
            // Arcane-Start
            knowledgeEnt.Comp.TemporaryLevel = 0;
            knowledgeEnt.Comp.EquipmentLevel = 0;
            Dirty(knowledgeEnt);
            // Arcane-End
            _container.Insert(knowledgeEnt.Owner, container);
            var protoId = Prototype(knowledgeEnt)?.ID;
            if (protoId is { } id)
                mobContainer.Comp.KnowledgeDict[id] = knowledgeEnt.Owner;
        }
        Dirty(mobContainer); // Arcane
        ClearKnowledge(ent, false);
        // Arcane-Start
        if (activeArt is { } selected)
            ChangeMartialArts(mobContainer, otherHolder, selected);
        // Arcane-End
    }

    /// <summary>
    /// Shows a skill popup to a user, respecting the popup cooldown.
    /// Can be called from server, client or both.
    /// Can be hidden by client skill popups setting.
    /// </summary>
    public void SkillPopup(string popup, EntityUid user)
    {
        var ev = new SkillPopupEvent(popup);
        if (_net.IsServer)
            RaiseNetworkEvent(ev, user);
        else if (_player.LocalEntity == user && _timing.IsFirstTimePredicted)
            RaiseLocalEvent(ev);
    }

    public void AddExperience(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int xp, int levelCap = KnowledgeComponent.MaxSkillLevel, bool popup = true) // Arcane-Edit
    {
        if (!_skillGain || _timing.ApplyingState || ent.Comp.Holder is not { } holder) // Arcane-Edit: if (!_skillGain) > if (!_skillGain || _timing.ApplyingState || ent.Comp.Holder is not { } holder)
            return;

        // Arcane-Edit-Start
        var unit = GetKnowledge(ent, id);
        if (unit == null)
        // Arcane-Edit-End
        {
            if (!AllKnowledges.TryGetValue(id, out var prototype) || prototype.Complex) // Arcane-Edit
                return;

            unit = EnsureKnowledge(ent, id, popup: popup); // Arcane-Edit
        }

        // Arcane-Edit-Start
        if (unit is { } skill)
            AddExperience(skill.AsNullable(), holder, xp, levelCap);
        // Arcane-Edit-End
    }

    public void AddExperience(Entity<KnowledgeComponent?> ent, EntityUid target, int added, int limit = KnowledgeComponent.MaxSkillLevel, bool practice = true) // Arcane-Edit
    {
        if (!_skillGain || _timing.ApplyingState || added <= 0 || !_query.Resolve(ent, ref ent.Comp)) // Arcane-Edit: if (!_skillGain || !_query.Resolve(ent, ref ent.Comp)) > if (!_skillGain || _timing.ApplyingState || added <= 0 || !_query.Resolve(ent, ref ent.Comp))
            return;

        var cap = limit < 0 ? ent.Comp.MaxLevel : Math.Min(limit, ent.Comp.MaxLevel); // Arcane
        var now = _timing.CurTime;
        if (now < ent.Comp.TimeToNextExperience || ent.Comp.LearnedLevel >= cap) // Arcane-Edit: if (now < ent.Comp.TimeToNextExperience || ent.Comp.LearnedLevel >= Math.Min(limit, 100)) > if (now < ent.Comp.TimeToNextExperience || ent.Comp.LearnedLevel >= cap)
            return;

        ent.Comp.TimeToNextExperience = now + ent.Comp.TimeBetweenExperience;
        // Arcane-Edit-Start
        ent.Comp.Experience += (practice ? added * PracticeExperienceMultiplier : added) + ent.Comp.BonusExperience;
        ProcessExperience((ent, ent.Comp), target, cap);
        // Arcane-Edit-End
        Dirty(ent);

        // Arcane-Edit-Start
        var update = new UpdateExperienceEvent();
        RaiseLocalEvent(target, ref update);
        // Arcane-Edit-End
    }

    /// <summary>
    /// Consumes deterministic level thresholds without exceeding the source's learning cap. <!-- Arcane-Edit -->
    /// </summary>
    public void ProcessExperience(Entity<KnowledgeComponent> ent, EntityUid target, int cap) // Arcane-Edit: public bool RollForLevelUp(Entity<KnowledgeComponent> ent, EntityUid target) > public void ProcessExperience(Entity<KnowledgeComponent> ent, EntityUid target, int cap)
    {
        // Arcane-Edit-Start
        var previous = ent.Comp.LearnedLevel;
        while (ent.Comp.LearnedLevel < cap && ent.Comp.Experience >= ent.Comp.ExperienceCost)
        // Arcane-Edit-End
        {
            // Arcane-Edit-Start
            ent.Comp.Experience -= ent.Comp.ExperienceCost;
            ent.Comp.LearnedLevel++;
            // Arcane-Edit-End
        }

        // Arcane-Edit-Start
        // Books cannot bank experience past their cap for a later practice action.
        if (ent.Comp.LearnedLevel >= cap)
            ent.Comp.Experience = 0;
        // Arcane-Edit-End

        // Arcane-Edit-Start
        if (previous != ent.Comp.LearnedLevel)
            SkillPopup(Loc.GetString("knowledge-level-up-popup", ("knowledge", Name(ent)), ("mastery", ent.Comp.LearnedLevel)), target);
        // Arcane-Edit-End
    }

    public (ProtoId<KnowledgeCategoryPrototype> Category, KnowledgeInfo Info) GetKnowledgeInfo(Entity<KnowledgeComponent> ent)
    {
        var meta = MetaData(ent);
        var name = meta.EntityName;
        var desc = meta.EntityDescription;
        // Arcane-Edit-Start: the UI formats a level once per changed row
        var knowledgeInfo = new KnowledgeInfo(name, desc, ent.Comp.Color, ent.Comp.Sprite, ent.Comp.LearnedLevel, ent.Comp.NetLevel, ent.Comp.Experience, ent.Comp.ExperienceCost, meta.EntityPrototype?.ID ?? name, ent.Comp.RoleBonus, ent.Comp.AntagBonus, ent.Comp.TemporaryLevel, ent.Comp.EquipmentLevel, ent.Comp.MaxLevel);
        // Arcane-Edit-End
        // TODO: make this an event raised on ent
        if (_langQuery.TryComp(ent, out var languageKnowledge))
        {
            // Arcane-Edit-Start
            var locKey = ent.Comp.NetLevel switch
            {
                0 => "knowledge-language-unknown",
                1 => "knowledge-language-understands",
                _ => "knowledge-language-speaks-understands",
            };
            // Arcane-Edit-End

            knowledgeInfo.Name = Loc.GetString(locKey, ("language", name));
        }
        else if (TryComp<MartialArtsKnowledgeComponent>(ent, out var martialKnowledge))
        {
            knowledgeInfo.Name = Loc.GetString("knowledge-martial-arts-name", ("name", name));
        }
        else
        {
            knowledgeInfo.Name = name;
        }
        return (ent.Comp.Category, knowledgeInfo);
    }

    /// <summary>
    /// Increase a knowledge unit's level for a target entity.
    /// This sets the level to max(current, new), NOT adding.
    /// If it does not exist it will be created.
    /// </summary>
    /// <returns>
    /// Null if spawning it fails.
    /// </returns>
    public Entity<KnowledgeComponent>? EnsureKnowledge(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int level = 0, bool popup = true)
    {
        if (!SkillsEnabled && _whitelist.IsWhitelistFail(DisabledSkillWhitelist, id))
            return null; // no crafting etc skills when disabled

        if (GetKnowledge(ent, id) is { } existing)
        {
            if (existing.Comp.LearnedLevel < level)
            {
                existing.Comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, existing.Comp.MaxLevel); // Arcane-Edit: existing.Comp.LearnedLevel = level; > existing.Comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, existing.Comp.MaxLevel);
                Dirty(existing, existing.Comp);
                // Arcane-Start
                if (_langQuery.HasComp(existing) && ent.Comp.Holder is { } speaker)
                    RefreshBorgLanguages(speaker);
                // Arcane-End
            }
            return existing;
        }

        PredictedTrySpawnInContainer(id, ent.Owner, KnowledgeContainerComponent.ContainerId, out var spawned);
        if (spawned is not { } unit)
        {
            Log.Error($"Failed to spawn knowledge {id} for {ToPrettyString(ent)}!");
            return null;
        }

        var comp = _query.Comp(unit);
        comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, comp.MaxLevel); // Arcane-Edit: comp.LearnedLevel = level; > comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, comp.MaxLevel);
        Dirty(unit, comp);

        ent.Comp.KnowledgeDict[id] = unit;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));

        if (ent.Comp.Holder is not { } holder)
            return (unit, comp); // added knowledge to a loose brain...

        var ev = new KnowledgeAddedEvent(ent, holder);
        RaiseLocalEvent(unit, ref ev);

        if (popup)
        {
            var msg = Loc.GetString("knowledge-unit-learned-popup", ("knowledge", Name(unit)));
            SkillPopup(msg, holder);
        }
        return (unit, comp);
    }

    /// <summary>
    /// Raises a skill's mastery level by some number.
    /// Adds the skill if it's missing.
    /// </summary>
    public Entity<KnowledgeComponent>? RaiseMastery(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int mastery, bool popup = true)
    {
        if (EnsureKnowledge(ent, id, popup: popup) is not { } unit)
            return null;

        mastery += GetMastery(unit.Comp.LearnedLevel);
        var level = GetInverseMastery(mastery);
        unit.Comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, unit.Comp.MaxLevel); // Arcane-Edit: unit.Comp.LearnedLevel = Math.Min(level, 100); > unit.Comp.LearnedLevel = Math.Clamp(level, KnowledgeComponent.MinSkillLevel, unit.Comp.MaxLevel);
        Dirty(unit);
        return unit;
    }

    /// <summary>
    /// Adds a list of knowledge units to a knowledge container.
    /// </summary>
    public void AddKnowledgeUnits(EntityUid target, Dictionary<EntProtoId, int> knowledgeList, bool popup = false)
    {
        if (GetContainer(target) is not { } ent)
            return;

        foreach (var (id, level) in knowledgeList)
        {
            EnsureKnowledge(ent, id, level, popup);
        }

        var updateEv = new UpdateExperienceEvent();
        RaiseLocalEvent(target, ref updateEv);
    }

    /// <summary>
    /// Removes a knowledge unit from a container. Will not remove a knowledge unit if it's marked as unremoveable,
    /// unless force parameter is true.
    /// </summary>
    public EntityUid? RemoveKnowledge(EntityUid target, [ForbidLiteral] EntProtoId id, bool force = false)
    {
        if (_timing.ApplyingState || // containers and KnowledgeDict are networked, state handling doesnt need to do anything
            GetContainer(target) is not { } ent ||
            ent.Comp.Container is not { } container ||
            GetKnowledge(ent, id) is not { } unit ||
            unit.Comp.Unremoveable && !force ||
            !_container.Remove(unit.Owner, container, reparent: false, force: force))
            return null;

        ent.Comp.KnowledgeDict.Remove(id);
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));

        // Arcane-Edit-Start: A loose borg brain can lose temporary chassis knowledge.
        if (ent.Comp.Holder is { } holder)
        {
            var ev = new KnowledgeRemovedEvent(ent, holder);
            RaiseLocalEvent(unit, ref ev);
            SkillPopup(Loc.GetString("knowledge-unit-forgotten-popup", ("knowledge", Name(unit))), holder);
        }
        else if (ent.Comp.ActiveMartialArt == unit.Owner)
        {
            ent.Comp.ActiveMartialArt = null;
            DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.ActiveMartialArt));
        }
        // Arcane-Edit-End

        QueueDel(unit);

        return target;
    }

    /// <summary>
    /// Gets a knowledge unit based on its entity prototype ID.
    /// </summary>
    /// <returns>
    /// Null if the target is not a knowledge container, or if knowledge unit wasn't found.
    /// </returns>
    public override Entity<KnowledgeComponent>? GetKnowledge(EntityUid target, [ForbidLiteral] EntProtoId id)
        => GetContainer(target) is { } ent
            ? GetKnowledge(ent, id)
            : null;

    /// <summary>
    /// Get the net level of knowledge an entity has for an ID, defaulting to 0 if missing.
    /// </summary>
    public int GetKnowledgeLevel(EntityUid target, [ForbidLiteral] EntProtoId id)
        => GetContainer(target) is { } ent
            ? GetKnowledge(ent, id)?.Comp.NetLevel ?? 0
            : 0;

    public Entity<KnowledgeComponent>? GetKnowledge(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id)
        => ent.Comp.KnowledgeDict.TryGetValue(id, out var unit) && _query.TryComp(unit, out var comp)
            ? (unit, comp)
            : null;

    /// <summary>
    /// Returns all knowledge units inside the container component.
    /// </summary>
    public List<Entity<KnowledgeComponent>>? TryGetAllKnowledgeUnits(EntityUid target)
    {
        if (GetContainer(target) is not { } ent)
            return null;

        var found = new List<Entity<KnowledgeComponent>>();
        foreach (var unit in ent.Comp.KnowledgeDict.Values)
        {
            if (_query.TryComp(unit, out var comp))
                found.Add((unit, comp));
        }

        return found;
    }

    /// <summary>
    /// Returns the first knowledge entity of the target that has a given component.
    /// </summary>
    public EntityUid? HasKnowledgeComp<T>(EntityUid target) where T : IComponent
    {
        if (GetContainer(target)?.Comp.Container is not { } container)
            return null;

        var query = GetEntityQuery<T>();
        foreach (var knowledge in container.ContainedEntities)
        {
            if (query.HasComp(knowledge))
                return target;
        }

        return null;
    }

    /// <summary>
    /// Returns all knowledge entities that have a required component.
    /// </summary>
    public List<Entity<T, KnowledgeComponent>>? GetKnowledgeWith<T>(EntityUid target) where T : IComponent
    {
        if (GetContainer(target)?.Comp.Container is not { } container)
            return null;

        var knowledgeEnts = new List<Entity<T, KnowledgeComponent>>();
        var query = GetEntityQuery<T>();
        foreach (var knowledge in container.ContainedEntities)
        {
            if (!_query.TryComp(knowledge, out var knowledgeComp))
                continue;

            if (query.TryComp(knowledge, out var comp))
                knowledgeEnts.Add((knowledge, comp, knowledgeComp));
        }

        return knowledgeEnts;
    }

    /// <summary>
    /// Returns true if an entity is a knowldge holder, regardless of having a container set.
    /// </summary>
    public bool IsHolder(EntityUid target)
        => _holderQuery.HasComp(target);

    public override void ClearKnowledge(EntityUid target, bool deleteAll)
    {
        if (GetContainer(target) is not { } ent)
            return;

        ent.Comp.KnowledgeDict.Clear();
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));
        ChangeMartialArts(ent, target, null);
        ChangeLanguage(ent, null);
        if (deleteAll && ent.Comp.Container is { } container)
        {
            foreach (var entity in container.ContainedEntities)
            {
                QueueDel(entity);
            }
        }
    }

    /// <summary>
    /// Get the knowledge container (brain) of a potential knowledge holder (mob, borg, etc or a brain)
    /// </summary>
    public Entity<KnowledgeContainerComponent>? GetContainer(EntityUid uid)
    {
        // Arcane-Start
        if (TryComp<MMIComponent>(uid, out var mmi) && mmi.BrainSlot.ContainerSlot?.ContainedEntity is { } brain &&
            _containerQuery.TryComp(brain, out var brainKnowledge))
            return (brain, brainKnowledge);

        // A body's temporary fallback must not mask its linked brain.
        if (_holderQuery.CompOrNull(uid)?.KnowledgeEntity is { } linkedUid && linkedUid != uid &&
            !TerminatingOrDeleted(linkedUid) && _containerQuery.TryComp(linkedUid, out var linkedKnowledge))
            return (linkedUid, linkedKnowledge);

        // Arcane-End
        // if called with a brain, return itself
        if (_containerQuery.TryComp(uid, out var comp))
            return (uid, comp);

        // otherwise try use the cached brain
        if (_holderQuery.CompOrNull(uid)?.KnowledgeEntity is not { } ent || TerminatingOrDeleted(ent))
            return null;

        if (_containerQuery.TryComp(ent, out var container))
            return (ent, container);

        Log.Error($"Knowledge entity {ToPrettyString(ent)} of holder {ToPrettyString(uid)} did not have KnowledgeContainerComponent!");
        return null;
    }

    /// <summary>
    /// Relays an event to all knowledge entities a mob has.
    /// Does nothing if the mob is asleep or crit/dead.
    /// </summary>
    public void RelayEvent<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (!_awakeQuery.HasComp(ent) || GetContainer(ent)?.Comp.Container is not { } container)
            return;

        foreach (var unit in container.ContainedEntities)
        {
            RaiseLocalEvent(unit, ref args);
        }
    }

    /// <summary>
    /// Relays an event to all non-martial arts knowledges a mob has.
    /// It also relays it to the active martial art, but not any inactive oens.
    /// </summary>
    public void RelayActiveEvent<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (!_awakeQuery.HasComp(ent) || GetContainer(ent) is not {} brain || brain.Comp.Container is not {} container)
            return;

        foreach (var unit in container.ContainedEntities)
        {
            // dont relay to inactive martial arts
            if (_artQuery.HasComp(unit) && unit != brain.Comp.ActiveMartialArt)
                continue;

            RaiseLocalEvent(unit, ref args);
        }
    }

    public void RelayMartialArt<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (_awakeQuery.HasComp(ent) && GetActiveMartialArt(ent) is {} skill)
            RaiseLocalEvent(skill, ref args);
    }

    public override Dictionary<EntProtoId, int> GetSkillMasteries(EntityUid target)
    {
        var skills = new Dictionary<EntProtoId, int>();
        if (GetContainer(target) is not {} brain)
            return skills;

        foreach (var (id, unit) in brain.Comp.KnowledgeDict)
        {
            skills[id] = GetMastery(unit);
        }
        return skills;
    }

    public string GetMasteryString(Entity<KnowledgeComponent> ent)
        => GetMasteryString(GetMastery(ent.Comp.NetLevel));

    public override string GetMasteryString(int mastery)
        => Math.Clamp(mastery, KnowledgeComponent.MinSkillLevel, KnowledgeComponent.MaxSkillLevel).ToString(); // Arcane-Edit: => MasteryNames[Math.Clamp(mastery, 0, 4)]; > => Math.Clamp(mastery, KnowledgeComponent.MinSkillLevel, KnowledgeComponent.MaxSkillLevel).ToString();

    public override int GetMastery(int level)
        => Math.Clamp(level, KnowledgeComponent.MinSkillLevel, KnowledgeComponent.MaxSkillLevel); // Arcane-Edit

    public override int GetMastery(EntityUid uid)
        => GetLevel(uid); // Arcane-Edit: => GetMastery(GetLevel(uid)); > => GetLevel(uid);

    /// <summary>
    /// Gets effective proficiency, including independent role, antagonist and physical modifiers. <!-- Arcane-Edit -->
    /// </summary>
    public int GetLevel(EntityUid uid)
        => _query.TryComp(uid, out var comp) ? comp.NetLevel : KnowledgeComponent.MinSkillLevel; // Arcane-Edit

    public override int GetInverseMastery(int mastery)
        => GetMastery(mastery); // Arcane-Edit

    public override float SharpCurve(Entity<KnowledgeComponent> knowledge, int offset = 0, float inverseScale = KnowledgeComponent.MaxSkillLevel) // Arcane-Edit
        => SharpCurve(knowledge.Comp.NetLevel, offset, inverseScale);

    public float SharpCurve(int level, int offset = 0, float inverseScale = KnowledgeComponent.MaxSkillLevel) // Arcane-Edit: public float SharpCurve(int level, int offset = 0, float inverseScale = 100f) > public float SharpCurve(int level, int offset = 0, float inverseScale = KnowledgeComponent.MaxSkillLevel)
    {
        /* // Arcane-Edit-Start
        // ((level + offset)/inverseScale)^2
        // for level: [0, 100] and inverseScale = 100, this is just the graph of x^2 on [0, 1] :)
        */ // Arcane-Edit-End
        var linear = (float) (level + offset) / inverseScale;
        return linear * linear;
    /* // Arcane-Edit-Start
    }

    public (int, bool) RollPenetrating(Entity<KnowledgeComponent> ent)
    {
        var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Owner));
        var sides = DiceDictionary(ent);
        var isCritical = false;
        int penetratingRolls = 0;
        int currentRoll = rand.Next(1, sides + 1);
        int total = currentRoll;

        while (currentRoll == sides && penetratingRolls < 10)
        {
            sides = DiceDictionary(ent, penetratingRolls / 2);
            currentRoll = rand.Next(1, sides + 1);
            total += currentRoll - 1;
            isCritical = true;
            penetratingRolls++;
        }

        return (total, isCritical);
    */ // Arcane-Edit-End
    }

    private Container EnsureContainer(Entity<KnowledgeContainerComponent> ent)
    {
        if (ent.Comp.Container != null)
            return ent.Comp.Container;

        ent.Comp.Container = _container.EnsureContainer<Container>(ent.Owner, KnowledgeContainerComponent.ContainerId);
        return ent.Comp.Container;
    }

    public Entity<KnowledgeContainerComponent> EnsureKnowledgeContainer(EntityUid uid)
    {
        EnsureComp<KnowledgeHolderComponent>(uid);
        if (GetContainer(uid) is { } brain)
            return brain;

        // if there's no brain store knowledge on the mob itself
        var comp = EnsureComp<KnowledgeContainerComponent>(uid);
        LinkContainer(uid, (uid, comp));
        return (uid, comp);
    }
}

/// <summary>
/// Raised on a knowledge entity after it gets added to a container.
/// </summary>
[ByRefEvent]
public record struct KnowledgeAddedEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on a knowledge entity after it has been removed from a container, before deleting it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeRemovedEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on an active knowledge entity just before deactivating it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeEnabledEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on an active knowledge entity just after activating it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeDisabledEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Event to try show a skill popup to the user.
/// Both networked and raised locally if predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class SkillPopupEvent(string popup) : EntityEventArgs
{
    public readonly string Popup = popup;
}
