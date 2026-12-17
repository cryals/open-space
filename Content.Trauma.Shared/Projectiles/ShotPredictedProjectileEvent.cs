// SPDX-License-Identifier: AGPL-3.0-or-later

/* // Arcane-Edit-Start: Server flight replaces Trauma prediction and projectile lag compensation.

namespace Content.Trauma.Shared.Projectiles;

/// <summary>
/// Event sent to the client that shot a predicted projectile.
/// Used to hide the server-spawned one.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShotPredictedProjectileEvent : EntityEventArgs
{
    public NetEntity Projectile;
}
*/ // Arcane-Edit-End
