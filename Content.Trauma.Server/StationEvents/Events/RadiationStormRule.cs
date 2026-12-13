// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.StationEvents.Events;
using Content.Trauma.Server.StationEvents.Components;
// Arcane-Start
using Content.Server.StationEvents;
using Content.Server.StationEvents.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Station.Components;
using Content.Shared.StatusEffectNew;
// Arcane-End

namespace Content.Trauma.Server.StationEvents.Events;

// amazing neglect of ecs wizden
// Arcane-Edit-Start: Validate staff and round time before scheduling any weather.
public sealed partial class RadiationStormRule : StationEventSystem<RadiationStormRuleComponent>
{
    [Dependency] private EventManagerSystem _events = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    protected override void Added(Entity<RadiationStormRuleComponent, GameRuleComponent> ent, ref GameRuleAddedEvent args)
    {
        if (CanScheduleStorm(ent))
            base.Added(ent, ref args);
    }

    protected override void Started(Entity<RadiationStormRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);

        if (!CanScheduleStorm(ent) ||
            !Station.TryGetRandomStation<StationEventEligibleComponent>(out var station) ||
            Station.GetStationGridUid((station.Value.Owner, station.Value.Comp1)) is not { } grid ||
            Transform(grid).MapUid is not { } map)
            return;

        _status.TryUpdateStatusEffectDuration(map, ent.Comp1.WeatherScheduler, null);
    }

    private bool CanScheduleStorm(EntityUid rule)
        => TryComp<StationEventComponent>(rule, out var stationEvent) &&
            _events.MeetsStartRequirements(stationEvent, GameTicker.RoundDuration());
}
// Arcane-Edit-End
