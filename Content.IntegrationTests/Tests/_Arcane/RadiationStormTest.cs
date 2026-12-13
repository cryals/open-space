using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Server.GameTicking;
using Content.Server.StationEvents.Components;
using Content.Shared.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.StationEvents;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Trauma.Server.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(WeatherSchedulerSystem))]
public sealed class RadiationStormTest : GameTest
{
    private static readonly EntProtoId Stormfront = "RadiationStormfrontRule";
    private static readonly EntProtoId Scheduler = "WeatherSchedulerRadiationStorm";
    private static readonly EntProtoId HazardousWeather = "WeatherRadiationStorm";

    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _effects = null!;

    [Test]
    public async Task StormRequiresGeneticistAtThirtyMinutesAndExpiresWhenClearingBegins()
    {
        await OverrideCVar(Side.Server, CCVars.EventsEnabled, true);
        await OverrideCVar(Side.Server, GoobCVars.StationEventSpeedup, 2f);
        await Pair.CreateTestMap();
        var map = TestMap!.MapUid;
        EntityUid scheduler = default;

        await Server.WaitPost(() =>
        {
            VerifyStormfrontTiming();
            VerifySelection();
            Assert.That(_effects.TrySetStatusEffectDuration(map, Scheduler, out var effect), Is.True);
            scheduler = effect.Value;
        });

        await Server.WaitRunTicks(Pair.SecondsToTicks(40) + 2);

        await Server.WaitPost(() =>
        {
            Assert.That(_effects.TryGetTime(map, HazardousWeather, out var weather), Is.True);
            Assert.That(weather.EndEffectTime, Is.EqualTo(SComp<WeatherSchedulerComponent>(scheduler).NextUpdate));
        });
    }

    private void VerifyStormfrontTiming()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        Assert.That(ticker.StartGameRule(Stormfront, out var rule), Is.True);
        var uid = rule!.Value.Owner;
        try
        {
            var scheduler = SComp<BasicStationEventSchedulerComponent>(uid);
            var initial = scheduler.TimeUntilNextEvent;
            Assert.That(initial, Is.InRange(1800f, 2100f));
            SEntMan.System<BasicStationEventSchedulerSystem>().Update(5f);
            Assert.That(scheduler.TimeUntilNextEvent, Is.EqualTo(initial - 5f),
                "A doubled global event speed must not advance the stormfront clock faster.");
        }
        finally
        {
            ticker.EndGameRule(uid);
            SEntMan.DeleteEntity(uid);
        }
    }

    private void VerifySelection()
    {
        var events = SEntMan.System<EventManagerSystem>();
        (EntProtoId, double)[] pool = [("RadiationStormRule", 1)];
        var minimumTime = TimeSpan.FromMinutes(30);
        bool CanSelect(TimeSpan roundTime) => events.ListLimitedEvents(pool, roundTime, playerCount: 100).Any();

        Assert.That(CanSelect(minimumTime), Is.False, "No connected geneticist at 30:00.");
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        var body = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var minds = SEntMan.System<SharedMindSystem>();
        var mind = minds.CreateMind(session.UserId);
        try
        {
            minds.TransferTo(mind, body);
            SEntMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "Geneticist");
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(CanSelect(minimumTime - TimeSpan.FromSeconds(1)), Is.False, "Geneticist present at 29:59.");
            Assert.That(CanSelect(minimumTime), Is.True, "Geneticist present at 30:00.");
            SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(CanSelect(minimumTime), Is.False, "A connected but dead geneticist does not count.");
        }
        finally
        {
            minds.WipeMind(mind);
            Server.PlayerMan.SetAttachedEntity(session, previous);
            SEntMan.DeleteEntity(body);
        }
    }
}
