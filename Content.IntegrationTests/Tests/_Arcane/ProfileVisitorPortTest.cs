#nullable enable
using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Shared.Surgery;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.Body;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Medical;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ProfileVisitorPortTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    [Test]
    public async Task ProfileDoctorKeepsNativeJobSpecialsAndBananaClownKeepsItsJob()
    {
        var map = await Pair.CreateTestMap();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        var preferences = Server.ResolveDependency<IServerPreferencesManager>();
        var savedPreferences = preferences.GetPreferences(session.UserId);
        var slot = savedPreferences.SelectedCharacterIndex;
        var previousProfile = savedPreferences.SelectedCharacter;
        Task saveProfile = Task.CompletedTask;
        EntityUid placeholder = default, control = default;
        try
        {
            // Compare the visitor and native job spawn using the same anatomy.
            await Server.WaitPost(() => saveProfile = preferences.SetProfile(session.UserId, slot,
                HumanoidCharacterProfile.DefaultWithSpecies("Human")));
            await saveProfile;

            await Server.WaitAssertion(() =>
            {
                var profile = Server.System<ServerGameTicker>().GetPlayerProfile(session);
                control = Server.System<StationSpawningSystem>().SpawnPlayerMob(
                    map.GridCoords, "MedicalDoctor", profile, null);
                placeholder = SSpawnAtPosition("RandomHumanoidVisitorMedicalDoctor", map.GridCoords);
                Assert.That(Server.System<GhostRoleSystem>().Takeover(session,
                    SComp<GhostRoleComponent>(placeholder).Identifier), Is.True);
            });
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
            {
                var body = session.AttachedEntity;
                Assert.That(body, Is.Not.Null.And.Not.EqualTo(placeholder));
                Assert.That(SEntMan.Deleted(placeholder), Is.True);
                Assert.That(SComp<SurgerySpeedModifierComponent>(body!.Value).SpeedModifier,
                    Is.EqualTo(SComp<SurgerySpeedModifierComponent>(control).SpeedModifier));
                var expected = SComp<CPRTrainingComponent>(control);
                var actual = SComp<CPRTrainingComponent>(body.Value);
                Assert.That((actual.ReviveChance, actual.InhaleChance),
                    Is.EqualTo((expected.ReviveChance, expected.InhaleChance)));
                var expectedSkills = ChipPrototypes(control);
                var actualSkills = ChipPrototypes(body.Value);
                TestContext.Out.WriteLine($"Native skills=[{string.Join(",", expectedSkills)}]; visitor skills=[{string.Join(",", actualSkills)}]");
                Assert.That(expectedSkills, Is.Not.Empty);
                Assert.That(actualSkills, Is.EquivalentTo(expectedSkills));
                var banana = SSpawnAtPosition("RandomHumanoidClownTroupeBanana", map.GridCoords);
                Assert.That(SComp<GhostRoleComponent>(banana).JobProto?.Id, Is.EqualTo("Clown"));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                Server.PlayerMan.SetAttachedEntity(session, previous);
                saveProfile = preferences.SetProfile(session.UserId, slot, previousProfile);
            });
            await saveProfile;
        }
    }

    private string?[] ChipPrototypes(EntityUid body)
    {
        var dock = Server.System<BodySystem>().GetOrgan(body, NeurodockSystem.Category);
        Assert.That(dock, Is.Not.Null);
        return SComp<OrganChipContainerComponent>(dock!.Value).Container.ContainedEntities
            .Select(chip => SComp<MetaDataComponent>(chip).EntityPrototype?.ID).ToArray();
    }
}
