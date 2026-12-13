using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Store;

/// <summary>
/// Purchase and unused-state snapshot for the uplink's partial refund interaction.
/// Monetary ownership remains in the store's common purchase receipt.
/// </summary>
[RegisterComponent]
public sealed partial class UplinkRefundableComponent : Component
{
    /// <summary>The authoritative store that supplied this physical product.</summary>
    [DataField]
    public EntityUid OriginalUplink;

    /// <summary>Integer-floor 80% of the actual telecrystal price paid.</summary>
    [DataField]
    public FixedPoint2 RefundAmount;

    /// <summary>Whether a source-defined use has permanently invalidated the partial refund.</summary>
    [DataField]
    public bool IsUsed;

    /// <summary>The currency captured at purchase; currently only telecrystals are eligible.</summary>
    [DataField]
    public ProtoId<CurrencyPrototype> Currency = "Telecrystal";

    /// <summary>Direct contained prototype IDs captured from a non-empty purchased container.</summary>
    [DataField]
    public List<string>? OriginalContainerPrototypes;

    /// <summary>Original item entities throughout the purchased container tree.</summary>
    [DataField]
    public HashSet<EntityUid> OriginalContainedItems = new();

    /// <summary>Virtual ammunition is not represented by contained cartridge entities.</summary>
    [DataField]
    public Dictionary<EntityUid, int> OriginalAmmoCounts = new();

    /// <summary>Reagents in each original solution, including solutions of contained items.</summary>
    [DataField]
    public Dictionary<EntityUid, List<ReagentQuantity>> OriginalSolutions = new();

    /// <summary>Initial charge of each battery supplied with the purchase.</summary>
    [DataField]
    public Dictionary<EntityUid, float> OriginalCharge = new();
}

/// <summary>Connects purchased contents to the product whose refund they affect.</summary>
[RegisterComponent]
public sealed partial class UplinkRefundUsageComponent : Component
{
    [DataField]
    public EntityUid Product;
}
