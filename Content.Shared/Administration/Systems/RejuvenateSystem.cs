using Content.Shared.Rejuvenate;
using Content.Shared._Arcane.Administration; // Arcane

namespace Content.Shared.Administration.Systems;

public sealed partial class RejuvenateSystem : EntitySystem
{
    /// <summary>
    /// Fully heals the target, removing all damage, debuffs or other negative status effects.
    /// </summary>
    public void PerformRejuvenate(EntityUid target)
    {
        RaiseLocalEvent(target, new RejuvenateEvent());
    }

    // Arcane-Start
    /// <summary>
    /// Performs debug healing and notifies systems that should not respond to ordinary gameplay healing.
    /// </summary>
    public void PerformAdminRejuvenate(EntityUid target)
    {
        PerformRejuvenate(target);
        var ev = new AdminRejuvenatedEvent();
        RaiseLocalEvent(target, ref ev);
    }
    // Arcane-End
}
