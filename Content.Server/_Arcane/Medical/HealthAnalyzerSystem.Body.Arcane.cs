using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Medical.Common.Wounds;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    private Dictionary<ProtoId<OrganCategoryPrototype>, WoundableSeverity> GetDiagnosticBodyStates(EntityUid patient)
    {
        var states = _wound.GetWoundableStatesOnBody(patient);
        var parts = new Dictionary<EntityUid, DamageSpecifier>();
        var scan = new HealthAnalyzerPopulateEvent { PartDiagnosticDamage = parts };
        RaiseLocalEvent(patient, ref scan);

        // Use the same per-type maximum as the analyzer totals, without changing surgical integrity.
        foreach (var (part, damage) in parts)
        {
            if (_body.GetCategory(part) is not { } slot ||
                !states.TryGetValue(slot, out var current) || current >= WoundableSeverity.Mangled ||
                !TryComp<WoundableComponent>(part, out var tissue))
                continue;

            var local = FixedPoint2.Zero;
            foreach (var (type, amount) in damage.DamageDict)
            {
                if (amount <= 0)
                    continue;

                EntProtoId id = damage.GetWoundId(type);
                if (ProtoMan.TryIndex(id, out var prototype) &&
                    prototype.TryComp<WoundComponent>(out var wound, Factory) &&
                    (!wound.AffectsIntegrity || wound.IsScar))
                    continue;

                local += amount;
            }

            var remaining = tissue.IntegrityCap - local;
            if (remaining >= tissue.Integrity)
                continue;

            var severity = WoundableSeverity.Mangled;
            foreach (var (level, threshold) in tissue.Thresholds)
            {
                if (remaining >= threshold && level < severity)
                    severity = level;
            }

            if (severity > current)
                states[slot] = severity;
        }

        return states;
    }
}
