using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Boomerang;

/// <summary>
/// Makes a boomerang pass through mobs instead of turning around on the first body it hits.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class PiercingBoomerangComponent : Component
{
    /// <summary>
    /// Multiplier applied to the damage of every subsequent hit.
    /// </summary>
    [DataField]
    public float DamageFalloff = 0.8f;

    [AutoNetworkedField]
    public int HitCount;
}
