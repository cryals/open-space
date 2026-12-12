using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Systems;

namespace Content.Arcane.Client.Knowledge;

/// <summary>
/// One skill in the character window's knowledge tab, kept alive between updates so that changes are shown in place.
/// </summary>
public sealed class KnowledgeEntry : PanelContainer
{
    private const int MaxLevel = KnowledgeComponent.MaxSkillLevel;

    private static readonly Color PanelColor = Color.FromHex("#1e1e26");
    private static readonly Color BarBackgroundColor = Color.FromHex("#0f0f14");
    private static readonly Color ExperienceColor = Color.FromHex("#4f8fd6");
    private static readonly Color BonusColor = Color.FromHex("#6fcf6f");
    private static readonly Color PenaltyColor = Color.FromHex("#e06c6c");
    private static readonly Color[] MasteryColors =
    [
        Color.FromHex("#9a9aa2"),
        Color.FromHex("#e6e6e6"),
        Color.FromHex("#6fcf6f"),
        Color.FromHex("#4f8fd6"),
        Color.FromHex("#e6b84f"),
    ];

    private readonly CommonKnowledgeSystem _knowledge;
    private readonly SpriteSystem _sprite;
    private readonly StyleBoxFlat _stripeStyle = new();
    private readonly StyleBoxFlat _levelStyle = new();
    private readonly TextureRect _icon = new()
    {
        SetSize = new Vector2(32, 32),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Top,
    };
    private readonly RichTextLabel _name = new() { HorizontalExpand = true };
    private readonly Label _mastery = new() { VerticalAlignment = VAlignment.Top };
    private readonly ProgressBar _levelBar;
    private readonly ProgressBar _experienceBar;
    private readonly Label _level = CreateValueLabel();
    private readonly Label _experience = CreateValueLabel();
    private readonly Label? _levelCaption;
    private readonly Label? _experienceCaption;

    private KnowledgeInfo? _info;

    public KnowledgeEntry(CommonKnowledgeSystem knowledge, SpriteSystem sprite, bool showProgress)
    {
        _knowledge = knowledge;
        _sprite = sprite;

        MouseFilter = MouseFilterMode.Pass; // for the tooltip to exist
        PanelOverride = new StyleBoxFlat { BackgroundColor = PanelColor };

        _levelBar = CreateBar(_levelStyle, MaxLevel);
        _experienceBar = CreateBar(new StyleBoxFlat { BackgroundColor = ExperienceColor }, 1);

        var title = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        title.AddChild(_name);
        title.AddChild(_mastery);

        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
            Margin = new Thickness(0, 4),
        };
        details.AddChild(title);
        if (showProgress)
        {
            _levelCaption = CreateCaption();
            _experienceCaption = CreateCaption();
            details.AddChild(CreateBarRow(_levelCaption, _levelBar, _level));
            details.AddChild(CreateBarRow(_experienceCaption, _experienceBar, _experience));
        }

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        row.AddChild(new PanelContainer { SetWidth = 4, PanelOverride = _stripeStyle });
        row.AddChild(_icon);
        row.AddChild(details);
        row.Margin = new Thickness(0, 0, 8, 0);

        AddChild(row);
    }

    public void SetInfo(KnowledgeInfo info, bool cultureChanged)
    {
        if (!cultureChanged && _info == info)
            return;

        if (_info == null || cultureChanged)
        {
            if (_levelCaption != null)
                _levelCaption.Text = Loc.GetString("knowledge-entry-level-label");
            if (_experienceCaption != null)
                _experienceCaption.Text = Loc.GetString("knowledge-entry-experience-label");
        }

        _info = info;

        var bonus = info.NetLevel - info.LearnedLevel;
        var signedBonus = bonus > 0 ? $"+{bonus}" : bonus.ToString();
        ToolTip = $"{info.Desc}\n{Loc.GetString("knowledge-entry-tooltip", ("learned", info.LearnedLevel), ("role", Signed(info.RoleBonus)), ("antag", Signed(info.AntagBonus)), ("chips", Signed(info.ChipBonus)))}";
        if (info.EquipmentBonus != 0)
            ToolTip += $"\n{Loc.GetString("knowledge-entry-equipment-tooltip", ("equipment", Signed(info.EquipmentBonus)))}";

        _stripeStyle.BackgroundColor = info.Color;
        _levelStyle.BackgroundColor = info.Color;
        _icon.Texture = info.Sprite is { } sprite ? _sprite.Frame0(sprite) : null;
        _name.Text = info.Name;
        _name.Modulate = info.Color;

        var mastery = _knowledge.GetMastery(info.NetLevel);
        _mastery.Text = Loc.GetString("knowledge-entry-level", ("level", info.NetLevel), ("max", info.MaxLevel));
        _mastery.FontColorOverride = MasteryColors[Math.Clamp(mastery, 0, MasteryColors.Length - 1)];

        _levelBar.MaxValue = info.MaxLevel;
        _levelBar.Value = info.NetLevel;
        _level.Text = bonus == 0
            ? Loc.GetString("knowledge-entry-level", ("level", info.NetLevel), ("max", info.MaxLevel))
            : Loc.GetString("knowledge-entry-level-bonus", ("level", info.NetLevel), ("max", info.MaxLevel), ("bonus", signedBonus));
        _level.FontColorOverride = bonus switch
        {
            > 0 => BonusColor,
            < 0 => PenaltyColor,
            _ => null,
        };

        var maxed = info.LearnedLevel >= info.MaxLevel;
        _experienceBar.MaxValue = Math.Max(info.ExpCost, 1);
        _experienceBar.Value = maxed ? _experienceBar.MaxValue : info.CurrentExp;
        _experience.Text = maxed
            ? Loc.GetString("knowledge-entry-experience-max")
            : Loc.GetString("knowledge-entry-experience", ("experience", info.CurrentExp), ("cost", info.ExpCost));
    }

    private static string Signed(int value)
        => value > 0 ? $"+{value}" : value.ToString();

    private static Label CreateValueLabel()
        => new()
        {
            MinWidth = 96,
            Align = Label.AlignMode.Right,
            StyleClasses = { "LabelSubText" },
        };

    private static ProgressBar CreateBar(StyleBox foreground, float max)
        => new()
        {
            MinValue = 0,
            MaxValue = max,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            SetHeight = 10,
            ForegroundStyleBoxOverride = foreground,
            BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = BarBackgroundColor },
        };

    private static Label CreateCaption() => new()
    {
        MinWidth = 36,
        StyleClasses = { "LabelSubText" },
    };

    private static BoxContainer CreateBarRow(Label caption, ProgressBar bar, Label value)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        row.AddChild(caption);
        row.AddChild(bar);
        row.AddChild(value);
        return row;
    }
}
