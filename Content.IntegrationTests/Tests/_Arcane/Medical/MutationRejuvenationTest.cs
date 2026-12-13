using System.Linq;
using Content.Arcane.Server.Medical.Genetics;
using Content.Shared.Administration.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Trauma.Shared.Genetics.Mutations;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(MutationRejuvenationSystem))]
public sealed class MutationRejuvenationTest : GameTest
{
    private static readonly EntProtoId<MutationComponent> AcidicFlesh = "MutationAcidicFlesh";
    private static readonly EntProtoId<MutationComponent> Swedish = "MutationSwedish";

    [SidedDependency(Side.Server)] private readonly MutationSystem _mutation = null!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = null!;

    [Test]
    public async Task AdminHealingRemovesAcquiredMutationsButKeepsStartingTraits()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHumanoidXeno", TestMap!.GridCoords);
            var mutatable = _mutation.GetMutatable(patient)!.Value;
            var dormant = Enumerable.ToArray(mutatable.Comp.Dormant);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("HumanoidXeno")
                .WithTraitPreference("Swedish", SProtoMan);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                patient, ServerSession!, "CargoTechnician", false, false, 1, EntityUid.Invalid, profile));
            Assert.That(_mutation.GetMutation(mutatable, Swedish), Is.Not.Null);

            Assert.That(_mutation.AddMutation(mutatable.AsNullable(), AcidicFlesh), Is.True);

            _rejuvenate.PerformRejuvenate(patient);
            Assert.That(_mutation.GetMutation(mutatable, AcidicFlesh), Is.Not.Null);

            _rejuvenate.PerformAdminRejuvenate(patient);
            Assert.That(_mutation.GetMutation(mutatable, AcidicFlesh), Is.Null);
            Assert.That(mutatable.Comp.Dormant, Is.EqualTo(dormant));
            Assert.That(_mutation.GetMutation(mutatable, Swedish), Is.Not.Null);

            Assert.That(_mutation.RemoveMutation(mutatable.AsNullable(), Swedish), Is.True);
            Assert.That(_mutation.AddMutation(mutatable.AsNullable(), Swedish, automatic: true), Is.True);
            _rejuvenate.PerformAdminRejuvenate(patient);
            Assert.That(_mutation.GetMutation(mutatable, Swedish), Is.Null);
        });
    }
}
