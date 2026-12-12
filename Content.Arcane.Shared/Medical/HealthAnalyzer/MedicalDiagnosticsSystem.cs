using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Arcane.Shared.Medical.Heart;
using Content.Arcane.Shared.Medical.Respiration;
using Content.Shared.Body;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.IdentityManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Arcane.Shared.Medical.HealthAnalyzer;

public sealed partial class MedicalDiagnosticsSystem : EntitySystem
{
    [Dependency] private HeartRateSystem _heartRate = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private OxygenThresholdSystem _oxygen = default!;

    private static readonly ProtoId<DamageTypePrototype> Asphyxiation = "Asphyxiation";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, HealthAnalyzerPopulateEvent>(OnPopulate);
    }

    private void OnPopulate(Entity<BodyComponent> ent, ref HealthAnalyzerPopulateEvent args)
    {
        PopulateWounds(ent, ref args);
        PopulateRespiration(ent, ref args);
        PopulateMutations(ent, ref args);

        if (_heartRate.GetHeart(ent) is not { } heartEntity)
        {
            if (_heartRate.RequiresHeart(ent))
            {
                args.Pulse = Loc.GetString("health-analyzer-window-entity-bpm-stopped-text");
                AddCondition(args, "condition-heart-missing", ent);
            }
            return;
        }

        if (heartEntity.Comp is not { } heart)
            return;

        var state = _heartRate.GetState(heart);
        args.Pulse = state == HeartState.Stopped
            ? Loc.GetString("health-analyzer-window-entity-bpm-stopped-text")
            : Loc.GetString("health-analyzer-window-entity-bpm-value-text", ("bpm", MathF.Round(heart.CurrentRate)));

        var key = state switch
        {
            HeartState.Stopped => "condition-heart-stopped",
            HeartState.Fibrillating => "condition-heart-fibrillating",
            _ => null,
        };
        if (key == null)
            return;

        AddCondition(args, key, ent);
    }

    private void AddCondition(HealthAnalyzerPopulateEvent args, string key, EntityUid body)
    {
        var name = FormattedMessage.EscapeText(Identity.Name(body, EntityManager).Replace('\r', ' ').Replace('\n', ' '));
        args.Conditions.Add(Loc.GetString(key, ("entity", name)));
    }

    private void PopulateRespiration(EntityUid body, ref HealthAnalyzerPopulateEvent args)
    {
        if (_oxygen.GetThreshold(body) is { } threshold &&
            _damage.GetAllDamage(body).DamageDict.TryGetValue(Asphyxiation, out var damage) && damage.Float() >= threshold)
            args.Conditions.Add(Loc.GetString("condition-body-asphyxiation-severe"));
    }
}
