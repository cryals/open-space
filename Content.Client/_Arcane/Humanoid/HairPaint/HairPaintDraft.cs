using Content.Shared.Humanoid.Markings;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._Arcane.Humanoid.HairPaint;

/// <summary>
/// Personal editor draft: the character is not modified until the window commits it.
/// </summary>
internal sealed class HairPaintDraft
{
    private const int UndoLimit = 32;
    private readonly Dictionary<ushort, Color> _colors = new();
    private readonly List<Dictionary<ushort, Color?>> _undo = new();
    private readonly int _pixelBudget;
    private Dictionary<ushort, Color?>? _stroke;

    public HairPaintSource Source { get; }
    public Color BaseColor { get; }
    public IReadOnlyDictionary<ushort, Color> Colors => _colors;
    public bool CanUndo => _undo.Count > 0;
    public bool HasPaint => _colors.Count > 0;
    public bool AtLimit => _colors.Count >= _pixelBudget;

    public HairPaintDraft(HairPaintSource source, Color baseColor, string? stored, int pixelBudget)
    {
        Source = source;
        BaseColor = source.GradientRoot ?? baseColor;
        _pixelBudget = Math.Clamp(pixelBudget, 0, MarkingPixelPaint.MaxPixels);
        if (!MarkingPixelPaint.TryDecode(stored, out var saved))
            return;

        foreach (var (index, color) in saved)
        {
            var (direction, x, y) = MarkingPixelPaint.GetPosition(index);
            if (!AtLimit && IsEditable(direction, x, y))
                _colors[index] = color;
        }
    }

    public bool IsEditable(RsiDirection direction, int x, int y)
        => x >= 0 && x < Source.Size.X && y >= 0 && y < Source.Size.Y
            && Source.Pixel(direction, x, y).A != 0;

    public Color Pixel(RsiDirection direction, int x, int y)
    {
        var native = Source.Pixel(direction, x, y);
        var baseColor = new Color(native.R, native.G, native.B, native.A);
        if (Source.GradientRoot == null)
            baseColor *= BaseColor;
        if (native.A == 0 || !MarkingPixelPaint.TryGetIndex(direction, x, y, out var index)
            || !_colors.TryGetValue(index, out var paint))
            return baseColor;

        return paint.WithAlpha(baseColor.A);
    }

    public void BeginStroke()
    {
        EndStroke();
        _stroke = new();
    }

    public bool DrawLine(RsiDirection direction, Vector2i from, Vector2i to, Color? color)
    {
        if (_stroke is null)
            return false;

        var x = from.X;
        var y = from.Y;
        var dx = Math.Abs(to.X - x);
        var dy = -Math.Abs(to.Y - y);
        var sx = x < to.X ? 1 : -1;
        var sy = y < to.Y ? 1 : -1;
        var error = dx + dy;
        var changed = false;

        while (true)
        {
            changed |= Paint(direction, x, y, color);
            if (x == to.X && y == to.Y)
                return changed;

            var step = 2 * error;
            if (step >= dy)
            {
                error += dy;
                x += sx;
            }
            if (step <= dx)
            {
                error += dx;
                y += sy;
            }
        }
    }

    private bool Paint(RsiDirection direction, int x, int y, Color? value)
    {
        if (!IsEditable(direction, x, y) || !MarkingPixelPaint.TryGetIndex(direction, x, y, out var index))
            return false;

        Color? before = _colors.TryGetValue(index, out var old) ? old : null;
        if (before == value || before is null && AtLimit)
            return false;

        _stroke?.TryAdd(index, before);
        if (value is { } color)
            _colors[index] = color;
        else
            _colors.Remove(index);
        return true;
    }

    public void EndStroke()
    {
        if (_stroke is { Count: > 0 } stroke)
        {
            if (_undo.Count == UndoLimit)
                _undo.RemoveAt(0);
            _undo.Add(stroke);
        }
        _stroke = null;
    }

    public bool Undo()
    {
        EndStroke();
        if (_undo.Count == 0)
            return false;

        foreach (var (index, value) in _undo[^1])
        {
            if (value is { } color)
                _colors[index] = color;
            else
                _colors.Remove(index);
        }

        _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    public bool Reset()
    {
        if (_colors.Count == 0)
            return false;

        BeginStroke();
        foreach (var (index, color) in _colors)
            _stroke!.Add(index, color);
        _colors.Clear();
        EndStroke();
        return true;
    }
}
