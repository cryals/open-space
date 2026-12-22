using System.Globalization;
using System.Linq;
using Content.OpenSpace.Shared.CrewPoll;
using Content.Client._Arcane.PDA;
using Content.Client.Localizations;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Timing;

namespace Content.OpenSpace.Client.CrewPoll;

[GenerateTypedNameReferences]
public sealed partial class CrewPollUiFragment : BoxContainer, IPdaThemeable
{
    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<LineEdit> _inputs = [];
    private PdaInteriorPalette _palette = PdaInteriorTheme.FromSecondary(PdaInteriorTheme.DefaultScannerSecondary);
    private CrewPollUiState? _state;
    private int? _choice;
    private bool _editing;
    private bool _history;
    private bool _cancelling;
    private int _seconds = -1;

    public event Action<CartridgeMessageEvent>? OnSubmit;

    /// <summary>
    /// Builds the optional answer fields and binds the ballot actions.
    /// </summary>
    public CrewPollUiFragment()
    {
        IoCManager.InjectDependencies(this);
        RobustXamlLoader.Load(this);
        QuestionInput.IsValid = text => text.Length <= CrewPollCreateMessage.MaxQuestionLength;
        QuestionInput.OnTextChanged += _ => ValidateDraft();
        for (var i = 0; i < CrewPollCreateMessage.MaxOptions; i++)
        {
            var input = new LineEdit { IsValid = text => text.Length <= CrewPollCreateMessage.MaxOptionLength };
            input.OnTextChanged += _ => ValidateDraft();
            _inputs.Add(input);
            OptionInputs.AddChild(input);
        }

        Duration.OnItemSelected += args => Duration.SelectId(args.Id);
        CreateTile.OnPressed += _ =>
        {
            if (_state?.CanCreate != true)
                return;

            _editing = true;
            _history = _cancelling = false;
            Render();
        };
        ActiveTile.OnPressed += _ =>
        {
            _editing = false;
            _history = _cancelling = false;
            Render();
        };
        HistoryTile.OnPressed += _ =>
        {
            _history = true;
            _editing = _cancelling = false;
            Render();
        };
        CancelPoll.OnPressed += _ =>
        {
            _cancelling = true;
            _history = _editing = false;
            CancellationReason.Text = string.Empty;
            Render();
        };
        CancellationReason.IsValid = text => text.Length <= CrewPollCancelMessage.MaxReasonLength;
        CancellationReason.OnTextChanged += _ => ValidateDraft();
        Cancel.OnPressed += _ =>
        {
            _editing = _cancelling = false;
            Render();
        };
        Submit.OnPressed += _ => SubmitAction();
        Translate(CrewPollCreateMessage.DefaultMinutes);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        if (PdaInteriorTheme.TryGetAncestorPalette(this, out var palette))
            ApplyPdaTheme(palette);
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current)
    {
        Translate(Duration.SelectedId);
        Render();
    }

    private void Translate(int selected)
    {
        QuestionInput.PlaceHolder = Loc.GetString("crew-poll-question");
        for (var i = 0; i < _inputs.Count; i++)
        {
            var key = i < CrewPollCreateMessage.MinOptions ? "crew-poll-answer" : "crew-poll-extra";
            _inputs[i].PlaceHolder = Loc.GetString(key, ("number", i + 1));
        }

        Cancel.Text = Loc.GetString("crew-poll-cancel");
        CreateTile.Text = Loc.GetString("crew-poll-create");
        ActiveTile.Text = Loc.GetString("crew-poll-active");
        HistoryTile.Text = Loc.GetString("crew-poll-history");
        CancelPoll.Text = Loc.GetString("crew-poll-cancel-action");
        CancellationReason.PlaceHolder = Loc.GetString("crew-poll-cancel-reason");
        CancellationHelp.SetMessage(Loc.GetString("crew-poll-cancel-help"), _palette.FgMuted);
        DurationLabel.Text = Loc.GetString("crew-poll-duration");
        Duration.Clear();
        AddDuration(CrewPollCreateMessage.ShortMinutes);
        AddDuration(CrewPollCreateMessage.DefaultMinutes);
        AddDuration(CrewPollCreateMessage.LongMinutes);
        Duration.SelectId(selected);
    }

    private void AddDuration(int minutes)
    {
        Duration.AddItem(Loc.GetString("crew-poll-minutes", ("minutes", minutes)), minutes);
    }

    /// <inheritdoc />
    public void ApplyPdaTheme(in PdaInteriorPalette palette)
    {
        _palette = palette;
        Divider.PanelOverride = new StyleBoxFlat(palette.Divider);
        Status.FontColorOverride = palette.FgMuted;
        Timer.FontColorOverride = palette.Fg;
        PdaInteriorTheme.ApplyTo(Navigation, palette);
        PdaInteriorTheme.ApplyTo(Editor, palette);
        PdaInteriorTheme.ApplyTo(Cancellation, palette);
        PdaInteriorTheme.ApplyTo(Actions, palette);
        Render();
    }

    /// <summary>
    /// Applies a server snapshot and clears any draft or selection from an earlier ballot.
    /// </summary>
    public void UpdateState(CrewPollUiState state)
    {
        if (_state?.PollId != state.PollId)
        {
            _cancelling = false;
            CancellationReason.Text = string.Empty;
        }

        if (_state?.PollId != state.PollId || !state.CanCreate)
        {
            _editing = false;
            QuestionInput.Text = string.Empty;
            foreach (var input in _inputs)
                input.Text = string.Empty;
        }

        if (_state?.PollId != state.PollId || state.Status != CrewPollStatus.Open)
            _choice = null;

        _state = state;
        if (!state.CanCancel)
            _cancelling = false;
        _seconds = -1;
        Render();
    }

    private CrewPollCreateMessage Draft()
    {
        var answers = _inputs.Select(input => input.Text).Where(text => !string.IsNullOrWhiteSpace(text)).ToArray();
        return new CrewPollCreateMessage(_state!.PollId, QuestionInput.Text, answers, Duration.SelectedId);
    }

    private void ValidateDraft()
    {
        if (_cancelling)
            Submit.Disabled = !CrewPollCreateMessage.ValidText(CancellationReason.Text, CrewPollCancelMessage.MaxReasonLength);
        else if (_editing)
            Submit.Disabled = !Draft().IsValid();
    }

    private void SubmitAction()
    {
        if (_state is not { } state)
            return;

        if (_cancelling && state.CanCancel)
        {
            if (CrewPollCreateMessage.ValidText(CancellationReason.Text, CrewPollCancelMessage.MaxReasonLength))
                OnSubmit?.Invoke(new CrewPollCancelMessage(state.PollId, CancellationReason.Text));
        }
        else if (_editing)
        {
            var draft = Draft();
            if (draft.IsValid())
                OnSubmit?.Invoke(draft);
        }
        else if (state.Status == CrewPollStatus.Open && _choice is { } option)
            OnSubmit?.Invoke(new CrewPollVoteMessage(state.PollId, option));
    }

    private void Render()
    {
        if (_state is not { } state)
            return;

        var open = state.Status == CrewPollStatus.Open;
        var running = open || state.Status == CrewPollStatus.Voted;
        StatusDot.FontColorOverride = running ? Color.FromHex("#3DDC6A") : Color.FromHex("#7B848E");
        Status.Text = Loc.GetString(state.Status switch
        {
            CrewPollStatus.NoRecord => "crew-poll-offline",
            CrewPollStatus.Idle => "crew-poll-idle",
            CrewPollStatus.Open => "crew-poll-open",
            CrewPollStatus.Voted => "crew-poll-voted",
            CrewPollStatus.Cancelled => "crew-poll-cancelled",
            _ => "crew-poll-closed",
        });
        CreateTile.Disabled = !state.CanCreate;
        CreateTile.ToolTip = state.CanCreate ? null
            : Loc.GetString(running ? "crew-poll-create-busy" : "crew-poll-create-access");
        ActiveTile.Disabled = false;
        var createStyle = PdaInteriorTheme.CreateButtonStyleBox(_palette);
        var activeStyle = PdaInteriorTheme.CreateButtonStyleBox(_palette);
        if (_editing)
        {
            createStyle.BorderColor = _palette.Fg;
            createStyle.BorderThickness = new Thickness(0, 0, 0, 2);
            createStyle.BackgroundColor = _palette.ItemHover;
        }
        else if (!_history)
        {
            activeStyle.BorderColor = _palette.Fg;
            activeStyle.BorderThickness = new Thickness(0, 0, 0, 2);
            activeStyle.BackgroundColor = _palette.ItemHover;
        }
        CreateTile.StyleBoxOverride = createStyle;
        ActiveTile.StyleBoxOverride = activeStyle;
        var historyStyle = PdaInteriorTheme.CreateButtonStyleBox(_palette);
        if (_history)
        {
            historyStyle.BorderColor = _palette.Fg;
            historyStyle.BorderThickness = new Thickness(0, 0, 0, 2);
            historyStyle.BackgroundColor = _palette.ItemHover;
        }
        HistoryTile.StyleBoxOverride = historyStyle;
        Timer.Visible = running && !_history;
        Editor.Visible = _editing;
        Cancellation.Visible = _cancelling;
        Cancel.Visible = _editing || _cancelling;
        CancelPoll.Visible = state.CanCancel && !_editing && !_history && !_cancelling;
        Ballot.Visible = !_editing && !_history && !_cancelling && state.Status != CrewPollStatus.Idle;
        HistoryList.Visible = _history;
        Actions.Visible = _editing || _cancelling || (!_history && (open || state.CanCancel));
        Submit.Visible = _editing || _cancelling || (!_history && open);
        Submit.Text = Loc.GetString(_cancelling ? "crew-poll-cancel-confirm"
            : _editing ? "crew-poll-start" : "crew-poll-submit");
        Submit.Disabled = open && (_choice == null || state.EndsAt <= _timing.CurTime);
        Choices.DisposeAllChildren();
        HistoryList.DisposeAllChildren();
        if (_history)
        {
            RenderHistory(state);
            return;
        }
        if (_cancelling)
        {
            ValidateDraft();
            return;
        }
        if (_editing)
        {
            Rules.SetMessage(Loc.GetString("crew-poll-rules"), _palette.FgMuted);
            ValidateDraft();
            return;
        }

        Question.Visible = state.Options.Length > 0;
        Question.SetMessage(state.Question, _palette.Fg);
        var total = state.Results?.Sum() ?? 0;
        var hint = state.Status switch
        {
            CrewPollStatus.NoRecord => Loc.GetString("crew-poll-no-record"),
            CrewPollStatus.Idle => string.Empty,
            CrewPollStatus.Open => Loc.GetString("crew-poll-pick"),
            CrewPollStatus.Voted => Loc.GetString("crew-poll-thanks"),
            CrewPollStatus.Cancelled => Loc.GetString("crew-poll-cancelled-reason", ("reason", state.CancellationReason)),
            _ => Loc.GetString("crew-poll-total", ("count", total)),
        };
        Hint.SetMessage(hint, _palette.FgMuted);

        for (var i = 0; i < state.Options.Length; i++)
        {
            if (open)
                AddChoice(i, OptionText(state.Options[i], state.DefaultOptions));
            else if (state.Results is { } results)
                AddResult(Choices, OptionText(state.Options[i], state.DefaultOptions), results[i], total);
        }
    }

    private static string OptionText(string text, bool defaults) => defaults ? Loc.GetString(text) : text;

    private void RenderHistory(CrewPollUiState state)
    {
        if (state.History.Length == 0)
        {
            var empty = new RichTextLabel { HorizontalExpand = true };
            empty.SetMessage(Loc.GetString("crew-poll-history-empty"), _palette.FgMuted);
            HistoryList.AddChild(empty);
            return;
        }

        for (var index = state.History.Length - 1; index >= 0; index--)
        {
            var poll = state.History[index];
            var entry = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 5 };
            var heading = new RichTextLabel { HorizontalExpand = true };
            heading.SetMessage(poll.Question, _palette.Fg);
            entry.AddChild(heading);
            var status = new RichTextLabel { HorizontalExpand = true };
            status.SetMessage(poll.CancellationReason.Length == 0 ? Loc.GetString("crew-poll-closed")
                : Loc.GetString("crew-poll-cancelled-reason", ("reason", poll.CancellationReason)), _palette.FgMuted);
            entry.AddChild(status);
            var total = poll.Counts.Sum();
            for (var option = 0; option < poll.Options.Length; option++)
                AddResult(entry, OptionText(poll.Options[option], poll.DefaultOptions), poll.Counts[option], total);
            var summary = new Label { Text = Loc.GetString("crew-poll-total", ("count", total)), FontColorOverride = _palette.FgMuted };
            entry.AddChild(summary);
            HistoryList.AddChild(entry);
            HistoryList.AddChild(new PanelContainer { SetHeight = 1, PanelOverride = new StyleBoxFlat(_palette.Divider) });
        }
    }

    private void AddChoice(int index, string text)
    {
        var style = PdaInteriorTheme.CreateButtonStyleBox(_palette, 9, 7);
        if (index == _choice)
        {
            style.BackgroundColor = _palette.ItemHover;
            style.BorderColor = _palette.Fg;
        }

        var button = new ContainerButton { StyleBoxOverride = style, HorizontalExpand = true };
        var row = new BoxContainer { SeparationOverride = 8 };
        row.AddChild(new Label
        {
            Text = index == _choice ? "●" : "○",
            FontColorOverride = _palette.Fg,
            VerticalAlignment = VAlignment.Center,
        });
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text, _palette.Fg);
        row.AddChild(label);
        button.AddChild(row);
        button.OnPressed += _ =>
        {
            _choice = index;
            Render();
        };
        Choices.AddChild(button);
    }

    private void AddResult(BoxContainer target, string text, int votes, int total)
    {
        var ratio = total == 0 ? 0f : (float) votes / total;
        var row = new BoxContainer { SeparationOverride = 8 };
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text, _palette.Fg);
        row.AddChild(label);
        row.AddChild(new Label
        {
            Text = Loc.GetString("crew-poll-tally", ("votes", votes), ("percent", (int) MathF.Round(ratio * 100))),
            FontColorOverride = _palette.Fg,
        });
        target.AddChild(row);
        target.AddChild(new ProgressBar
        {
            SetHeight = 6,
            MaxValue = 1,
            Value = ratio,
            BackgroundStyleBoxOverride = new StyleBoxFlat(_palette.Divider),
            ForegroundStyleBoxOverride = new StyleBoxFlat(_palette.Fg),
        });
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!Timer.Visible || _state == null)
            return;

        var seconds = Math.Max(0, (int) Math.Ceiling((_state.EndsAt - _timing.CurTime).TotalSeconds));
        if (seconds == _seconds)
            return;

        _seconds = seconds;
        Timer.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        if (seconds == 0)
            Submit.Disabled = true;
    }
}
