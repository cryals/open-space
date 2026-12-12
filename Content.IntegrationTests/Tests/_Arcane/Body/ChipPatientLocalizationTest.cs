#nullable enable
using System.Globalization;
using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Verbs;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class ChipPatientLocalizationTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private static readonly EntProtoId<OrganChipComponent> Chip = "SkillChipShootingT1";

    [TestCase("ru-RU", "en-US", false)]
    [TestCase("en-US", "ru-RU", true)]
    public async Task PatientSeesChipOperationInTheirClientCulture(string serverCulture, string clientCulture, bool removing)
    {
        CultureInfo? previousServer = null, previousClient = null;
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
            await SpawnTarget("MobHuman");
            var surgeon = STarget!.Value;
            NetEntity networkSurgeon = default;
            await Server.WaitPost(() =>
            {
                SEntMan.EnsureComponent<BypassInteractionChecksComponent>(surgeon);
                networkSurgeon = SEntMan.GetNetEntity(surgeon);
                if (removing)
                    SEntMan.System<OrganChipSystem>().InstallChip(SPlayer, Chip);
            });
            await Pair.RunTicksSync(5);
            await Server.WaitPost(() =>
            {
                if (removing)
                {
                    var verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(SPlayer, surgeon, typeof(InteractionVerb));
                    var remove = verbs.Single(verb => verb.Category == OrganChipSystem.ChipsCategory && !verb.Disabled);
                    Assert.That(remove.Act, Is.Not.Null);
                    remove.Act!();
                }
                else
                {
                    var chip = SSpawnAtPosition(Chip, SComp<TransformComponent>(surgeon).Coordinates);
                    Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(surgeon, chip), Is.True);
                    var use = new InteractUsingEvent(surgeon, chip, SPlayer, SComp<TransformComponent>(SPlayer).Coordinates);
                    SEntMan.EventBus.RaiseLocalEvent(SPlayer, use);
                    Assert.That(use.Handled, Is.True);
                }
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                var user = CEntMan.GetEntity(networkSurgeon);
                var locale = Client.ResolveDependency<ILocalizationManager>();
                Assert.That(locale.DefaultCulture?.Name, Is.EqualTo(clientCulture));
                var key = removing ? "organ-chip-remove-target" : "organ-chip-insert-target";
                var expected = locale.GetString(key, ("user", Identity.Name(user, CEntMan)));
                var labels = CEntMan.System<PopupSystem>().WorldLabels;
                Assert.That(labels.Any(label => label.Text == expected), Is.True,
                    $"Expected: {expected}; received: {string.Join(" | ", labels.Select(label => label.Text))}");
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
