using System.Collections.Generic;
using System.Linq;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Content.Trauma.Common.Knowledge;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

public sealed partial class CharacterCustomizationTest
{
    [Test]
    public async Task LegacyDatabaseKnowledgeDoesNotResetTheCharacter()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var db = new ServerDbSqlite(() => options, true, Server.Resolve<IConfigurationManager>(), true,
            Server.Resolve<ILogManager>().GetSawmill("db.ops"),
            Server.Resolve<Robust.Shared.Serialization.Manager.ISerializationManager>(), false);
        try
        {
            foreach (var (first, firstLevel, second, secondLevel, remaining) in new[]
                     {
                         ("LiteracyKnowledge", 100, "ShootingKnowledge", 1, 1),
                         ("ShootingKnowledge", 100, "ThrowingKnowledge", 0, 0),
                         ("ShootingKnowledge", 2, "ThrowingKnowledge", 1, 0),
                     })
            {
                var user = new NetUserId(Guid.NewGuid());
                var manager = (ServerPreferencesManager) Server.Resolve<IServerPreferencesManager>();
                HumanoidCharacterProfile seed = null!;
                await Server.WaitPost(() => seed = new HumanoidCharacterProfile().WithName("Legacy Skill Tester")
                    .WithAge(37).WithFlavorText("Preserved biography")
                    .WithKnowledge(new KnowledgeProfile(new Dictionary<EntProtoId, int>
                    {
                        [first] = firstLevel, [second] = secondLevel,
                    })));
                await db.InitPrefsAsync(user, seed);
                var stored = (await db.GetPlayerPreferencesAsync(user))!.Profiles.Single();
                await Server.WaitAssertion(() =>
                {
                    var canonical = manager.ConvertProfiles(stored);
                    var presented = canonical.Validated(ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
                    Assert.Multiple(() =>
                    {
                        Assert.That(canonical.Knowledge.Mastery, Has.Count.EqualTo(remaining));
                        Assert.That(presented.Knowledge.Mastery, Has.Count.EqualTo(remaining));
                        Assert.That(presented.Name, Is.EqualTo("Legacy Skill Tester"));
                        Assert.That(presented.Age, Is.EqualTo(37));
                        Assert.That(presented.FlavorText, Is.EqualTo("Preserved biography"));
                    });
                });
            }
        }
        finally
        {
            db.Shutdown();
        }
    }
}
