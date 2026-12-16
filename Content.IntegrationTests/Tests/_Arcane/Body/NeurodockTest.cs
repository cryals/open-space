using System.Linq;
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Server.Medical;
using Content.Shared.Body;
using Content.Shared.Contraband;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.Humanoid.Prototypes;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Body;

[TestOf(typeof(NeurodockSystem))]
public sealed partial class NeurodockTest : GameTest
{
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private static readonly EntProtoId<NeurodockComponent> Experimental = "OrganNeurodockExperimental";
    private static readonly EntProtoId<NeurodockComponent> Alien = "OrganNeurodockAbductor";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly BodyPartSystem _parts = null!;
    [SidedDependency(Side.Server)] private readonly NeurodockSystem _docks = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly OrganChipSystem _chips = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;
    [SidedDependency(Side.Server)] private readonly SharedEmpSystem _emp = null!;

    private EntityUid Dock(EntityUid body) => _body.GetOrgan(body, NeurodockSystem.Category)!.Value;
    private OrganChipContainerComponent Chips(EntityUid dock) => SComp<OrganChipContainerComponent>(dock);
    private int Bonus(EntityUid body) => _knowledge.GetKnowledge(_knowledge.GetContainer(body)!.Value,
        Shooting)!.Value.Comp.TemporaryLevel;

    private EntityUid Install(EntityUid body, EntProtoId<OrganChipComponent> prototype)
    {
        _chips.InstallChip(body, prototype);
        return Chips(Dock(body)).Container.ContainedEntities.Single(chip =>
            SComp<MetaDataComponent>(chip).EntityPrototype!.ID == prototype.Id);
    }

    [Test]
    public async Task EverySkillChipTargetsOnlyTheDockAndHasNoIndependentEmpFailure()
    {
        await Server.WaitAssertion(() =>
        {
            var chips = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.Components.ContainsKey("SkillChipModifiers")).ToArray();
            Assert.That(chips, Is.Not.Empty);
            foreach (var prototype in chips)
            {
                var chip = (OrganChipComponent) prototype.Components["OrganChip"].Component;
                Assert.That(chip.Parents, Is.EqualTo(new[] { NeurodockSystem.Category }), prototype.ID);
                Assert.That(prototype.Components.ContainsKey("Cybernetics"), Is.False, prototype.ID);
            }
        });
    }

    [Test]
    public async Task CrewAndSpecialHumanoidSpeciesHaveAnEmptyStandardDockInTheirConfiguredPart()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart ||
                         s.ID is "Abductor" or "BananaMen" or "Decapoid" or "Gingerbread" or "Skeleton" or "Shadow" or "Shadowling" or "Shattered"))
            {
                var body = SSpawn(species.Prototype);
                var dock = Dock(body);
                var config = SComp<NeurodockBodyComponent>(body);
                Assert.Multiple(() =>
                {
                    Assert.That(SComp<MetaDataComponent>(dock).EntityPrototype!.ID, Is.EqualTo("OrganNeurodockStandard"), species.ID);
                    Assert.That(Chips(dock).Container.Count, Is.Zero, species.ID);
                    Assert.That(_parts.GetParentPart(dock), Is.EqualTo(_body.GetOrgan(body, config.Parent)), species.ID);
                    Assert.That(_parts.HasOrganSlot(_body.GetOrgan(body, config.Parent)!.Value, NeurodockSystem.Category), Is.True, species.ID);
                });
                SDel(body);
            }
        });
    }

    [Test]
    public async Task SlotIsInTheHeadOrTheBrainlessSpeciesChest()
    {
        foreach (var (prototype, parent) in new[]
                 {
                     ("MobHuman", "Head"),
                     ("MobMilira", "Head"),
                     ("MobSlimePerson", "Torso"),
                     ("MobIPC", "Torso"),
                 })
        {
            await Server.WaitAssertion(() =>
            {
                var body = SSpawn(prototype);
                Assert.That(_parts.GetParentPart(Dock(body)), Is.EqualTo(_body.GetOrgan(body, parent)));
                Assert.That(_body.GetOrgans<OrganChipContainerComponent>(body), Has.Count.EqualTo(1));
                if (_knowledge.GetContainer(body) is { } knowledge)
                    Assert.That(SEntMan.HasComponent<OrganChipContainerComponent>(knowledge), Is.False);
            });
        }
    }

    [Test]
    public async Task NonHumanoidsHaveNoDockAndCannotReceiveOne()
    {
        foreach (var prototype in new[] { "MobMonkey", "MobMouse", "MobDragon", "BorgChassisGeneric" })
        {
            await Server.WaitAssertion(() =>
            {
                var body = SSpawn(prototype);
                var dock = SSpawn("OrganNeurodockStandard");
                Assert.That(_body.GetOrgan(body, NeurodockSystem.Category), Is.Null);
                Assert.That(SEntMan.HasComponent<NeurodockBodyComponent>(body), Is.False);
                if (_body.GetOrgan(body, "Head") is { } head)
                    _parts.TryAddSlot(head, NeurodockSystem.Category);
                Assert.That(_body.InsertOrgan(body, dock), Is.False);
            });
        }
    }

    [Test]
    public async Task DocksHaveNoHealthOrScannerData()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var prototype in new[]
                     {
                         "OrganNeurodockStandard",
                         "OrganNeurodockExperimental",
                         "OrganNeurodockShielded",
                         "OrganNeurodockAbductor",
                     })
            {
                var body = SSpawnAtPosition("MobAbductor", map.GridCoords);
                var dock = _docks.SetStartingDock(body, prototype)!.Value;
                Assert.That(SEntMan.HasComponent<DamageableComponent>(dock), Is.False);
                Assert.That(SEntMan.HasComponent<InternalChildOrganComponent>(dock), Is.False);
                Assert.That(SComp<OrganComponent>(dock).Internal, Is.True);
                if (prototype == Shielded.Id)
                    Assert.That(SComp<ContrabandComponent>(dock).Severity.Id, Is.EqualTo("Major"));
                // These are also the report printer's organ and body-part enumerations.
                Assert.That(_body.GetInternalOrgans(body).Select(o => o.Owner), Does.Not.Contain(dock));
                Assert.That(_body.GetExternalOrgans(body).Select(o => o.Owner), Does.Not.Contain(dock));
                var scanner = Server.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState((EntityUid?) body, null);
                Assert.That(scanner.Body!.Keys, Does.Not.Contain(NeurodockSystem.Category));
                var diagnostics = new HealthAnalyzerPopulateEvent { PartDiagnosticDamage = new() };
                SEntMan.EventBus.RaiseLocalEvent(body, ref diagnostics);
                Assert.That(diagnostics.PartDiagnosticDamage.Keys, Does.Not.Contain(dock));
            }
        });
    }

    [Test]
    public async Task ChipInsertionEnforcesTheConfiguredCapacity()
    {
        EntProtoId[] prototypes =
        [
            "SkillChipShootingT1", "SkillChipFirstAidT1", "SkillChipEngineeringT1",
            "SkillChipThrowingT1", "SkillChipSurgeryT1",
        ];
        await Server.WaitAssertion(() =>
        {
            foreach (var capacity in new[] { 1, 4 })
            {
                var body = SSpawn("MobHuman");
                var container = Chips(Dock(body));
                container.Limit = capacity;
                for (var index = 0; index <= capacity; index++)
                {
                    var chip = SSpawn(prototypes[index]);
                    Assert.That(_containers.Insert(chip, container.Container), Is.EqualTo(index < capacity),
                        $"Chip {index + 1} with capacity {capacity}");
                }

                Assert.That(container.Container.Count, Is.EqualTo(capacity));
                var installed = container.Container.ContainedEntities.First();
                Assert.That(_containers.Remove(installed, container.Container), Is.True);
                Assert.That(_containers.Insert(installed, container.Container), Is.True,
                    "Removing a chip must free capacity again.");
                Assert.That(container.Container.Count, Is.EqualTo(capacity));
            }
        });
    }
}
