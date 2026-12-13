using Content.Server.StationEvents.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Enums;

namespace Content.Server.StationEvents;

public sealed partial class EventManagerSystem
{
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>
    /// Checks the unscaled round time and any required active crew role.
    /// </summary>
    public bool MeetsStartRequirements(StationEventComponent stationEvent, TimeSpan roundTime)
    {
        if (roundTime < stationEvent.MinimumRoundTime)
            return false;

        if (stationEvent.RequiredActiveJob is not { } requiredJob)
            return true;

        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status == SessionStatus.InGame &&
                session.AttachedEntity is { } body &&
                _mobState.IsAlive(body) &&
                _minds.TryGetMind(body, out var mind, out _) &&
                _jobs.MindTryGetJob(mind, out var job) &&
                job.ID == requiredJob)
                return true;
        }

        return false;
    }
}
