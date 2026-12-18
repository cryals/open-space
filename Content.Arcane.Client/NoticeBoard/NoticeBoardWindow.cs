using System.Globalization;
using System.Numerics;
using Content.Arcane.Shared.NoticeBoard;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Shared.Paper;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.NoticeBoard;

public sealed partial class NoticeBoardWindow : FancyWindow
{
    private const int MaxPreviewLength = 240;
    private const float CardWidth = 222;
    private const float NoteTextWidth = CardWidth - 28;

    private static readonly StyleBoxFlat Frame = new(Color.FromHex("#4E301E"))
    {
        BorderColor = Color.FromHex("#372117"),
        BorderThickness = new Thickness(2),
    };

    private static readonly StyleBoxFlat Cork = new(Color.FromHex("#74492E"))
    {
        BorderColor = Color.FromHex("#93633D"),
        BorderThickness = new Thickness(1),
    };

    private static readonly StyleBox Paper = new SlipStyle(Color.FromHex("#F7EEDA"));
    private static readonly StyleBox PaperHover = new SlipStyle(Color.FromHex("#FFFAEA"));
    private static readonly StyleBox Pin = new PinStyle();
    private static readonly StyleBox TakeNormal = new StyleBoxFlat(Color.FromHex("#E8D6B8"));
    private static readonly StyleBox TakeHover = new StyleBoxFlat(Color.FromHex("#D5B58D"));
    private static readonly Color Ink = Color.FromHex("#38271B");

    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private readonly Label _empty = new()
    {
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center,
        FontColorOverride = Color.FromHex("#F2DFC5"),
        MouseFilter = MouseFilterMode.Ignore,
    };
    private readonly GridContainer _grid = new() { Columns = 2 };
    private NoticeBoardEntry[] _entries = [];

    public event Action<NetEntity>? ReadRequested;
    public event Action<NetEntity>? TakeRequested;

    public NoticeBoardWindow()
    {
        IoCManager.InjectDependencies(this);
        HelpGuidebookIds = new() { new("ArcaneNoticeBoard") };
        MinSize = new Vector2(538, 288);
        XamlChildren.Add(new PanelContainer
        {
            PanelOverride = Frame,
            Margin = new Thickness(6),
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = Cork,
                    Margin = new Thickness(4),
                    Children =
                    {
                        new ScrollContainer
                        {
                            Margin = new Thickness(9),
                            HScrollEnabled = false,
                            Children = { _grid },
                        },
                        _empty,
                    },
                },
            },
        });

        Redraw();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        Redraw();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    internal void SetEntries(NoticeBoardEntry[] entries)
    {
        if (_entries.AsSpan().SequenceEqual(entries))
            return;

        _entries = entries;
        Redraw();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => Redraw();

    private void Redraw()
    {
        Title = Loc.GetString("arcane-notice-board-title");
        _empty.Text = Loc.GetString("arcane-notice-board-empty");
        _empty.Visible = _entries.Length == 0;
        _grid.RemoveAllChildren();

        foreach (var entry in _entries)
            _grid.AddChild(CreateCard(entry));
    }

    private Control CreateCard(NoticeBoardEntry entry)
    {
        var name = entry.LiteralName ?? (entry.PrototypeId is { } prototype ? _loc.GetEntityData(prototype).Name : string.Empty);
        var title = new RichTextLabel
        {
            MaxWidth = NoteTextWidth,
            MaxHeight = 42,
            RectClipContent = true,
            MouseFilter = MouseFilterMode.Ignore,
        };
        title.SetMessage(WithInk(name, bold: true));

        var note = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(13, 9, 15, 32),
            SeparationOverride = 6,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = Pin,
                    HorizontalAlignment = HAlignment.Center,
                    MinSize = new Vector2(16, 13),
                    MouseFilter = MouseFilterMode.Ignore,
                },
                title,
                new NoticePreview(entry.Item)
                {
                    MaxWidth = NoteTextWidth,
                    MinHeight = 112,
                    MaxHeight = 112,
                    RectClipContent = true,
                    MouseFilter = MouseFilterMode.Ignore,
                },
            },
        };

        Control slip;
        if (entry.Readable)
        {
            slip = CreateAction(Paper, PaperHover, note,
                Loc.GetString("arcane-notice-board-open", ("name", name)),
                () => ReadRequested?.Invoke(entry.Item));
        }
        else
        {
            slip = new PanelContainer { PanelOverride = Paper, ToolTip = name, Children = { note } };
        }
        slip.MinHeight = 208;

        var take = CreateAction(TakeNormal, TakeHover, new Label
        {
            Text = Loc.GetString("arcane-notice-board-take"),
            Margin = new Thickness(7, 2),
            FontColorOverride = Ink,
            MouseFilter = MouseFilterMode.Ignore,
        }, Loc.GetString("arcane-notice-board-take-hint", ("name", name)),
            () => TakeRequested?.Invoke(entry.Item));
        take.HorizontalAlignment = HAlignment.Right;
        take.VerticalAlignment = VAlignment.Bottom;
        take.Margin = new Thickness(0, 0, 12, 12);

        // These are sibling controls: taking the sheet never activates the underlying read button.
        return new PanelContainer
        {
            MinWidth = CardWidth,
            MaxWidth = CardWidth,
            Margin = new Thickness(5),
            Children = { slip, take },
        };
    }

    private static ContainerButton CreateAction(StyleBox normal, StyleBox hover, Control content, string tooltip, Action action)
    {
        var control = new ContainerButton
        {
            StyleBoxOverride = normal,
            DefaultCursorShape = CursorShape.Hand,
            CanKeyboardFocus = true,
            KeyboardFocusOnClick = true,
            ToolTip = tooltip,
            Children = { content },
        };
        control.OnMouseEntered += _ => control.StyleBoxOverride = hover;
        control.OnMouseExited += _ => control.StyleBoxOverride = normal;
        control.OnPressed += _ => action();
        control.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.TextSubmit || !control.HasKeyboardFocus())
                return;

            args.Handle();
            action();
        };
        return control;
    }

    // Shallow stepped curves at the sheet edges and a small lifted corner, drawn at native UI scale.
    private sealed class SlipStyle(Color fill) : StyleBox
    {
        private static readonly Color Shadow = Color.FromHex("#4B2D1C");
        private static readonly Color Edge = Color.FromHex("#D8C6A7");

        protected override float GetDefaultContentMargin(Margin margin) => 0;

        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            var (left, top, right, bottom) = (box.Left, box.Top, box.Right, box.Bottom);
            handle.DrawRect(new UIBox2(left + 3 * uiScale, top + 5 * uiScale, right, bottom), Shadow);
            right -= 3 * uiScale;
            bottom -= 4 * uiScale;
            handle.DrawRect(new UIBox2(left, top + 3 * uiScale, right, bottom - 4 * uiScale), fill);
            handle.DrawRect(new UIBox2(left + 4 * uiScale, top + uiScale, right - 4 * uiScale, top + 3 * uiScale), fill);
            handle.DrawRect(new UIBox2(left + 10 * uiScale, top, right - 10 * uiScale, top + uiScale), fill);
            handle.DrawRect(new UIBox2(left + 4 * uiScale, bottom - 4 * uiScale, right - 6 * uiScale, bottom - uiScale), fill);
            handle.DrawRect(new UIBox2(left + 11 * uiScale, bottom - uiScale, right - 16 * uiScale, bottom), Edge);
            handle.DrawRect(new UIBox2(right - 9 * uiScale, bottom - 5 * uiScale, right, bottom - 3 * uiScale), Edge);
        }
    }

    private sealed class PinStyle : StyleBox
    {
        private static readonly Color Shadow = Color.FromHex("#7E1D25");
        private static readonly Color Head = Color.FromHex("#BF333B");
        private static readonly Color Highlight = Color.FromHex("#F38178");

        protected override float GetDefaultContentMargin(Margin margin) => 0;

        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            var center = new Vector2((box.Left + box.Right) / 2, box.Top + 5 * uiScale);
            handle.DrawLine(center, center + new Vector2(6, 6) * uiScale, Shadow);
            handle.DrawCircle(center + Vector2.One * uiScale, 4.5f * uiScale, Shadow);
            handle.DrawCircle(center, 4.5f * uiScale, Head);
            handle.DrawCircle(center - new Vector2(1.3f, 1.4f) * uiScale, 1.4f * uiScale, Highlight);
        }
    }

    private static FormattedMessage WithInk(string text, bool bold = false)
    {
        var message = new FormattedMessage();
        message.PushColor(Ink);
        if (bold)
            message.PushTag(new MarkupNode("bold", default, null));
        message.AddText(text);
        if (bold)
            message.Pop();
        message.Pop();
        return message;
    }

    internal static string GetPreviewText(string? content)
    {
        if (string.IsNullOrEmpty(content))
            return string.Empty;

        // Like PaperWindow, allow malformed markup to remain readable. Only plain text is drawn on the card.
        var text = FormattedMessage.RemoveMarkupPermissive(content).Trim();
        if (text.Length <= MaxPreviewLength)
            return text;

        var end = MaxPreviewLength;
        // Don't retain a lone high surrogate if the limit cuts through a UTF-16 pair.
        if (text[end - 1] is >= '\uD800' and <= '\uDBFF')
            end--;

        return text.Substring(0, end).TrimEnd() + "…";
    }

    private sealed class NoticePreview(NetEntity item) : RichTextLabel
    {
        private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
        private readonly IPlayerManager _players = IoCManager.Resolve<IPlayerManager>();
        private string? _lastContent;

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);

            // The original paper is already replicated by the engine. A board snapshot carries no body text.
            var content = _entities.TryGetEntity(item, out var entity) &&
                _entities.TryGetComponent<PaperComponent>(entity, out var paper) &&
                _entities.System<SharedNoticeBoardInteractionSystem>().CanShowPreview(_players.LocalEntity, entity.Value)
                ? paper.Content
                : null;
            if (ReferenceEquals(content, _lastContent))
                return;

            _lastContent = content;
            SetMessage(WithInk(GetPreviewText(content)));
        }
    }
}
