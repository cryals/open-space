// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Body;

namespace Content.Medical.Shared.Surgery.Conditions;

/// <summary>
///     Raised on the entity that is receiving surgery.
/// </summary>
[ByRefEvent]
public record struct SurgeryValidEvent(EntityUid Body, EntityUid Part, EntityUid User, bool Cancelled = false, string? Reason = null) // Arcane-Edit: no body > exposes wound check result
// Arcane-Start
{
    // Null when this operation does not check for healable wounds. The result is independent of other conditions.
    public bool? HasHealableWounds { get; set; }
}
// Arcane-End
