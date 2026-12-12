using System.Linq;
using Content.Arcane.Server.Medical.Genetics;
using Content.Shared.Administration.Systems;
using Content.Trauma.Shared.Genetics.Mutations;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(MutationRejuvenationSystem))]
public sealed class MutationRejuvenationTest : GameTest
{
    private static readonly EntProtoId<MutationComponent> AcidicFlesh = "MutationAcidicFlesh";

    [SidedDependency(Side.Server)] private readonly MutationSystem _mutation = null!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = null!;

    [Test]
    public async Task AdminHealingRemovesAcquiredMutationWithoutClearingDormantGenes()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHumanoidXeno", TestMap!.GridCoords);
            var mutatable = _mutation.GetMutatable(patient)!.Value;
            var dormant = Enumerable.ToArray(mutatable.Comp.Dormant);

            Assert.That(_mutation.AddMutation(mutatable.AsNullable(), AcidicFlesh), Is.True);

            _rejuvenate.PerformRejuvenate(patient);
            Assert.That(_mutation.GetMutation(mutatable, AcidicFlesh), Is.Not.Null);

            _rejuvenate.PerformAdminRejuvenate(patient);
            Assert.That(_mutation.GetMutation(mutatable, AcidicFlesh), Is.Null);
            Assert.That(mutatable.Comp.Dormant, Is.EqualTo(dormant));
        });
    }
}
