namespace Content.Trauma.Shared.Body.Chips;

/// <summary>
/// Raised on the chip-container organ before an interaction and again at completion.
/// Policy handlers can deny access without adding a dependency on their feature assembly.
/// </summary>
[ByRefEvent]
public record struct OrganChipAccessAttemptEvent(EntityUid User, EntityUid Chip, bool Inserting, bool Silent = false)
{
    public bool Cancelled;
}

public sealed partial class OrganChipSystem
{
    private bool CanAccessChip(EntityUid organ, EntityUid chip, EntityUid user, bool inserting, bool silent = false)
    {
        if (TerminatingOrDeleted(organ) || TerminatingOrDeleted(chip) || TerminatingOrDeleted(user))
            return false;
        var attempt = new OrganChipAccessAttemptEvent(user, chip, inserting, silent);
        RaiseLocalEvent(organ, ref attempt);
        return !attempt.Cancelled;
    }
}
