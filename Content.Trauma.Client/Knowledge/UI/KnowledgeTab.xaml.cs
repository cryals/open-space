// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Controls;
// Arcane-Start
using Content.Arcane.Client.Knowledge;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Prototypes;
using Robust.Client.Player;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using System.Globalization;
using System.Linq;
// Arcane-End

namespace Content.Trauma.Client.Knowledge.UI;

[GenerateTypedNameReferences]
public sealed partial class KnowledgeTab : Control
{
    [Dependency] private IEntitySystemManager _system = default!;
    // Arcane-Start
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    // Arcane-End
    private readonly KnowledgeSystem _knowledge;
    private readonly SpriteSystem _sprite;
    // Arcane-Start
    private const float RefreshDelay = 0.25f;

    private static readonly ProtoId<KnowledgeCategoryPrototype> LanguageCategory = "Language";
    private static readonly Dictionary<ProtoId<KnowledgeCategoryPrototype>, int> CategoryOrder = new()
    {
        ["Medical"] = 0,
        ["Crafting"] = 1,
        ["Physical"] = 2,
        ["MeleeCombat"] = 3,
        ["RangedCombat"] = 4,
        [LanguageCategory] = int.MaxValue,
    };
    private static readonly Dictionary<EntProtoId, int> SkillOrder = new()
    {
        ["FirstAidKnowledge"] = 0,
        ["SurgeryKnowledge"] = 1,
        ["EngineeringKnowledge"] = 2,
        ["ThrowingKnowledge"] = 3,
        ["MeleeWeaponKnowledge"] = 4,
        ["MeleeKnowledge"] = 5,
        ["ShieldKnowledge"] = 6,
        ["ShootingKnowledge"] = 7,
    };

    private readonly Dictionary<ProtoId<KnowledgeCategoryPrototype>, (Collapsible Group, BoxContainer Stack)> _groups = new();
    private readonly Dictionary<(ProtoId<KnowledgeCategoryPrototype>, string), KnowledgeEntry> _entries = new();
    private readonly HashSet<(ProtoId<KnowledgeCategoryPrototype>, string)> _current = new();
    private List<(ProtoId<KnowledgeCategoryPrototype> Category, KnowledgeInfo Info)>? _previous;
    private CultureInfo? _previousCulture;
    private float _nextRefresh;
    // Arcane-End

    internal void RequestRefresh() => _nextRefresh = 0f; // Arcane

    public KnowledgeTab()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);

        _knowledge = _system.GetEntitySystem<KnowledgeSystem>();
        _sprite = _system.GetEntitySystem<SpriteSystem>();
    }

    // Arcane-Start: rebuild everything once > update existing controls while the tab is visible
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!VisibleInTree)
            return;

        _nextRefresh -= args.DeltaSeconds;
        if (_nextRefresh > 0f)
            return;

        _nextRefresh = RefreshDelay;

        // following the local entity drops the old character's skills as soon as it is left
        if (_players.LocalEntity is { } player)
            UpdateKnowledgeTab(player);
        else
            SetKnowledge(null);
    }
    // Arcane-End

    /// <summary>
    /// Updates the knowledge tab with the player's current knowledge.
    /// Existing controls are kept so that opened categories and the scroll position survive.
    /// </summary>
    public void UpdateKnowledgeTab(EntityUid player)
    {
        TabContainer.SetTabTitle(this, Loc.GetString("trauma-knowledge-title"));

        // Arcane-Edit-Start
        SetKnowledge(_knowledge.GrabAllKnowledge(player));
    }

    /// <summary>
    /// Shows a list of skills, reusing the controls of anything already shown.
    /// </summary>
    public void SetKnowledge(List<(ProtoId<KnowledgeCategoryPrototype> Category, KnowledgeInfo Info)>? knowledge)
    {
        var culture = _loc.DefaultCulture;
        var cultureChanged = !Equals(_previousCulture, culture);
        if (!cultureChanged && knowledge != null && _previous != null && _previous.SequenceEqual(knowledge))
            return;

        if (cultureChanged)
            KnowledgePlaceholder.PlaceholderText = Loc.GetString("ui-character-knowledge-placeholder-text");

        _previousCulture = culture;
        _previous = knowledge;
        _current.Clear();

        KnowledgePlaceholder.Visible = knowledge == null;
        KnowledgeSummary.Visible = knowledge != null;
        // Arcane-Edit-End
        KnowledgeBox.SeparationOverride = 10;

        // Arcane-Edit-Start
        ProtoId<KnowledgeCategoryPrototype>? lastGroup = null;
        BoxContainer stack = default!;
        var groupIndex = -1;
        var entryIndex = 0;
        var count = 0;
        // the only sort on this path, GrabAllKnowledge leaves it to here
        var sorted = (knowledge ?? [])
            .OrderBy(skill => CategoryOrder.GetValueOrDefault(skill.Category, int.MaxValue - 1))
            .ThenBy(skill => skill.Category)
            .ThenBy(skill => SkillOrder.GetValueOrDefault((EntProtoId) skill.Info.Id, int.MaxValue))
            .ThenBy(skill => skill.Info.Name)
            .ThenBy(skill => skill.Info.Id);
        foreach (var (groupId, info) in sorted)
        {
            // sorted by category, so each group only needs finding once
            if (groupId != lastGroup)
            {
                lastGroup = groupId;
                groupIndex++;
                entryIndex = 0;

                (var group, stack) = EnsureGroup(groupId);
                SetPosition(group, groupIndex);
            }

            // display names aren't guaranteed to be unique
            var key = (groupId, info.Id);
            _current.Add(key);
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new KnowledgeEntry(_knowledge, _sprite, groupId != LanguageCategory);
                _entries[key] = entry;
                stack.AddChild(entry);
            }

            entry.SetInfo(info, cultureChanged);
            SetPosition(entry, entryIndex++);

            if (groupId == LanguageCategory)
                continue;

            count++;
        }

        RemoveStale();
        UpdateTitles();
        KnowledgeSummary.Text = Loc.GetString("knowledge-tab-summary", ("count", count));
    }

    private (Collapsible Group, BoxContainer Stack) EnsureGroup(ProtoId<KnowledgeCategoryPrototype> id)
    {
        if (_groups.TryGetValue(id, out var existing))
            return existing;

        var body = new CollapsibleBody();
        var stack = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(0, 6, 0, 2),
        };
        body.AddChild(stack);

        var group = new Collapsible(Loc.GetString(_proto.Index(id).Name), body)
        {
            BodyVisible = id != LanguageCategory,
        };
        KnowledgeBox.AddChild(group);
        return _groups[id] = (group, stack);
    }

    private void UpdateTitles()
    {
        foreach (var (id, (group, stack)) in _groups)
        {
            if (group.Heading is CollapsibleHeading heading)
            {
                heading.Title = Loc.GetString("knowledge-group-title",
                    ("name", Loc.GetString(_proto.Index(id).Name)),
                    ("count", stack.ChildCount));
            }
        }
    }

    private void SetPosition(Control control, int index)
    {
        if (control.GetPositionInParent() != index)
            control.SetPositionInParent(index);
    }

    private void RemoveStale()
    {
        foreach (var (key, entry) in _entries)
        {
            if (_current.Contains(key))
                continue;

            entry.Orphan();
            _entries.Remove(key);
        }

        foreach (var (id, (group, stack)) in _groups)
        {
            if (stack.ChildCount > 0)
                continue;

            group.Orphan();
            _groups.Remove(id);
        }
    }
    // Arcane-Edit-End
}
