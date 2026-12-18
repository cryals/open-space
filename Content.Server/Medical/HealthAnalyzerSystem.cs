// <Trauma>
using Content.Trauma.Common.Medical.HealthAnalyzer;
using Content.Shared.FixedPoint;
// </Trauma>
using Content.Server.Medical.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.PowerCell;
using Content.Shared.Temperature.Components;
using Content.Shared.Traits.Assorted;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;
using Content.Server.Body.Systems;
using Content.Shared.Body.Systems;
using Content.Shared.PDA; // Arcane

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private TransformSystem _transformSystem = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private BloodstreamSystem _bloodstreamSystem = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<HealthAnalyzerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<HealthAnalyzerComponent, HealthAnalyzerDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<HealthAnalyzerComponent, EntGotInsertedIntoContainerMessage>(OnInsertedIntoContainer);
        SubscribeLocalEvent<HealthAnalyzerComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<HealthAnalyzerComponent, DroppedEvent>(OnDropped);
        // Arcane-Start
        Subs.BuiEvents<HealthAnalyzerComponent>(HealthAnalyzerUiKey.Key, subs =>
            subs.Event<HealthAnalyzerSnapshotRequestMessage>(OnSnapshotRequested));
        // Arcane-End
    }

    public override void Update(float frameTime)
    {
        var analyzerQuery = EntityQueryEnumerator<HealthAnalyzerComponent, TransformComponent>();
        while (analyzerQuery.MoveNext(out var uid, out var component, out var transform))
        {
            //Update rate limited to 1 second
            if (component.NextUpdate > _timing.CurTime)
                continue;

            if (component.ScannedEntity is not {} patient)
                continue;

            if (Deleted(patient))
            {
                StopAnalyzingEntity((uid, component), patient);
                continue;
            }

            /* // Arcane-Edit-Start: Validate the selected part only after checking range.
            if (IsPartInvalid(component.CurrentBodyPart))
            {
                BeginAnalyzingEntity((uid, component), patient, null, openUi: false);
                continue;
            }
            */ // Arcane-Edit-End

            component.NextUpdate = _timing.CurTime + component.UpdateInterval;

            if (!IsPatientInRange(component, transform, patient)) // Arcane-Edit: Inline range check > IsPatientInRange
            {
                //Range too far, disable updates until they are back in range
                PauseAnalyzingEntity((uid, component), patient);
                continue;
            }

            // Arcane-Start: Fall back to the body only when a selected part is no longer attached to this patient.
            if (component.CurrentBodyPart is { } part && _body.GetBody(part) != patient)
                component.CurrentBodyPart = null;
            // Arcane-End

            component.IsAnalyzerActive = true;
            UpdateScannedUser(uid, patient, true);
        }
    }

    /// <summary>
    /// Trigger the doafter for scanning
    /// </summary>
    private void OnAfterInteract(Entity<HealthAnalyzerComponent> uid, ref AfterInteractEvent args)
    {
        if (args.Target == null || !args.CanReach || !HasComp<MobStateComponent>(args.Target) || !_cell.HasDrawCharge(uid.Owner, user: args.User))
            return;

        _audio.PlayPvs(uid.Comp.ScanningBeginSound, uid);

        var doAfterCancelled = !_doAfterSystem.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, uid.Comp.ScanDelay, new HealthAnalyzerDoAfterEvent(), uid, target: args.Target, used: uid)
        {
            NeedHand = true,
            BreakOnMove = true,
        });

        if (args.Target == args.User || doAfterCancelled || uid.Comp.Silent)
            return;

        var msg = Loc.GetString("health-analyzer-popup-scan-target", ("user", Identity.Entity(args.User, EntityManager)));
        _popupSystem.PopupEntity(msg, args.Target.Value, args.Target.Value, PopupType.Medium);
    }

    private void OnDoAfter(Entity<HealthAnalyzerComponent> uid, ref HealthAnalyzerDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target == null || !_cell.HasDrawCharge(uid.Owner, user: args.User))
            return;

        // Arcane-Start
        if (!Exists(args.Target) || !IsPatientInRange(uid.Comp, Transform(uid), args.Target.Value))
            return;
        // Arcane-End

        if (!uid.Comp.Silent)
            _audio.PlayPvs(uid.Comp.ScanningEndSound, uid);

        OpenUserInterface(args.User, uid);
        BeginAnalyzingEntity(uid, args.Target.Value, openUi: true); // Arcane-Edit: switch PDA to MedTek on scan
        args.Handled = true;
    }

    /// <summary>
    /// Turn off when placed into a storage item or moved between slots/hands
    /// </summary>
    private void OnInsertedIntoContainer(Entity<HealthAnalyzerComponent> uid, ref EntGotInsertedIntoContainerMessage args)
    {
        if (uid.Comp.ScannedEntity is { } patient)
            _toggle.TryDeactivate(uid.Owner);
    }

    /// <summary>
    /// Disable continuous updates once turned off
    /// </summary>
    private void OnToggled(Entity<HealthAnalyzerComponent> ent, ref ItemToggledEvent args)
    {
        if (!args.Activated && ent.Comp.ScannedEntity is { } patient)
            StopAnalyzingEntity(ent, patient);
    }

    /// <summary>
    /// Turn off the analyser when dropped
    /// </summary>
    private void OnDropped(Entity<HealthAnalyzerComponent> uid, ref DroppedEvent args)
    {
        if (uid.Comp.ScannedEntity is { } patient)
            _toggle.TryDeactivate(uid.Owner);
    }

    private void OpenUserInterface(EntityUid user, EntityUid analyzer)
    {
        Enum uiKey = HasComp<PdaComponent>(analyzer) ? PdaUiKey.Key : HealthAnalyzerUiKey.Key; // Arcane
        if (!_uiSystem.HasUi(analyzer, uiKey)) // Arcane-Edit: HealthAnalyzerUiKey.Key > uiKey
            return;

        _uiSystem.OpenUi(analyzer, uiKey, user); // Arcane-Edit: HealthAnalyzerUiKey.Key > uiKey
    }

    /// <summary>
    /// Mark the entity as having its health analyzed, and link the analyzer to it
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that should receive the updates</param>
    /// <param name="target">The entity to start analyzing</param>
    /// <param name="part">Optional selected body part entity to inspect</param>
    /// <param name="openUi">Whether to immediately switch an open PDA interface to the MedTek view</param>
    private void BeginAnalyzingEntity(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target,
        EntityUid? part = null, // Arcane-Edit: EntityUid? part = null > add comma for openUi
        bool openUi = false) // Arcane
    {
        //Link the health analyzer to the scanned entity
        healthAnalyzer.Comp.ScannedEntity = target;
        healthAnalyzer.Comp.CurrentBodyPart = part; // Shitmed Change
        // Arcane-Start
        healthAnalyzer.Comp.LastHandheldScan = null;
        healthAnalyzer.Comp.IsAnalyzerActive = true;
        healthAnalyzer.Comp.NextUpdate = _timing.CurTime + healthAnalyzer.Comp.UpdateInterval;
        // Arcane-End

        _toggle.TryActivate(healthAnalyzer.Owner);

        UpdateScannedUser(healthAnalyzer, target, true, openUi); // Arcane-Edit: pass openUi
    }

    /// <summary>
    /// Remove the analyzer from the active list, and remove the component if it has no active analyzers
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="target">The entity to analyze</param>
    private void StopAnalyzingEntity(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target)
    {
        //Unlink the analyzer
        healthAnalyzer.Comp.ScannedEntity = null;
        healthAnalyzer.Comp.CurrentBodyPart = null; // Shitmed Change
        healthAnalyzer.Comp.LastHandheldScan = null; // Arcane
        _toggle.TryDeactivate(healthAnalyzer.Owner);

        UpdateScannedUser(healthAnalyzer, target, false);
    }


    /// <summary>
    /// If the scanner is active, sends one last update and sets it to inactive.
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="target">The entity to analyze</param>
    private void PauseAnalyzingEntity(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target)
    {
        if (!healthAnalyzer.Comp.IsAnalyzerActive)
            return;

        UpdateScannedUser(healthAnalyzer, target, false);
        healthAnalyzer.Comp.IsAnalyzerActive = false;
    }

    /// <summary>
    /// Send an update for the target to the healthAnalyzer
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer</param>
    /// <param name="target">The entity being scanned</param>
    /// <param name="scanMode">True makes the UI show ACTIVE, False makes the UI show INACTIVE</param>
    /// <param name="openUi">Whether an open PDA UI should switch directly to the MedTek view</param>
    public void UpdateScannedUser(EntityUid healthAnalyzer, EntityUid target, bool scanMode, bool openUi = false) // Arcane-Edit: added openUi
    {
        // Arcane-Edit-Start
        Enum uiKey = HasComp<PdaComponent>(healthAnalyzer) ? PdaUiKey.Key : HealthAnalyzerUiKey.Key;
        if (!_uiSystem.HasUi(healthAnalyzer, uiKey)
            || ((scanMode || uiKey is PdaUiKey) && !HasComp<DamageableComponent>(target)))
            return;
        // Arcane-Edit-End

        // Arcane-Edit-Start: Inactive scans do not sample new vitals.
        var uiState = !scanMode
            ? GetInactiveScanState(healthAnalyzer, target, uiKey)
            : GetHealthAnalyzerUiState(healthAnalyzer, target);
        // Arcane-Edit-End
        uiState.ScanMode = scanMode;

        // Arcane-Start
        if (scanMode && uiKey is HealthAnalyzerUiKey && TryComp<HealthAnalyzerComponent>(healthAnalyzer, out var analyzer))
            analyzer.LastHandheldScan = uiState.Body != null ? uiState : null;
        // Arcane-End

        _uiSystem.ServerSendUiMessage(
            healthAnalyzer,
            uiKey, // Arcane-Edit: HealthAnalyzerUiKey.Key > uiKey
            new HealthAnalyzerScannedUserMessage(uiState, openUi) // Arcane-Edit: pass openUi
        );
    }

    // Arcane-Start
    private HealthAnalyzerUiState GetInactiveScanState(EntityUid analyzer, EntityUid target, Enum uiKey)
    {
        // A linked PDA keeps its own report; a handheld can preserve its open chart only for a valid session.
        if (uiKey is HealthAnalyzerUiKey &&
            (!TryComp<HealthAnalyzerComponent>(analyzer, out var component) ||
             GetHandheldSnapshot((analyzer, component)) == null))
            return new HealthAnalyzerUiState();

        return new HealthAnalyzerUiState(GetNetEntity(target), float.NaN, float.NaN, false,
            bleeding: new(), unrevivable: null, body: null, vitalDamage: default);
    }

    private HealthAnalyzerUiState? GetHandheldSnapshot(Entity<HealthAnalyzerComponent> analyzer)
    {
        if (analyzer.Comp.ScannedEntity is not { } target || !HasComp<DamageableComponent>(target) ||
            analyzer.Comp.LastHandheldScan is not { } snapshot || snapshot.TargetEntity != GetNetEntity(target))
            return null;

        var part = analyzer.Comp.CurrentBodyPart;
        if ((part is { } selected && (!Exists(selected) || _body.GetBody(selected) != target)) ||
            snapshot.Part != GetNetEntity(part))
            return null;

        return snapshot;
    }

    private void OnSnapshotRequested(Entity<HealthAnalyzerComponent> analyzer, ref HealthAnalyzerSnapshotRequestMessage args)
    {
        if (analyzer.Comp.ScannedEntity is not { } target || GetHandheldSnapshot(analyzer) is not { } snapshot ||
            IsPatientInRange(analyzer.Comp, Transform(analyzer), target))
            return;

        snapshot.ScanMode = false;
        _uiSystem.ServerSendUiMessage(analyzer.Owner, HealthAnalyzerUiKey.Key,
            new HealthAnalyzerScannedUserMessage(snapshot), args.Actor);
    }
    // Arcane-End

    /// <summary>
    /// Creates a HealthAnalyzerState based on the current state of an entity.
    /// </summary>
    /// <param name="target">The entity being scanned</param>
    /// <returns></returns>
    public HealthAnalyzerUiState GetHealthAnalyzerUiState(EntityUid? target,
        EntityUid? part) // Trauma
    {
        if (!target.HasValue || !HasComp<DamageableComponent>(target))
            return new HealthAnalyzerUiState();

        var entity = target.Value;
        var bodyTemperature = float.NaN;

        if (TryComp<TemperatureComponent>(entity, out var temp))
            bodyTemperature = temp.Temperature;

        var bloodAmount = float.NaN;
        //var bleeding = false; // Shitmed - bleeding is stored per-part not global
        var unrevivable = false;

        if (TryComp<BloodstreamComponent>(entity, out var bloodstream) &&
            _solutionContainerSystem.ResolveSolution(entity, bloodstream.BloodSolutionName,
                ref bloodstream.BloodSolution, out var bloodSolution))
        {
            bloodAmount = _bloodstreamSystem.GetBloodLevel(entity);
            // Shitmed - bleeding is stored per-part not global
            //bleeding = bloodstream.BleedAmount > 0;
        }

        if (TryComp<UnrevivableComponent>(entity, out var unrevivableComp) && unrevivableComp.Analyzable)
            unrevivable = true;

        return new HealthAnalyzerUiState(
            GetNetEntity(entity),
            bodyTemperature,
            bloodAmount,
            null,
            // <Trauma>
            FetchBleedData(entity), // was bleeding bool
            unrevivable,
            GetDiagnosticBodyStates(entity), // Arcane-Edit: _wound.GetWoundableStatesOnBody(entity) > GetDiagnosticBodyStates(entity)
            _threshold.CheckVitalDamage(entity),
            GetNetEntity(part)
            // </Trauma>
        );
    }
}
