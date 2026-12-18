using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Rings;
using Content.Client._Arcane.PDA;
using Content.Client.Localizations;
using Content.Client.PDA;
using Content.Shared.CartridgeLoader;

namespace Content.Arcane.Client.Rings;

/// <summary>
/// One-column layout shared by portrait and landscape PDAs. Notes are plain labels, never markup.
/// </summary>
internal sealed class RingsScreen : ScrollContainer
{
    private static readonly Dictionary<RingsColor, Color> Palette = new()
    {
        [RingsColor.Gold] = Color.FromHex("#F7C450"),
        [RingsColor.Green] = Color.FromHex("#52DBA0"),
        [RingsColor.Blue] = Color.FromHex("#60B5FC"),
        [RingsColor.Violet] = Color.FromHex("#B592FF"),
        [RingsColor.Coral] = Color.FromHex("#FF847A"),
        [RingsColor.Silver] = Color.FromHex("#CBD4E4"),
    };

    private readonly DynamicLocalizationManager _localization = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly List<Action> _refreshLabels = new();
    private readonly Action<CartridgeMessageEvent> _send;
    private readonly BoxContainer _page = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        SeparationOverride = 8,
        Margin = new Thickness(8),
    };

    private readonly Texture _bell = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>()
        .Frame0(new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Misc/desk_bell.rsi"), "icon-bell"));

    private RingsSnapshotMessage _state = new(true, true, new());
    private RingsEntry? _editing;

    internal RingsScreen(Action<CartridgeMessageEvent> send)
    {
        _send = send;
        HorizontalExpand = true;
        VerticalExpand = true;
        HScrollEnabled = false;
        AddChild(_page);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        RefreshLabels();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        // Relabel controls in place: the editor's draft, selection and keyboard focus are local.
        RefreshLabels();
        if (this.GetSelfAndLogicalAncestors().OfType<PdaMenu>().FirstOrDefault()
            is { IsOnHealthScanView: false } menu)
            menu.ProgramTitle.LabelText = Loc.GetString("rings-program");
    }

    private void RefreshLabels()
    {
        foreach (var refresh in _refreshLabels)
            refresh();
    }

    private void Localize(Action refresh)
    {
        _refreshLabels.Add(refresh);
        refresh();
    }

    private Label LocalizedLabel(string key)
    {
        var label = new Label();
        Localize(() => label.Text = Loc.GetString(key));
        return label;
    }

    private void ClearPage()
    {
        _refreshLabels.Clear();
        _page.RemoveAllChildren();
    }

    internal void Display(RingsSnapshotMessage state)
    {
        _state = state;
        if (_editing != null && state.Entries.Contains(_editing))
            return;

        ShowList();
    }

    private void ShowList()
    {
        _editing = null;
        ClearPage();
        var heading = LocalizedLabel("rings-list");
        heading.AddStyleClass("LabelHeading");
        _page.AddChild(heading);
        if (!_state.NotificationsAllowed)
            _page.AddChild(LocalizedLabel("rings-notifications-unavailable"));
        else if (!_state.Enabled)
            _page.AddChild(LocalizedLabel("rings-muted"));

        if (_state.Entries.Count == 0)
        {
            _page.AddChild(new TextureRect
            {
                Texture = _bell,
                TextureScale = new Vector2(2),
                HorizontalAlignment = HAlignment.Center,
                Margin = new Thickness(0, 20, 0, 8),
            });
            var hint = new RichTextLabel { HorizontalExpand = true };
            Localize(() => hint.SetMessage(Loc.GetString("rings-hint")));
            _page.AddChild(hint);
            return;
        }

        foreach (var entry in _state.Entries)
        {
            var row = new Button { HorizontalExpand = true, MinHeight = 58 };
            Localize(() => row.ToolTip = entry.Label());
            row.OnPressed += _ => ShowEditor(entry);
            var contents = new BoxContainer { SeparationOverride = 8, HorizontalExpand = true };
            contents.AddChild(Accent(entry.Color));
            contents.AddChild(new TextureRect { Texture = _bell, VerticalAlignment = VAlignment.Center });
            var labels = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
            labels.AddChild(Title(entry));
            var status = LocalizedLabel(!entry.Available ? "rings-unavailable"
                : entry.Enabled && _state.Enabled && _state.NotificationsAllowed ? "rings-on" : "rings-off");
            status.ClipText = true;
            labels.AddChild(status);
            contents.AddChild(labels);
            contents.AddChild(new Label { Text = "›", VerticalAlignment = VAlignment.Center });
            row.AddChild(contents);
            _page.AddChild(row);
        }

        ApplyTheme();
    }

    private void ReturnToList()
    {
        ShowList();
        _send(new RingsRefreshMessage());
    }

    private BoxContainer Title(RingsEntry entry)
    {
        // The fixed-size number reserves its space first. The name takes the remaining width:
        // ClipText alone gives a non-expanding Label zero width.
        var title = new BoxContainer { HorizontalExpand = true, SeparationOverride = 4 };
        var name = entry.Note.Length == 0 ? LocalizedLabel("rings-bell") : new Label { Text = entry.Note };
        name.ClipText = true;
        name.HorizontalExpand = true;
        title.AddChild(name);
        title.AddChild(new Label { Text = $"({entry.Number.ToString(CultureInfo.InvariantCulture)})" });
        return title;
    }

    private static PanelContainer Accent(RingsColor color)
    {
        return new PanelContainer
        {
            MinWidth = 5,
            PanelOverride = new StyleBoxFlat(Palette[color]),
            StyleClasses = { PdaInteriorTheme.SkipAutoThemeClass },
        };
    }

    private void ShowEditor(RingsEntry entry)
    {
        _editing = entry;
        ClearPage();

        var header = new BoxContainer { SeparationOverride = 8 };
        var back = new Button();
        Localize(() => back.Text = Loc.GetString("rings-back"));
        back.OnPressed += _ => ReturnToList();
        header.AddChild(back);
        header.AddChild(Accent(entry.Color));
        header.AddChild(Title(entry));
        _page.AddChild(header);

        if (entry.Available)
            AddSettings(entry);
        else
            _page.AddChild(LocalizedLabel("rings-unavailable"));

        var unlink = new Button();
        Localize(() => unlink.Text = Loc.GetString("rings-unlink"));
        unlink.OnPressed += _ => _send(new RingsUnlinkMessage(entry.Id));
        unlink.AddStyleClass("negative");
        _page.AddChild(unlink);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        this.GetSelfAndLogicalAncestors().OfType<PdaMenu>().FirstOrDefault()?.ThemeProgramView();
    }

    private void AddSettings(RingsEntry entry)
    {
        _page.AddChild(LocalizedLabel("rings-note"));
        var note = new LineEdit
        {
            Text = entry.Note,
            IsValid = text => text.Length <= RingsEntry.MaxNoteLength && !text.Any(char.IsControl),
        };
        Localize(() => note.PlaceHolder = Loc.GetString("rings-bell"));
        _page.AddChild(note);

        _page.AddChild(LocalizedLabel("rings-color"));
        var palette = new BoxContainer { SeparationOverride = 4 };
        var selected = entry.Color;
        var group = new ButtonGroup();
        var marker = new Label
        {
            Text = "●",
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            FontColorOverride = Color.Black,
        };
        foreach (var color in Palette.Keys)
        {
            var choice = new Button
            {
                HorizontalExpand = true,
                ToggleMode = true,
                Group = group,
                Pressed = entry.Color == color,
                MinHeight = 32,
            };
            Localize(() => choice.ToolTip = Loc.GetString($"rings-color-{color.ToString().ToLowerInvariant()}"));
            var chip = Accent(color);
            chip.MinHeight = 16;
            chip.Margin = new Thickness(1, 4);
            choice.AddChild(chip);
            if (selected == color)
                chip.AddChild(marker);

            choice.OnPressed += _ =>
            {
                selected = color;
                marker.Orphan();
                chip.AddChild(marker);
            };
            palette.AddChild(choice);
        }

        _page.AddChild(palette);
        _page.AddChild(LocalizedLabel("rings-sound"));
        var tone = new OptionButton();
        tone.AddItem(string.Empty, (int) RingsTone.Bell);
        tone.AddItem(string.Empty, (int) RingsTone.Pda);
        tone.SelectId((int) entry.Tone);
        tone.OnItemSelected += args => tone.SelectId(args.Id);
        Localize(() =>
        {
            tone.SetItemText(tone.GetIdx((int) RingsTone.Bell), Loc.GetString("rings-sound-bell"));
            tone.SetItemText(tone.GetIdx((int) RingsTone.Pda), Loc.GetString("rings-sound-pda"));
        });
        _page.AddChild(tone);

        var enabled = new CheckBox { Pressed = entry.Enabled };
        Localize(() => enabled.Text = Loc.GetString("rings-receive"));
        _page.AddChild(enabled);
        var save = new Button();
        Localize(() => save.Text = Loc.GetString("rings-save"));
        save.OnPressed += _ =>
        {
            var normalizedNote = note.Text.Trim();
            var selectedTone = (RingsTone) tone.SelectedId;
            if (normalizedNote == entry.Note && selected == entry.Color
                && selectedTone == entry.Tone && enabled.Pressed == entry.Enabled)
            {
                // The draft is unchanged, but the cached notification status can be stale.
                ReturnToList();
                return;
            }

            // Keep the editor open until the server actually changes the selected row.
            _send(new RingsEditMessage(entry.Id, note.Text, selected, selectedTone, enabled.Pressed));
        };
        _page.AddChild(save);
    }
}
