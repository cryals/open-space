namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    // Equipment keeps its action entity while unequipped. Reserve only the slot it vacated.
    private readonly Dictionary<int, EntityUid> _removedActionSlots = new();

    private bool TryRestoreRemovedAction(EntityUid action)
    {
        foreach (var (slot, previous) in _removedActionSlots)
        {
            if (previous != action || slot >= _actions.Count || _actions[slot] != null)
                continue;

            _actions[slot] = action;
            _removedActionSlots.Remove(slot);
            return true;
        }

        return false;
    }
}
