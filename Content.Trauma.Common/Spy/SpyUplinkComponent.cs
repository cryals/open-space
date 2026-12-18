// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Trauma.Common.Spy;

/// <summary>
/// <!-- Arcane-Edit-Start -->
/// Added to a PDA so spies can view bounties and collect rewards.
/// <!-- Arcane-Edit-End -->
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SpyUplinkComponent : Component
{
    public override bool SessionSpecific => true;

    /// <summary>
    /// Rewards that are available for collection
    /// Either SpyRewardPrototype or ListingPrototype
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<string> AvailableRewards = new();

    /// <summary>
    /// Mind of whoever owns it, used for examine info
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? OwnerMind;

    /// <summary>
    /// Spy gamerule
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Rule;

    [DataField]
    public SoundSpecifier StealStartSound = new SoundPathSpecifier("/Audio/_Trauma/Effects/pshoom.ogg");

    [DataField]
    public SoundSpecifier StealEndSound = new SoundPathSpecifier("/Audio/_Trauma/Effects/wewewew.ogg");
}
