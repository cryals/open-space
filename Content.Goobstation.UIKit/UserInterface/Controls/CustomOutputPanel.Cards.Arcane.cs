using System.Text;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Client.UserInterface.RichText;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel
{
    [Dependency] private IConfigurationManager _announcementConfig = default!;
    [Dependency] private IGameTiming _announcementTiming = default!;

    private const int MaxCardStripes = 48;
    private const float MarqueeStartPause = 1.2f;
    private const float MarqueeEndPause = 1.4f;
    private const float MarqueeUnitsPerSecond = 45f;
    private bool _cardsReducedMotion;
    private readonly Vector2[] _cardStripeVertices = new Vector2[MaxCardStripes * 18];

    private int CardInsetX => GetCardInsetX(UIScale);
    private static int GetCardInsetX(float scale) => (int) MathF.Ceiling(9 * scale);
    private int GetCardInsetY(bool urgent) => (int) MathF.Ceiling((urgent ? 8 : 6) * UIScale);
    private int CardVerticalMargin => GetCardVerticalMargin(UIScale);
    private static int GetCardVerticalMargin(float scale) => (int) MathF.Ceiling(8 * scale);
    private float BadgeScale => UIScale * 0.8f;

    /// <summary>
    /// Adds a decorated entry to the same layout, scrollback and selection as ordinary output.
    /// </summary>
    public void AddCard(FormattedMessage message, Color accent, string? rightBadge = null, Control? portrait = null,
        Texture? icon = null, bool emphasizePortrait = false, bool urgent = false, bool frameIcon = false, bool allowBoth = false)
    {
        if (portrait != null)
        {
            portrait.Visible = false;
            AddChild(portrait);
        }

        var entry = new CustomRichTextEntry(message, this, _tagManager, _entManager, tagsAllowed: null)
        {
            CardAccent = accent,
            CardRightBadge = rightBadge,
            CardPortrait = portrait,
            CardIcon = icon,
            CardEmphasizePortrait = emphasizePortrait,
            CardUrgent = urgent,
            CardFrameIcon = frameIcon,
            CardAllowBoth = allowBoth,
        };
        AppendEntry(entry);
    }

    private void MeasureOutputEntry(ref CustomRichTextEntry entry, Font font, float width)
    {
        if (entry.CardAccent == null)
        {
            entry.Update(_tagManager, font, width, UIScale);
            return;
        }

        var portraitSize = width < 165 * UIScale ? 38 : entry.CardEmphasizePortrait ? 64 : 46;
        entry.CardMediaSize = entry.CardPortrait != null && width >= 132 * UIScale
            ? (int) MathF.Ceiling(portraitSize * UIScale)
            : 0;
        var iconSize = (entry.CardMediaSize == 0 || entry.CardAllowBoth) && entry.CardIcon != null && width >= 108 * UIScale
            ? (int) MathF.Ceiling(30 * UIScale)
            : 0;
        entry.CardInlineIconSize = iconSize;
        entry.CardHeadingIndent = iconSize > 0 ? iconSize + CardInsetX : 0;
        entry.CardBodyIndent = entry.CardMediaSize > 0 ? entry.CardMediaSize + CardInsetX : 0;
        var textWidth = Math.Max(1f, width - 2 * CardInsetX);

        entry.CardBadgeWidth = 0;
        entry.CardBadgeInkAbove = entry.CardBadgeInkBelow = 0;
        entry.CardBadgeRowHeight = 0;
        entry.CardHeaderReservation = 0;
        if (entry.CardRightBadge is { } badge)
        {
            foreach (var rune in badge.EnumerateRunes())
            {
                if (!font.TryGetCharMetrics(rune, BadgeScale, out var metrics))
                    continue;

                entry.CardBadgeWidth += metrics.Advance;
                if (metrics.Height > 0)
                {
                    entry.CardBadgeInkAbove = Math.Max(entry.CardBadgeInkAbove, metrics.BearingY);
                    entry.CardBadgeInkBelow = Math.Max(entry.CardBadgeInkBelow, metrics.Height - metrics.BearingY);
                }
            }

            // On narrow layouts put the badge on its own row instead of crushing the title.
            if (textWidth - entry.CardHeadingIndent - entry.CardBadgeWidth - CardInsetX < 90 * UIScale)
                entry.CardBadgeRowHeight = font.GetLineHeight(UIScale);
            else
                entry.CardHeaderReservation = entry.CardBadgeWidth + CardInsetX;
        }

        var headingWidth = Math.Max(1f, textWidth - entry.CardHeadingIndent - entry.CardHeaderReservation);
        // Keep inline links stationary and let reduced-motion users read the full heading without animation.
        entry.CardSingleLineHeading = !_announcementConfig.GetCVar(CCVars.ReducedMotion)
            && entry.Controls is not { Count: > 0 } && headingWidth >= 48 * UIScale;
        entry.Update(_tagManager, font, textWidth, UIScale);
        entry.CardMarqueeWidth = entry.CardSingleLineHeading && entry.CardHeadingWidth > headingWidth
            ? headingWidth
            : 0f;
        entry.CardMarqueeOffset = entry.CardMarqueeTime = 0;
        entry.CardMarqueeLastFrame = null;
        var insetY = GetCardInsetY(entry.CardUrgent);
        var headingHeight = entry.CardHeaderHeight > 0 ? entry.CardHeaderHeight : font.GetLineHeight(UIScale);
        var headingBlock = headingHeight + entry.CardBadgeRowHeight;
        entry.CardBandHeight = Math.Max(headingBlock + 2 * insetY, iconSize + (int) MathF.Ceiling(4 * UIScale));
        entry.CardHeadingTop = (entry.CardBandHeight - headingBlock) / 2;

        var bodyHeight = Math.Max(0, entry.Height - headingHeight);
        var bodyContentHeight = Math.Max(bodyHeight, entry.CardMediaSize);
        entry.CardPortraitTop = entry.CardBandHeight + insetY + (bodyContentHeight - entry.CardMediaSize) / 2;
        entry.SetCardBodyGap(entry.CardBandHeight - entry.CardHeadingTop - headingBlock
            + insetY + (bodyContentHeight - bodyHeight) / 2);
        entry.Height = entry.CardBandHeight + 2 * insetY + bodyContentHeight + 2 * CardVerticalMargin;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var reducedMotion = _announcementConfig.GetCVar(CCVars.ReducedMotion);
        if (_cardsReducedMotion == reducedMotion)
            return;

        _cardsReducedMotion = reducedMotion;
        _invalidateEntries();
    }

    /// <summary>
    /// Advances only overflowing, visible headings. Selection keeps the displayed position stable.
    /// </summary>
    private void AdvanceCardMarquee(ref CustomRichTextEntry entry, int entryIndex)
    {
        if (entry.CardMarqueeWidth <= 0f)
            return;

        var now = _announcementTiming.RealTime;
        var previous = entry.CardMarqueeLastFrame ?? now;
        entry.CardMarqueeLastFrame = now;
        if (_dragPosition != null || _selectionHighlights?.ContainsKey(entryIndex) == true)
            return;

        var distance = entry.CardHeadingWidth - entry.CardMarqueeWidth;
        var speed = MarqueeUnitsPerSecond * UIScale;
        var cycle = MarqueeStartPause + distance / speed + MarqueeEndPause;
        entry.CardMarqueeTime = (entry.CardMarqueeTime + Math.Clamp((float) (now - previous).TotalSeconds, 0f, 0.1f)) % cycle;
        entry.CardMarqueeOffset = Math.Clamp((entry.CardMarqueeTime - MarqueeStartPause) * speed, 0f, distance);
    }

    /// <summary>
    /// Resolves the text origin in card space for rendering and selection.
    /// </summary>
    internal static (UIBox2 Box, float Offset) ResolveEntryTextLayout(UIBox2 box, float offset,
        in CustomRichTextEntry entry, float scale)
    {
        if (entry.CardAccent == null)
            return (box, offset);

        var insetX = GetCardInsetX(scale);
        box.Left += insetX;
        box.Right = Math.Max(box.Left, box.Right - insetX);
        return (box, offset + GetCardVerticalMargin(scale) + entry.CardHeadingTop + entry.CardBadgeRowHeight);
    }

    private void DrawCard(DrawingHandleScreen handle, Font font, UIBox2 contentBox, float offset,
        in CustomRichTextEntry entry, Color accent)
    {
        var width = Math.Max(0, contentBox.Width);
        if (width <= 0)
            return;

        var margin = CardVerticalMargin;
        var box = UIBox2.FromDimensions(contentBox.Left, contentBox.Top + offset + margin,
            width, Math.Max(0, entry.Height - 2 * margin));
        var border = AnnouncementCardStyle.Border(accent, entry.CardUrgent);
        var bandHeight = Math.Min(box.Height, entry.CardBandHeight);
        var band = UIBox2.FromDimensions(box.Left, box.Top, box.Width, bandHeight);
        handle.DrawRect(box, AnnouncementCardStyle.Header(accent, entry.CardUrgent));
        DrawCardStripes(handle, box, AnnouncementCardStyle.Stripe(accent, entry.CardUrgent));

        // Darken the pattern under body text without interrupting the diagonal bands.
        var bodyInset = MathF.Ceiling(5 * UIScale);
        if (box.Width > 2 * bodyInset && box.Bottom - band.Bottom > bodyInset)
        {
            var body = new UIBox2(box.Left + bodyInset, band.Bottom, box.Right - bodyInset, box.Bottom - bodyInset);
            handle.DrawRect(body, AnnouncementCardStyle.Background(accent).WithAlpha(0.85f));
        }
        handle.DrawRect(box, border, filled: false);

        if (entry.CardInlineIconSize > 0 && entry.CardIcon is { } icon)
        {
            var tileSize = entry.CardInlineIconSize;
            var titleCenter = entry.CardHeadingTopExact + entry.CardBadgeRowHeight + entry.CardHeaderHeight / 2f;
            var top = box.Top + Math.Clamp(titleCenter - tileSize / 2f, 0f, Math.Max(0f, bandHeight - tileSize));
            var tile = UIBox2.FromDimensions(box.Left + CardInsetX, top, tileSize, tileSize);
            if (entry.CardFrameIcon)
            {
                handle.DrawRect(tile, AnnouncementCardStyle.IconBackground(accent));
                handle.DrawRect(tile, AnnouncementCardStyle.IconBorder(accent), filled: false);
            }
            var drawable = tileSize - 4 * UIScale;
            Vector2 spriteSize = icon.Size;
            var scaledSize = spriteSize * (drawable / MathF.Max(spriteSize.X, spriteSize.Y));
            var iconBox = UIBox2.FromDimensions(tile.Center - scaledSize / 2, scaledSize);
            handle.DrawTextureRect(icon, iconBox);
        }

        if (entry.CardRightBadge is { } badge && entry.CardBadgeWidth > 0)
        {
            var textLeft = contentBox.Left + CardInsetX + entry.CardHeadingIndent;
            var textRight = contentBox.Right - CardInsetX;
            var rowHeight = entry.CardBadgeRowHeight > 0 ? entry.CardBadgeRowHeight : entry.CardHeaderHeight;
            var centerY = box.Top + entry.CardHeadingTopExact + rowHeight / 2f;
            var baseline = new Vector2(Math.Max(textLeft, textRight - entry.CardBadgeWidth),
                AnnouncementCardStyle.CenterInk(centerY, entry.CardBadgeInkAbove, entry.CardBadgeInkBelow));
            var color = AnnouncementCardStyle.Badge(accent);
            foreach (var rune in badge.EnumerateRunes())
            {
                if (!font.TryGetCharMetrics(rune, BadgeScale, out var metrics) || baseline.X + metrics.Advance > textRight)
                    break;
                baseline.X += font.DrawChar(handle, rune, baseline, BadgeScale, color);
            }
        }

        if (entry.CardPortrait is not { } portrait)
            return;

        portrait.Visible = entry.CardMediaSize != 0;
        if (!portrait.Visible)
            return;

        var size = new Vector2(entry.CardMediaSize / UIScale);
        if (!portrait.IsMeasureValid)
            portrait.Measure(size);
        var position = new Vector2((box.Left + CardInsetX) / UIScale, (box.Top + entry.CardPortraitTop) / UIScale);
        portrait.Arrange(UIBox2.FromDimensions(position, size));
    }

    /// <summary>
    /// Draws the diagonal bands in a single batch, clamped to the card's edges.
    /// </summary>
    private void DrawCardStripes(DrawingHandleScreen handle, UIBox2 box, Color color)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;

        var step = Math.Max(20 * UIScale, (box.Width + box.Height) / (MaxCardStripes - 1));
        var half = step * 0.5f;
        var vertices = _cardStripeVertices.AsSpan();
        var count = 0;

        for (var i = 0; i < MaxCardStripes; i++)
        {
            var x = box.Left + i * step;
            if (x >= box.Right + box.Height)
                break;

            // Split at the two edge intersections so clipping preserves the diagonal slope.
            var from = Math.Clamp(x - box.Right, 0, box.Height);
            var to = Math.Clamp(x + half - box.Left, 0, box.Height);
            var right = Math.Clamp(x + half - box.Right, from, to);
            var left = Math.Clamp(x - box.Left, from, to);
            var first = Math.Min(right, left);
            var second = Math.Max(right, left);
            AppendStripeSlice(vertices, ref count, box, x, half, from, first);
            AppendStripeSlice(vertices, ref count, box, x, half, first, second);
            AppendStripeSlice(vertices, ref count, box, x, half, second, to);
        }

        if (count > 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, vertices[..count], color);
    }

    private static void AppendStripeSlice(Span<Vector2> vertices, ref int count, UIBox2 box, float x,
        float width, float top, float bottom)
    {
        if (bottom <= top)
            return;

        var a = new Vector2(Math.Clamp(x - top, box.Left, box.Right), box.Top + top);
        var b = new Vector2(Math.Clamp(x + width - top, box.Left, box.Right), box.Top + top);
        var c = new Vector2(Math.Clamp(x + width - bottom, box.Left, box.Right), box.Top + bottom);
        var d = new Vector2(Math.Clamp(x - bottom, box.Left, box.Right), box.Top + bottom);
        vertices[count++] = a;
        vertices[count++] = b;
        vertices[count++] = c;
        vertices[count++] = a;
        vertices[count++] = c;
        vertices[count++] = d;
    }
}
