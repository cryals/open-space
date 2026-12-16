#nullable enable
using System.Globalization;
using System.Linq;
using Content.Client.Popups;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class ChipPatientLocalizationTest
{
    [TestCase("ru-RU", "en-US")]
    [TestCase("en-US", "ru-RU")]
    public async Task KravMagaPreparationUsesThePlayersClientCultureWithoutAServerDuplicate(string serverCulture, string clientCulture)
    {
        CultureInfo? previousServer = null, previousClient = null;
        NetEntity networkUser = default, networkAction = default;
        string? serverExpected = null;
        try
        {
            await Server.WaitPost(() =>
            {
                var locale = Server.ResolveDependency<ILocalizationManager>();
                previousServer = locale.DefaultCulture;
                locale.SetCulture(new CultureInfo(serverCulture));
            });
            await Client.WaitPost(() =>
            {
                var locale = Client.ResolveDependency<ILocalizationManager>();
                previousClient = locale.DefaultCulture;
                locale.SetCulture(new CultureInfo(clientCulture));
            });
            await Server.WaitPost(() =>
            {
                EntProtoId<OrganChipComponent> prototype = "SkillChipKravMaga";
                SEntMan.System<OrganChipSystem>().InstallChip(SPlayer, prototype);
                var action = SComp<ActionsComponent>(SPlayer).Actions.Single(uid =>
                    SComp<MetaDataComponent>(uid).EntityPrototype?.ID == "ActionLegSweep");
                networkUser = SEntMan.GetNetEntity(SPlayer);
                networkAction = SEntMan.GetNetEntity(action);
                serverExpected = Server.ResolveDependency<ILocalizationManager>().GetString("knowledge-combo-prepared", ("move", action));
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                var user = CEntMan.GetEntity(networkUser);
                Assert.That(CEntMan.System<SharedActionsSystem>().TryPerformAction(user,
                    new RequestPerformActionEvent(networkAction)), Is.True);
            });
            await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedActionsSystem>().TryPerformAction(SPlayer,
                new RequestPerformActionEvent(networkAction)), Is.True));
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var action = CEntMan.GetEntity(networkAction);
                var locale = Client.ResolveDependency<ILocalizationManager>();
                var expected = locale.GetString("knowledge-combo-prepared", ("move", action));
                var labels = CEntMan.System<PopupSystem>().WorldLabels;
                Assert.That(labels.Where(label => MatchesPopup(label, expected, locale)).Sum(label => label.Repeats), Is.EqualTo(1),
                    $"Expected: {expected}; received: {string.Join(" | ", labels.Select(label => label.Text))}");
                Assert.That(serverExpected, Is.Not.EqualTo(expected));
                Assert.That(labels.Any(label => MatchesPopup(label, serverExpected!, locale)), Is.False, "Server-culture preparation must not be sent to the client");
            });
        }
        finally
        {
            if (previousClient != null)
                await Client.WaitPost(() => Client.ResolveDependency<ILocalizationManager>().SetCulture(previousClient));
            if (previousServer != null)
                await Server.WaitPost(() => Server.ResolveDependency<ILocalizationManager>().SetCulture(previousServer));
        }
    }
}
