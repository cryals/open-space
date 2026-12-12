using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.StatusEffectNew;
using Content.Trauma.Server.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(WeatherSchedulerSystem))]
public sealed class RadiationStormTest : GameTest
{
    private static readonly EntProtoId Scheduler = "WeatherSchedulerRadiationStorm";
    private static readonly EntProtoId HazardousWeather = "WeatherRadiationStorm";

    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _effects = null!;

    [Test]
    public async Task HazardousWeatherExpiresWhenClearingBegins()
    {
        await Pair.CreateTestMap();
        var map = TestMap!.MapUid;
        EntityUid scheduler = default;

        await Server.WaitPost(() =>
        {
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
}
