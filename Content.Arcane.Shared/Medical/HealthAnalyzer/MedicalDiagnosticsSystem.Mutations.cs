using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Shared.Tag;
using Content.Trauma.Shared.Genetics.Mutations;

namespace Content.Arcane.Shared.Medical.HealthAnalyzer;

public sealed partial class MedicalDiagnosticsSystem
{
    private static readonly ProtoId<TagPrototype> DiagnosableMutation = "MedicalScannerMutation";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private TagSystem _tags = default!;

    private void PopulateMutations(EntityUid patient, ref HealthAnalyzerPopulateEvent args)
    {
        if (!TryComp<MutatableComponent>(patient, out var genetics))
            return;

        List<string>? names = null;
        foreach (var id in genetics.Mutations.Keys)
        {
            if (!_prototypes.TryIndex(id, out var prototype) ||
                !prototype.TryComp<TagComponent>(out var tags, EntityManager.ComponentFactory) ||
                !_tags.HasTag(tags, DiagnosableMutation))
                continue;

            (names ??= []).Add(FormattedMessage.EscapeText(prototype.Name));
        }

        if (names == null)
            return;

        names.Sort(StringComparer.CurrentCulture);
        args.Conditions.Add(Loc.GetString("arcane-health-analyzer-mutations", ("mutations", string.Join(", ", names))));
    }
}
