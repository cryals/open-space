using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.Shared.Antag;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Content.Shared.Roles;
using Content.Trauma.Shared.Jobs;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    private static readonly EntProtoId MedicalTechfab = "MedicalTechFab";
    private static readonly ProtoId<TechnologyPrototype> ExperimentalSurgery = "ExperimentalSurgery";

    [Test]
    public async Task ResponseJobsInstallShieldedDockBeforeAnyStartingChips()
    {
        foreach (var id in new[]
                 {
                     "ERTLeader",
                     "ERTChaplain",
                     "ERTEngineer",
                     "ERTSecurity",
                     "ERTMedical",
                     "ERTJanitor",
                     "CBURN",
                     "DeathSquad",
                 })
        {
            await Server.WaitAssertion(() =>
            {
                var job = SProtoMan.Index<JobPrototype>(id);
                var body = SSpawn("MobHuman");
                foreach (var special in job.Special.Where(s => s is RoleKnowledgeSpecial or NeurodockSpecial or OrganChipsSpecial))
                    special.AfterEquip(body);
                Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo(Shielded.Id));
                Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
                Assert.That(Chips(Dock(body)).Container.Count, Is.EqualTo(id == "DeathSquad" ? 0 : 3));
            });
        }
    }

    [Test]
    public async Task AntagonistProfilesInitializeTheirDockBeforeChips()
    {
        foreach (var (specifier, bodyPrototype, dockPrototype, count) in new[]
                 {
                     ("SpaceNinja", "MobHuman", "OrganNeurodockShielded", 3),
                     ("NukeopsOperative", "MobHuman", "OrganNeurodockShielded", 0),
                     ("NukeopsCommander", "MobHuman", "OrganNeurodockShielded", 0),
                     ("LoneOp", "MobHuman", "OrganNeurodockShielded", 0),
                     ("NukeopsMedic", "MobHuman", "OrganNeurodockShielded", 1),
                     ("HonkopsOperative", "MobHuman", "OrganNeurodockShielded", 1),
                     ("HonkopsCommander", "MobHuman", "OrganNeurodockShielded", 1),
                     ("HonkopsMedic", "MobHuman", "OrganNeurodockShielded", 2),
                     ("Wizard", "MobHuman", "OrganNeurodockShielded", 0),
                     ("Contractor", "MobHuman", "OrganNeurodockShielded", 0),
                     ("PirateCaptain", "MobHuman", "OrganNeurodockShielded", 3),
                     ("AbductorScientist", "MobAbductor", "OrganNeurodockAbductor", 3),
                     ("AbductorAgent", "MobAbductor", "OrganNeurodockAbductor", 3),
                     ("LoneAbductor", "MobAbductor", "OrganNeurodockAbductor", 3),
                 })
        {
            var map = await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var profile = SProtoMan.Index<AntagSpecifierPrototype>(specifier).Components["SkillLoadout"];
                var overrides = new ComponentRegistry { ["SkillLoadout"] = profile };
                var body = SEntMan.SpawnAtPosition(bodyPrototype, map.GridCoords, overrides);
                Assert.That(SComp<SkillLoadoutComponent>(body).Neurodock?.Id, Is.EqualTo(dockPrototype));
                Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo(dockPrototype));
                Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
                Assert.That(Chips(Dock(body)).Container.Count, Is.EqualTo(count));
                SDel(body);
            });
        }
    }

    [Test]
    public async Task MedicalTechfabOffersStandardImmediatelyAndExperimentalThroughLateResearch()
    {
        await Server.WaitAssertion(() =>
        {
            var lathe = (LatheComponent) SProtoMan.Index(MedicalTechfab).Components["Lathe"].Component;
            var defaults = lathe.StaticPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            var researchable = lathe.DynamicPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            Assert.That(defaults, Does.Contain("OrganNeurodockStandard").And.Not.Contain("OrganNeurodockExperimental"));
            Assert.That(researchable, Does.Contain("OrganNeurodockExperimental"));
            var technology = SProtoMan.Index(ExperimentalSurgery);
            Assert.That(technology.Tier, Is.EqualTo(3));
            Assert.That(technology.RecipeUnlocks.Select(id => id.Id), Does.Contain("OrganNeurodockExperimental"));
        });
    }
}
