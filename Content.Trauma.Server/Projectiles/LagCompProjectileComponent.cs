// SPDX-License-Identifier: AGPL-3.0-or-later

/* // Arcane-Edit-Start: Server flight replaces Trauma prediction and projectile lag compensation.
using Robust.Shared.Player;

namespace Content.Trauma.Server.Projectiles;

/// <summary>
/// Applies lag compensation to a projectile, allowing it to hit targets based on
/// where they were when the shooter saw them according to their ping.
/// </summary>
[RegisterComponent]
public sealed partial class LagCompProjectileComponent : Component
{
    /// <summary>
    /// The player that shot this projectile.
    /// </summary>
    [ViewVariables]
    public ICommonSession? ShooterSession;

    /// <summary>
    /// The mob that shot the projectile.
    /// </summary>
    [DataField]
    public EntityUid Shooter;

    /// <summary>
    /// Entities currently being considered for lag compensated collision.
    /// </summary>
    /// <remarks>
    /// No point being a datafield because the session won't persist it's useless without it
    /// </remarks>
    [ViewVariables]
    public HashSet<EntityUid> Targets = new();
}
*/ // Arcane-Edit-End
