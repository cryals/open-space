// SPDX-License-Identifier: AGPL-3.0-or-later

/* // Arcane-Edit-Start: Localized diagnostic names are no longer title-cased.
using System.Globalization;
*/ // Arcane-Edit-End
using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Disease.Components;
using Content.Medical.Common.Body;
using Content.Medical.Common.Traumas;
using Content.Medical.Common.Wounds;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
/* // Arcane-Edit-Start: Part damage is resolved by the diagnostic system.
using Content.Shared.Damage.Components;
*/ // Arcane-Edit-End
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.MedicalScanner;
/* // Arcane-Edit-Start: The unified chart no longer switches scan modes.
using Content.Trauma.Common.Medical.HealthAnalyzer;
*/ // Arcane-Edit-End
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
// Arcane-Start
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Eye.Blinding.Components;
// Arcane-End

namespace Content.Client.HealthAnalyzer.UI;

// TODO: use ui injection
public sealed partial class HealthAnalyzerControl
{
    private BodySystem _body = default!;
    private SharedSolutionContainerSystem _solution = default!;
    private TraumaSystem _trauma = default!;
    private WoundSystem _wound = default!;

    private EntityQuery<AmputationTraumaComponent> _amputationQuery = default!;
    private EntityQuery<BoneComponent> _boneQuery = default!;

    public event Action<ProtoId<OrganCategoryPrototype>?, EntityUid>? OnBodyPartSelected;

    /* // Arcane-Edit-Start: Diagnostics no longer store a separate display mode.
    private HealthAnalyzerUiState _lastState = default;
    private HealthAnalyzerMode _mode = HealthAnalyzerMode.Body;
    */ // Arcane-Edit-End
    private EntityUid? _target;
    private EntityUid? _spriteViewEntity;
    private Dictionary<ProtoId<OrganCategoryPrototype>, TextureButton> _bodyPartControls = default!;

    private static readonly EntProtoId _bodyView = "AlertSpriteView";

    private void InitializeTrauma()
    {
        _body = _entityManager.System<BodySystem>();
        _solution = _entityManager.System<SharedSolutionContainerSystem>();
        _trauma = _entityManager.System<TraumaSystem>();
        _wound = _entityManager.System<WoundSystem>();

        _amputationQuery = _entityManager.GetEntityQuery<AmputationTraumaComponent>();
        _boneQuery = _entityManager.GetEntityQuery<BoneComponent>();

        _bodyPartControls = new Dictionary<ProtoId<OrganCategoryPrototype>, TextureButton>
        {
            { "Head", HeadButton },
            { "Torso", TorsoButton },
            { "ArmLeft", LeftArmButton },
            { "HandLeft", LeftHandButton },
            { "ArmRight", RightArmButton },
            { "HandRight", RightHandButton },
            { "LegLeft", LeftLegButton },
            { "FootLeft", LeftFootButton },
            { "LegRight", RightLegButton },
            { "FootRight", RightFootButton },
        };

        foreach (var (part, button) in _bodyPartControls)
        {
            button.MouseFilter = MouseFilterMode.Stop;
            button.OnPressed += _ => SetActiveBodyPart(part);
        }
        ReturnButton.OnPressed += _ => ResetBodyPart();
        /* // Arcane-Edit-Start: The three tabs are replaced by always-visible chart sections.
        BodyButton.OnPressed += _ => SetMode(HealthAnalyzerMode.Body);
        OrgansButton.OnPressed += _ => SetMode(HealthAnalyzerMode.Organs);
        ChemicalsButton.OnPressed += _ => SetMode(HealthAnalyzerMode.Chemicals);
        */ // Arcane-Edit-End
    }

    public void SetActiveBodyPart(ProtoId<OrganCategoryPrototype> part)
    {
        // Arcane-Edit-Start: Stay on the same chart while selecting a part.
        if (_target is { } target)
            OnBodyPartSelected?.Invoke(part, target);
        // Arcane-Edit-End
    }

    /* // Arcane-Edit-Start: There is no alternate diagnostic tab to select.
    public void SetMode(HealthAnalyzerMode mode)
    {
        _mode = mode;
        if (_target is { } target)
            PopulateTrauma(target, ref _lastState);
    }
    */ // Arcane-Edit-End

    public void ResetBodyPart()
    {
        if (_target is {} target)
            OnBodyPartSelected?.Invoke(null, target);
    }

    public void SetActiveButtons(bool isHumanoid)
    {
        foreach (var button in _bodyPartControls.Values)
            button.Visible = isHumanoid;
    }

    public void PopulateTrauma(EntityUid target, ref HealthAnalyzerUiState state)
    {
        /* // Arcane-Edit-Start: Selection no longer replays a saved state to change tabs.
        _lastState = state;
        */ // Arcane-Edit-End
        _target = target;
        var humanoid = _entityManager.HasComponent<HumanoidProfileComponent>(target);
        SetActiveButtons(humanoid);

        // Patient Information

        DamageLabelVital.Text = state.VitalDamage.ToString();

        if (humanoid)
            SpriteView.SetEntity(SetupIcon(state.Body, state.Bleeding));

        PartView.Visible = SpriteView.Visible;

        var bloodLevelLow = !float.IsNaN(state.BloodLevel) &&
                            _entityManager.TryGetComponent<BloodstreamComponent>(target, out var bloodstream) &&
                            state.BloodLevel < bloodstream.BloodlossThreshold;

        // Arcane-Edit-Start: All diagnostic sections stay available in the same chart.
        var populate = new HealthAnalyzerPopulateEvent(_entityManager.GetEntity(state.Part));
        _entityManager.EventBus.RaiseLocalEvent(target, ref populate);
        DamageLabel.Text = (populate.BodyDiagnosticDamage?.GetTotal() ?? _damageable.GetTotalDamage(target)).ToString();
        ConditionsListContainer.RemoveAllChildren();
        PopulateBody(target, ref state, bloodLevelLow, populate.DiagnosticDamage);
        PopulateOrgans(target);
        // Arcane-Edit-End

        // Arcane-Start
        BpmLabel.Text = populate.Pulse ?? Loc.GetString("health-analyzer-window-entity-unknown-value-text");
        foreach (var condition in populate.Conditions)
        {
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = condition,
                Margin = new Thickness(0, 4),
            });
        }
        // Arcane-End

        if (ConditionsListContainer.ChildCount == 0)
        {
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = Loc.GetString("condition-none"),
                Margin = new Thickness(0, 4),
            });
        }
    }

    #region Scan state populate methods

    // Arcane-Edit-Start
    public void PopulateBody(EntityUid target, ref HealthAnalyzerUiState state, bool bloodLevelLow = false,
        DamageSpecifier? diagnosticDamage = null)
    // Arcane-Edit-End
    {
        var patient = target; // Arcane: Keep patient conditions separate from the selected part's damage.
        var selectedPart = _entityManager.GetEntity(state.Part);
        if (selectedPart != null)
            target = selectedPart.Value;
        var isPart = selectedPart != null;

        /* // Arcane-Edit-Start: Damage lookup now handles a part without its own damageable component.
        if (!_entityManager.TryGetComponent<DamageableComponent>(target, out var damageable))
            return;
        */ // Arcane-Edit-End
        // Arcane-Edit-Start: Keep the patient's vitals visible and show damage for the selected part in details.
        ReturnButton.Visible = isPart;
        PartNameLabel.Visible = isPart;
        var damage = diagnosticDamage ?? _damageable.GetAllDamage(target);
        PartDamageLabel.Visible = isPart;
        if (isPart)
        {
            PartNameLabel.Text = GetDiagnosticOrganName(target);
            PartDamageLabel.SetMessage(Loc.GetString("arcane-health-analyzer-part-damage",
                ("damage", damage.GetTotal())));
        }

        var hasDamage = DrawDiagnosticGroups(damage.GetDamagePerGroup(_prototypes), damage.DamageDict);
        NoDamageLabel.Visible = !hasDamage;

        DrawDiseases(_entityManager.TryGetComponent<DiseaseCarrierComponent>(patient, out var carrier)
            ? carrier.Diseases.ContainedEntities
            : Array.Empty<EntityUid>());
        var identity = Identity.Name(patient, _entityManager);
        // Arcane-Edit-End

        if (state.Unrevivable == true)
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = Loc.GetString("condition-body-unrevivable", ("entity", identity)),
                Margin = new Thickness(0, 4),
            });

        if (bloodLevelLow)
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = Loc.GetString("condition-body-low-blood", ("entity", identity)),
                Margin = new Thickness(0, 4),
            });

        foreach (var bleeding in state.Bleeding)
        {
            var name = _prototypes.Index(bleeding).Name.ToLowerInvariant();
            var locString = Loc.GetString("condition-body-part-bleeding", ("entity", identity), ("part", name));

            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = locString,
                Margin = new Thickness(0, 4),
            });
        }

        // Arcane-Start: Orion #374
        if (_entityManager.TryGetComponent<BlindableComponent>(patient, out var blindable) && blindable.IsBlind)
        {
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = Loc.GetString("health-analyzer-window-entity-blind-text"),
                Margin = new Thickness(0, 4),
            });
        }
        // Arcane-End

        foreach (var part in _body.GetOrgans<WoundableComponent>(patient)) // Arcane-Edit
        {
            if (isPart && part.Owner != selectedPart)
                continue;

            if (!_trauma.GetPartTraumas(part.AsNullable(), out var traumas))
                continue;

            foreach (var trauma in traumas)
            {
                string locString;
                if (_amputationQuery.TryComp(trauma, out var amputation))
                {
                    var source = _prototypes.Index(amputation.Source).Name.ToLower();
                    locString = Loc.GetString($"condition-body-trauma-{trauma.Comp.TraumaType}", ("source", source));
                }
                else
                {
                    var suffix = trauma.Comp.TraumaType == TraumaType.BoneDamage
                        ? $"-{_boneQuery.Comp(part).BoneSeverity}"
                        : "";
                    locString = Loc.GetString($"condition-body-trauma-{trauma.Comp.TraumaType}{suffix}", ("woundable", part));
                }

                ConditionsListContainer.AddChild(new RichTextLabel
                {
                    Text = locString,
                    Margin = new Thickness(0, 4),
                });
            }
        }
    }

    // Arcane-Start
    private readonly record struct OrganReadout(EntityUid Entity, string Title, string? Severity, string? Rot);
    private readonly List<OrganReadout> _organReadouts = new();

    private string GetDiagnosticOrganName(EntityUid organ) =>
        _body.GetCategory(organ) is { } category &&
        _prototypes.TryIndex(category, out var prototype) &&
        Loc.TryGetString(prototype.NameLoc, out var localized)
            ? localized
            : Identity.Name(organ, _entityManager);
    // Arcane-End

    // Arcane-Edit-Start: Organ details and chemistry no longer replace the conditions panel.
    private void PopulateOrgans(EntityUid body)
    {
        var current = new List<OrganReadout>();
        foreach (var organ in _body.GetInternalOrgans(body))
        {
            if (organ.Comp.IntegrityCap == 0)
                continue;

            var name = GetDiagnosticOrganName(organ.Owner);
            var title = Loc.GetString("group-organ-status",
                ("organ", name),
                ("capacity", 100 * organ.Comp.OrganIntegrity / organ.Comp.IntegrityCap));
            var severity = organ.Comp.OrganSeverity == OrganSeverity.Normal
                ? null
                : Loc.GetString($"condition-organ-damage-{organ.Comp.OrganSeverity}", ("organ", name));
            var rot = _entityManager.HasComponent<RottingComponent>(organ)
                ? Loc.GetString("condition-organ-rotting", ("organ", name))
                : null;
            current.Add(new OrganReadout(organ.Owner, title, severity, rot));
        }

        if (!_organReadouts.SequenceEqual(current))
        {
            _organReadouts.Clear();
            _organReadouts.AddRange(current);
            OrgansContainer.RemoveAllChildren();
            foreach (var organ in current)
                DrawOrganDiagnostics(organ);
        }

        NoOrgansLabel.Visible = current.Count == 0;
    }

    private FixedPoint2? PopulateChemicals(EntityUid body)
    {
        ChemicalsContainer.RemoveAllChildren();
        FixedPoint2? bloodVolume = null;
        if (_entityManager.TryGetComponent<BloodstreamComponent>(body, out var blood) &&
            _solution.TryGetSolution(body, blood.BloodSolutionName, out _, out var bloodSolution))
        {
            var nativeReagents = blood.BloodReferenceSolution.Contents.Select(reagent => reagent.Reagent.Prototype).ToHashSet();
            var volume = FixedPoint2.Zero;
            foreach (var reagent in bloodSolution.Contents)
            {
                if (nativeReagents.Contains(reagent.Reagent.Prototype))
                    volume += reagent.Quantity;
            }

            bloodVolume = nativeReagents.Count > 0 ? volume : null;
            DrawSolutionDiagnostics(Loc.GetString("arcane-health-analyzer-blood-sample"), bloodSolution, nativeReagents);
        }

        foreach (var stomach in _body.GetOrgans<StomachComponent>(body))
        {
            if (_solution.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var contents))
                DrawSolutionDiagnostics(GetDiagnosticOrganName(stomach.Owner), contents);
        }

        NoChemicalsLabel.Visible = ChemicalsContainer.ChildCount == 0;
        return bloodVolume;
    }
    // Arcane-Edit-End

    #endregion

    private bool TryGetEntityName(NetEntity ent, out string name)
    {
        name = Loc.GetString("health-analyzer-window-entity-unknown-value-text");
        var targetedEnt = _entityManager.GetEntity(ent);

        if (!_entityManager.HasComponent<MetaDataComponent>(targetedEnt))
            return false;

        name = Identity.Name(targetedEnt, _entityManager);
        return true;
    }

    private bool TryGetEntityName(EntityUid ent, out string name)
    {
        name = Loc.GetString("health-analyzer-window-entity-unknown-value-text");

        if (!_entityManager.HasComponent<MetaDataComponent>(ent))
            return false;

        name = Identity.Name(ent, _entityManager);
        return true;
    }

    /// <summary>
    /// Sets up the Body Doll using Alert Entity to use in Health Analyzer.
    /// </summary>
    private EntityUid? SetupIcon(Dictionary<ProtoId<OrganCategoryPrototype>, WoundableSeverity>? body,
        HashSet<ProtoId<OrganCategoryPrototype>> bleeding)
    {
        if (body is null)
            return null;

        if (!_entityManager.Deleted(_spriteViewEntity))
            _entityManager.QueueDeleteEntity(_spriteViewEntity);

        _spriteViewEntity = _entityManager.Spawn(_bodyView);

        if (!_entityManager.TryGetComponent<SpriteComponent>(_spriteViewEntity, out var sprite))
            return null;

        int layer = 0;
        foreach (var (part, integrity) in body)
        {
            // TODO: PartStatusUIController and make it use layers instead of TextureRects when EE refactors alerts.
            var name = part.ToString().ToLowerInvariant();
            int enumValue = (int) integrity;
            var baseRsiPath = new ResPath($"/Textures/_Shitmed/Interface/Targeting/Status/{name}.rsi");
            var rsi = new SpriteSpecifier.Rsi(baseRsiPath, $"{enumValue}");
            // Shitcode with love from Russia :)
            // fuck you mocho
            CreateOrAddToLayer(sprite, rsi, layer);
            layer++;

            if (bleeding.Contains(part))
            {
                var bleedRsi = new SpriteSpecifier.Rsi(baseRsiPath, "bleed");
                CreateOrAddToLayer(sprite, bleedRsi, layer);
                layer++;
            }
        }

        return _spriteViewEntity;
    }

    // Arcane-Start
    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (!_entityManager.Deleted(_spriteViewEntity))
            _entityManager.QueueDeleteEntity(_spriteViewEntity);
        _spriteViewEntity = null;
    }
    // Arcane-End

    private void CreateOrAddToLayer(SpriteComponent sprite, SpriteSpecifier rsi, int layer)
    {
        if (!sprite.TryGetLayer(layer, out _))
            sprite.AddLayer(_spriteSystem.Frame0(rsi));
        else
            sprite.LayerSetTexture(layer, _spriteSystem.Frame0(rsi));

        sprite.LayerSetScale(layer, new Vector2(3f, 3f));
    }

    #region Drawing

    // Arcane-Start
    private RichTextLabel CreateWrappingDiagnosticLabel(string text)
    {
        var label = new RichTextLabel
        {
            HorizontalExpand = true,
            ModulateSelfOverride = _pdaPalette?.Fg,
        };
        label.SetMessage(text);
        return label;
    }
    // Arcane-End

    // Arcane-Edit-Start: Group each organ with its status and show each chemical once per sample.
    private void DrawOrganDiagnostics(OrganReadout organ)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        row.AddChild(CreateDiagnosticGroupTitle(organ.Title, organ.Entity));
        if (organ.Severity is { } severity)
            row.AddChild(CreateWrappingDiagnosticLabel(severity));
        if (organ.Rot is { } rot)
            row.AddChild(CreateWrappingDiagnosticLabel(rot));
        OrgansContainer.AddChild(row);
    }

    private void DrawSolutionDiagnostics(string name, Solution solution, HashSet<ProtoId<ReagentPrototype>>? excluded = null)
    {
        if (solution.Contents.Count == 0)
            return;

        var group = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        var title = Loc.GetString("group-solution-name", ("solution", name));
        group.AddChild(CreateDiagnosticGroupTitle(title, "metaphysical"));
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Quantity <= 0 || excluded?.Contains(reagent.Reagent.Prototype) == true)
                continue;

            var reagentName = _prototypes.Resolve<ReagentPrototype>(reagent.Reagent.Prototype, out var proto)
                ? proto.LocalizedName
                : Loc.GetString("chem-master-window-unknown-reagent-text");
            var entry = Loc.GetString("group-solution-contents", ("reagent", reagentName), ("quantity", reagent.Quantity));
            group.AddChild(CreateWrappingDiagnosticLabel(" · " + entry));
        }

        if (group.ChildCount > 1)
            ChemicalsContainer.AddChild(group);
    }
    // Arcane-Edit-End

    private void DrawDiseases(IReadOnlyList<EntityUid> diseases)
    {
        DiseasesContainer.RemoveAllChildren();

        if (diseases.Count == 0)
        {
            DiseasesDivider.Visible = false;
            DiseasesContainer.Visible = false;
            return;
        }
        DiseasesDivider.Visible = true;
        DiseasesContainer.Visible = true;

        DiseasesContainer.AddChild(new RichTextLabel
        {
            Text = Loc.GetString("health-analyzer-window-diseases"),
        });

        foreach (var diseaseUid in diseases)
        {
            if (!_entityManager.TryGetComponent<DiseaseComponent>(diseaseUid, out var disease))
                continue;

            var diseaseInfoContainer = new BoxContainer
            {
                Align = BoxContainer.AlignMode.Begin,
                Orientation = BoxContainer.LayoutOrientation.Vertical,
            };
            // Arcane-Edit-Start: Wrap disease lines inside DetailsScroll.
            diseaseInfoContainer.AddChild(CreateWrappingDiagnosticLabel(Loc.GetString("health-analyzer-window-disease-type-text", ("type", disease.Genotype))));
            diseaseInfoContainer.AddChild(CreateWrappingDiagnosticLabel(" · " + Loc.GetString(
                "health-analyzer-window-disease-progress-text",
                ("progress", disease.InfectionProgress)
            )));
            diseaseInfoContainer.AddChild(CreateWrappingDiagnosticLabel(" · " + Loc.GetString(
                "health-analyzer-window-immunity-progress-text",
                ("progress", disease.ImmunityProgress)
            )));
            // Arcane-Edit-End

            DiseasesContainer.AddChild(diseaseInfoContainer);
        }
    }

    #endregion

    private BoxContainer CreateDiagnosticGroupTitle(string text, EntityUid ent, string? textureOverride = null)
    {
        var rootContainer = new BoxContainer
        {
            Margin = new Thickness(0, 6, 0, 0),
            VerticalAlignment = VAlignment.Bottom,
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
        };

        if (textureOverride != null)
        {
            rootContainer.AddChild(new TextureRect
            {
                SetSize = new Vector2(30, 30),
                Texture = GetTexture(textureOverride.ToLower())
            });
        }
        else
        {
            var spriteView = new SpriteView
            {
                SetSize = new Vector2(30, 30),
                OverrideDirection = Direction.South,
            };

            spriteView.SetEntity(ent);

            rootContainer.AddChild(spriteView);
        }

        rootContainer.AddChild(CreateWrappingDiagnosticLabel(text)); // Arcane-Edit: Label > wrapping RichTextLabel

        return rootContainer;
    }
}
