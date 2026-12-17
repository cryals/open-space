using Content.Arcane.Shared.Paint;
using Content.Shared.FixedPoint;

namespace Content.Arcane.Shared.Whiteboard;

[RegisterComponent]
public sealed partial class WhiteboardComponent : Component
{
    /// <summary>
    /// Saved indices into the board's palette, in row-major order. Null is a clean board.
    /// </summary>
    [DataField]
    public byte[]? SavedPixels;

    /// <summary>
    /// Saved colors; palette entry zero is the blank board color.
    /// </summary>
    [DataField]
    public List<Color>? SavedPalette;

    /// <summary>
    /// Minimum water consumed when a rag clears a nonempty board.
    /// </summary>
    [DataField]
    public FixedPoint2 MinimumWater = FixedPoint2.New(2);

    /// <summary>
    /// Maximum ethanol left on the rag after a successful wipe.
    /// </summary>
    [DataField]
    public FixedPoint2 EthanolResidue = FixedPoint2.FromHundredths(10);

    /// <summary>
    /// Server revision for strokes. Only replacing the entire drawing invalidates pending input.
    /// </summary>
    [ViewVariables]
    public uint Generation;

    [ViewVariables]
    public EntityUid? LastPainter;

    [ViewVariables]
    public EntityUid? LastEraser;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class WhiteboardMarkerComponent : Component;

[Serializable, NetSerializable]
public enum WhiteboardUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class WhiteboardUiState(uint generation) : BoundUserInterfaceState
{
    public readonly uint Generation = generation;
}

[Serializable, NetSerializable]
public sealed class WhiteboardStrokeMessage(Color color, Vector2i[] points, uint generation, bool erase = false)
    : BoundUserInterfaceMessage
{
    public readonly uint Generation = generation;
    public readonly Color Color = color;
    public readonly Vector2i[] Points = points;
    public readonly bool Erase = erase;
}

/// <summary>
/// Requests that the existing whiteboard session bring its editor back into view.
/// </summary>
[Serializable, NetSerializable]
public sealed class WhiteboardReopenMessage : BoundUserInterfaceMessage;

public static class WhiteboardRules
{
    public const int MaxPoints = 24;
    public const int MessagesPerSecond = 24;

    /// <summary>
    /// Accepts a non-empty freehand path for <paramref name="size"/> with at most <see cref="MaxPoints"/> points
    /// inside <see cref="PaintBrush.PointMargin"/> and total length within <see cref="PaintBrush.MaxStrokeLength"/>,
    /// paired with an opaque color whose RGB channels are finite values in [0, 1].
    /// </summary>
    public static bool ValidStroke(ReadOnlySpan<Vector2i> points, Color color, Vector2i size)
        => points.Length <= MaxPoints && color.A == 1f && ValidChannel(color.R) &&
           ValidChannel(color.G) && ValidChannel(color.B) &&
           PaintBrush.IsValidStroke(points, PaintShape.Freehand, size);

    /// <summary>
    /// Reclaims unused ink slots without changing the displayed colors or the background index.
    /// Returns null if every ink slot is still in use.
    /// </summary>
    public static PaintImage? CompactPalette(PaintImage image)
    {
        var used = new bool[PaintImage.MaxPaletteSize];
        used[0] = true;
        foreach (var pixel in image.Pixels)
            used[pixel] = true;

        var palette = new List<Color>(image.Palette.Count);
        var remap = new byte[PaintImage.MaxPaletteSize];
        for (var index = 0; index < image.Palette.Count; index++)
        {
            if (!used[index])
                continue;

            remap[index] = (byte) palette.Count;
            palette.Add(image.Palette[index]);
        }

        if (palette.Count == image.Palette.Count)
            return null;

        var pixels = new byte[image.Pixels.Length];
        for (var index = 0; index < pixels.Length; index++)
            pixels[index] = remap[image.Pixels[index]];

        return new PaintImage(image.Width, image.Height, palette, pixels);
    }

    private static bool ValidChannel(float value) => float.IsFinite(value) && value is >= 0 and <= 1;

    /// <summary>
    /// Computes the water and ethanol consumed by wiping a dirty board: ethanol above
    /// <paramref name="ethanolResidue"/> is spent (clamped at zero), and water is the larger of
    /// <paramref name="minimumWater"/> and the spent ethanol plus 0.01u.
    /// </summary>
    public static (FixedPoint2 Water, FixedPoint2 Ethanol) WipeCost(
        FixedPoint2 ethanolOnRag,
        FixedPoint2 minimumWater,
        FixedPoint2 ethanolResidue)
    {
        var ethanol = FixedPoint2.Max(FixedPoint2.Zero, ethanolOnRag - ethanolResidue);
        var water = FixedPoint2.Max(minimumWater, ethanol + FixedPoint2.FromHundredths(1));
        return (water, ethanol);
    }
}
