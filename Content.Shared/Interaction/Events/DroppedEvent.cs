using JetBrains.Annotations;

namespace Content.Shared.Interaction.Events;

/// <summary>
///     Raised when an entity is dropped from a users hands, or directly removed from a users inventory, but not when moved between hands & inventory.
/// </summary>
[PublicAPI]
public sealed class DroppedEvent : HandledEntityEventArgs
{
    /// <summary>
    ///     Entity that dropped the item.
    /// </summary>
    public EntityUid User { get; }

    // Arcane-Start
    /// <summary>
    /// Whether releasing the item should play a drop sound; throws announce their landing separately.
    /// </summary>
    public bool PlaySound { get; }
    // Arcane-End

    public DroppedEvent(EntityUid user, bool playSound = true) // Arcane-Edit: Implicit audio > optional playSound
    {
        User = user;
        PlaySound = playSound; // Arcane
    }
}
