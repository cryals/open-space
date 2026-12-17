using System.Globalization;
using Content.Client.Localizations;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.ResourceManagement;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Whiteboard;

[GenerateTypedNameReferences]
public sealed partial class WhiteboardWindow : FancyWindow
{
    private const string IconRoot = "/Textures/_Arcane/Interface/Paint/";
    private static readonly Vector2 EditorMin = new(700, 580);
    private static readonly Vector2 EditorMax = new(1200, 800);

    private static readonly (string Key, string Hex)[] Presets =
    [
        ("black", "#20272d"),
        ("red", "#b9243b"),
        ("blue", "#244daf"),
        ("green", "#216447"),
        ("purple", "#743da4"),
        ("orange", "#d05b17"),
    ];

    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private IResourceCache _resources = default!;

    private bool _editable;
    private static bool _showGrid;
    private Tool _tool;
    private readonly StyleBoxFlat _ink = new() { BackgroundColor = Color.FromHex("#20272d") };
    private readonly List<Button> _swatches = new();
    private readonly (Button Button, Label Label, string Key)[] _toolButtons;

    public event Action? FrameUpdated;
    public bool Erasing => _tool == Tool.Eraser;
    public bool Sampling => _tool == Tool.Eyedropper;

    private enum Tool : byte
    {
        Marker,
        Eraser,
        Eyedropper,
    }

    public WhiteboardWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        MinSize = EditorMin;
        MaxSize = EditorMax;
        _toolButtons =
        [
            AddTool(Tool.Marker, StyleClass.ButtonOpenRight, "whiteboard-tool-marker", "brush"),
            AddTool(Tool.Eraser, StyleClass.ButtonOpenBoth, "whiteboard-tool-eraser", "eraser"),
            AddTool(Tool.Eyedropper, StyleClass.ButtonOpenLeft, "whiteboard-tool-eyedropper", "picker"),
        ];
        _toolButtons[0].Button.Pressed = true;
        SetInk(_ink.BackgroundColor);
        CurrentInk.PanelOverride = _ink;
        ColorTool.Pressed = true;
        GridTool.Pressed = _showGrid;
        Canvas.ShowGrid = _showGrid;
        GridTool.OnToggled += args => Canvas.ShowGrid = _showGrid = args.Pressed;
        ColorTool.OnToggled += _ => RefreshDrawingTools();
        foreach (var (_, hex) in Presets)
        {
            var color = Color.FromHex(hex);
            var button = new Button
            {
                MinSize = new Vector2(22, 24),
                StyleBoxOverride = new StyleBoxFlat { BackgroundColor = color },
            };
            button.OnPressed += _ =>
            {
                SetInk(color);
                SelectTool(Tool.Marker);
            };
            _swatches.Add(button);
            Swatches.AddChild(button);
        }

        RefreshText();
    }

    private (Button, Label, string) AddTool(Tool tool, string edge, string key, string texture)
    {
        var button = new Button { MinSize = new Vector2(32, 32), ToggleMode = true };
        button.StyleClasses.Add(edge);
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 5,
            MouseFilter = MouseFilterMode.Ignore,
        };
        row.AddChild(new TextureRect
        {
            Texture = _resources.GetTexture($"{IconRoot}{texture}.svg.192dpi.png"),
            SetSize = new Vector2(18, 18),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        });
        var label = new Label { MouseFilter = MouseFilterMode.Ignore };
        row.AddChild(label);
        button.AddChild(row);
        button.OnPressed += _ => SelectTool(tool);
        Tools.AddChild(button);
        return (button, label, key);
    }

    internal void OpenEditor(Vector2? savedPosition)
    {
        if (savedPosition is { } position)
            base.Open(position);
        else
            OpenCentered();

        // BaseWindow restores the position after adding the window to the tree.
        UpdateWindowBounds();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        UserInterfaceManager.WindowRoot.OnResized += UpdateWindowBounds;
        _localization.CultureChanged += OnCultureChanged;
        RefreshText();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        UserInterfaceManager.WindowRoot.OnResized -= UpdateWindowBounds;
        base.ExitedTree();
    }

    // On small viewports, let the scroll container keep the full palette reachable.
    private void UpdateWindowBounds()
    {
        var viewport = UserInterfaceManager.WindowRoot.Size;
        if (viewport.X <= 0f || viewport.Y <= 0f)
            return;

        MaxSize = Vector2.Min(EditorMax, viewport);
        MinSize = Vector2.Min(EditorMin, MaxSize);
        SetSize = Vector2.Clamp(SetSize, MinSize, MaxSize);
        ClampPosition(viewport);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        var beforePosition = Position;
        var beforeSize = SetSize;
        base.MouseMove(args);

        var requested = SetSize;
        SetSize = Vector2.Clamp(requested, MinSize, MaxSize);
        // BaseWindow honors the minimum when dragging, but not the maximum.
        // Keep the opposite edge fixed when the top or left hits the maximum.
        var correction = requested - SetSize;
        var offset = new Vector2(
            Position.X != beforePosition.X && requested.X != beforeSize.X ? correction.X : 0f,
            Position.Y != beforePosition.Y && requested.Y != beforeSize.Y ? correction.Y : 0f);
        ClampPosition(UserInterfaceManager.WindowRoot.Size, offset);
    }

    private void ClampPosition(Vector2 viewport, Vector2 offset = default)
    {
        if (Parent == null || viewport.X <= 0f || viewport.Y <= 0f)
            return;

        var position = Vector2.Clamp(Position + offset, Vector2.Zero, Vector2.Max(viewport - SetSize, Vector2.Zero));
        if (position != Position)
            LayoutContainer.SetPosition(this, position);
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => RefreshText();

    private void RefreshText()
    {
        Title = Loc.GetString("whiteboard-window-title");
        foreach (var (button, label, key) in _toolButtons)
            button.ToolTip = label.Text = Loc.GetString(key);

        GridTool.Text = Loc.GetString("whiteboard-tool-grid");
        ColorTool.Text = Loc.GetString("whiteboard-tool-color");
        WipeHelp.Text = Loc.GetString("whiteboard-window-wipe-help");
        for (var i = 0; i < _swatches.Count; i++)
            _swatches[i].ToolTip = Loc.GetString("whiteboard-ink-" + Presets[i].Key);

        SetImageSize(Canvas.ImageSize);
        RefreshDrawingTools();
    }

    internal void SampleInk(Color color)
    {
        SetInk(color);
        SelectTool(Tool.Marker);
    }

    private void SetInk(Color color)
    {
        Picker.Color = color;
        Picker.ReferenceColor = color;
        _ink.BackgroundColor = color;
    }

    private void SelectTool(Tool tool)
    {
        Canvas.EndStroke();
        _tool = tool;
        for (var i = 0; i < _toolButtons.Length; i++)
            _toolButtons[i].Button.Pressed = i == (int) tool;

        RefreshDrawingTools();
    }

    internal void SetEditable(bool editable)
    {
        _editable = editable;
        RefreshDrawingTools();
    }

    private void RefreshDrawingTools()
    {
        Canvas.Interactive = _editable;
        ColorTool.Disabled = !_editable;
        foreach (var (button, _, _) in _toolButtons)
            button.Disabled = !_editable;
        foreach (var button in _swatches)
            button.Disabled = !_editable;

        Picker.Visible = _editable && ColorTool.Pressed;
        ModeText.Text = Loc.GetString(!_editable ? "whiteboard-window-view" : _tool switch
        {
            Tool.Eraser => "whiteboard-window-erase",
            Tool.Eyedropper => "whiteboard-window-sample",
            _ => "whiteboard-window-draw",
        });
    }

    internal void SetImageSize(Vector2i size)
    {
        Canvas.ImageSize = size;
        ResolutionText.Text = Loc.GetString("whiteboard-window-resolution", ("width", size.X), ("height", size.Y));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _ink.BackgroundColor = Picker.Color;
        FrameUpdated?.Invoke();
    }
}
