using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Client.HealthAnalyzer.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Shared.Body;
using Content.Shared.Body;
using Content.Shared.MedicalScanner;
using Content.Shared.Paper;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed class NeurodockScannerTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase("OrganNeurodockExperimental")]
    public async Task RealScannerUiAndPrintedReportExcludeTheDock(string prototype)
    {
        var target = await SpawnTarget("MobAbductor");
        var analyzer = await PlaceInHands("HandheldHealthAnalyzer");
        var expectedOrgans = 0;
        await Server.WaitAssertion(() =>
        {
            var patient = SEntMan.GetEntity(target);
            Assert.That(Server.System<NeurodockSystem>().SetStartingDock(patient, prototype), Is.Not.Null);
            expectedOrgans = Server.System<BodySystem>().GetOrgans<InternalChildOrganComponent>(patient)
                .Count(o => o.Comp.IntegrityCap > 0);
            Assert.That(expectedOrgans, Is.Positive);
        });
        await Interact();
        await Pair.RunTicksSync(60);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CUiSys.TryGetOpenUi<HealthAnalyzerBoundUserInterface>(CEntMan.GetEntity(analyzer), HealthAnalyzerUiKey.Key, out _), Is.True);
            Assert.That(TryFindWindow<HealthAnalyzerWindow>(out var window), Is.True);
            var rows = window!.FindControl<HealthAnalyzerControl>("HealthAnalyzer").FindControl<BoxContainer>("OrgansContainer");
            Assert.That(rows.ChildCount, Is.EqualTo(expectedOrgans));
        });
        await SendBui(HealthAnalyzerUiKey.Key, new HealthAnalyzerPrintReportMessage(), analyzer);
        await Server.WaitAssertion(() =>
        {
            var report = SEntMan.AllEntities<PaperComponent>().Single(p => p.Comp.Content.Contains("["));
            var text = report.Comp.Content.ToLowerInvariant();
            Assert.That(text, Does.Not.Contain("нейродок").And.Not.Contain("neural dock"));
            Assert.That(text, Does.Contain(Loc.GetString("health-analyzer-report-organs").ToLowerInvariant()));
        });
    }
}
