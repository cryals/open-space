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
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[]
                     {
                         "ERTLeader", "ERTChaplain", "ERTEngineer", "ERTSecurity",
                         "ERTMedical", "ERTJanitor", "CBURN", "DeathSquad",
                     })
            {
                var job = SProtoMan.Index<JobPrototype>(id);
                var body = SSpawn("MobHuman");
                foreach (var special in job.Special.Where(s => s is RoleKnowledgeSpecial or NeurodockSpecial or OrganChipsSpecial))
                    special.AfterEquip(body);
                var dock = job.Special.OfType<NeurodockSpecial>().Single().Prototype;
                var chips = job.Special.OfType<OrganChipsSpecial>().SelectMany(special => special.Chips);
                Assert.That(dock.Id, Is.EqualTo(Shielded.Id), id);
                Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(Shielded.Id), id);
                Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                    Is.EquivalentTo(chips.Select(chip => chip.Id)), id);
                SDel(body);
            }
        });
    }

    [Test]
    public async Task AntagonistProfilesInitializeTheirDockBeforeChips()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var (specifier, isAbductor) in new[]
                     {
                         ("SpaceNinja", false), ("NukeopsOperative", false), ("NukeopsCommander", false),
                         ("LoneOp", false), ("NukeopsMedic", false), ("HonkopsOperative", false),
                         ("HonkopsCommander", false), ("HonkopsMedic", false), ("Wizard", false),
                         ("Contractor", false), ("PirateCaptain", false), ("AbductorScientist", true),
                         ("AbductorAgent", true), ("LoneAbductor", true),
                     })
            {
                var bodyPrototype = isAbductor ? "MobAbductor" : "MobHuman";
                var expectedDock = isAbductor ? Alien.Id : Shielded.Id;
                var profile = SProtoMan.Index<AntagSpecifierPrototype>(specifier).Components["SkillLoadout"];
                var overrides = new ComponentRegistry { ["SkillLoadout"] = profile };
                var body = SEntMan.SpawnAtPosition(bodyPrototype, map.GridCoords, overrides);
                var settings = (SkillLoadoutComponent) profile.Component;
                Assert.That(settings.Neurodock?.Id, Is.EqualTo(expectedDock), specifier);
                Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(expectedDock), specifier);
                Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                    Is.EquivalentTo(settings.Chips.Select(chip => chip.Id)), specifier);
                SDel(body);
            }
        });
    }

    [Test]
    public async Task MedicalTechfabOffersStandardImmediatelyAndExperimentalThroughResearch()
    {
        await Server.WaitAssertion(() =>
        {
            var lathe = (LatheComponent) SProtoMan.Index(MedicalTechfab).Components["Lathe"].Component;
            var defaults = lathe.StaticPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            var researchable = lathe.DynamicPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            Assert.That(defaults, Does.Contain("OrganNeurodockStandard").And.Not.Contain("OrganNeurodockExperimental"));
            Assert.That(researchable, Does.Contain("OrganNeurodockExperimental"));
            var technology = SProtoMan.Index(ExperimentalSurgery);
            Assert.That(technology.RecipeUnlocks.Select(id => id.Id), Does.Contain("OrganNeurodockExperimental"));
        });
    }
}
