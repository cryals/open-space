using Robust.Client.GameObjects;

namespace Content.Client.Holopad;

/// <summary>
/// Raised on the source after copying its layers into a front-facing hologram.
/// </summary>
[ByRefEvent]
public readonly record struct HologramAppearanceCopiedEvent(Entity<SpriteComponent> Copy);
