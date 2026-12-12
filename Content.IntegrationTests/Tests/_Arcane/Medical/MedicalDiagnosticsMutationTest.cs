using System.Linq;
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Arcane.Shared.Medical.HealthAnalyzer;
using Content.Trauma.Shared.Genetics.Mutations;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(MedicalDiagnosticsSystem))]
public sealed class MedicalDiagnosticsMutationTest : GameTest
{
    private static readonly EntProtoId<MutationComponent> AcidicFlesh = "MutationAcidicFlesh";
    private static readonly EntProtoId<MutationComponent> Cough = "MutationCough";
    private static readonly EntProtoId<MutationComponent> ColdWeakness = "MutationColdWeakness";

    [SidedDependency(Side.Server)] private readonly MutationSystem _mutation = null!;

    [Test]
    public async Task ScanListsOnlyEnabledActiveMutationsInOneCondition()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHumanoidXeno", TestMap!.GridCoords);
            var genetics = _mutation.GetMutatable(patient)!.Value.AsNullable();

            Assert.That(_mutation.AddMutation(genetics, ColdWeakness), Is.True);
            Assert.That(ScanMutations(patient), Is.Empty);

            Assert.That(_mutation.AddMutation(genetics, Cough), Is.True);
            Assert.That(_mutation.AddMutation(genetics, AcidicFlesh), Is.True);
            var line = ScanMutations(patient).Single();
            var names = new[] { SProtoMan.Index((EntProtoId) AcidicFlesh).Name, SProtoMan.Index((EntProtoId) Cough).Name };
            Array.Sort(names, StringComparer.CurrentCulture);
            Assert.That(line, Is.EqualTo(Loc.GetString("arcane-health-analyzer-mutations", ("mutations", string.Join(", ", names)))));
        });
    }

    private string[] ScanMutations(EntityUid patient)
    {
        var scan = new HealthAnalyzerPopulateEvent();
        SEntMan.EventBus.RaiseLocalEvent(patient, ref scan);
        return scan.Conditions.Where(condition => condition.StartsWith("[color=#C49BFF]", StringComparison.Ordinal)).ToArray();
    }
}
