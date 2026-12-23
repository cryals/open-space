using Robust.Shared.Prototypes;

namespace Content.Shared.Store;

/// <summary>
/// Raised when the Syndicate underwear boomerang is bought from an uplink.
/// </summary>
[DataDefinition]
public sealed partial class RandomUnderwearPurchaseEvent : EntityEventArgs
{
    /// <summary>
    /// Components that turn ordinary underwear into a boomerang.
    /// </summary>
    [DataField(required: true)]
    public ComponentRegistry Mechanics = new();

    /// <summary>
    /// Ordinary underwear variants that can be granted to the buyer.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Variants = new();
}
