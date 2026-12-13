using System.Linq;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Robust.Client;
using Robust.Client.Console;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.ContentPack;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.RpBinder;

/// <summary>
/// Owns the local Binder session: wheel entries, shortcuts and timed playback.
/// </summary>
public sealed partial class RpBinderController : UIController, IOnStateChanged<GameplayState>
{
    [Dependency] private IBaseClient _baseClient = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    private const int PageSize = 7;

    internal static readonly RpIcon BinderIcon = new() { Kind = "texture", Value = "/Textures/Interface/emotes.svg.192dpi.png" };
    internal static readonly RpIcon FolderIcon = new() { Kind = "rsi", Value = "/Textures/Objects/Misc/folders.rsi", State = "folder-white" };
    private static readonly RpIcon SettingsIcon = new() { Kind = "texture", Value = "/Textures/Interface/VerbIcons/settings.svg.192dpi.png" };
    private static readonly RpIcon StopIcon = new() { Kind = "texture", Value = "/Textures/Interface/VerbIcons/close.svg.192dpi.png" };
    private static readonly RpIcon NextIcon = new() { Kind = "texture", Value = "/Textures/Interface/NavMap/beveled_arrow_east.png" };

    private readonly List<IKeyBinding> _bindings = [];
    private RpBinderStorage? _storage;
    private RpBinderData? _data;
    private bool _inGame;
    private bool _bindsDirty;
    private RpBinderWindow? _window;
    private Queue<RpLine>? _queue;
    private EntityUid? _actor;
    private string? _actorDepartment;
    private TimeSpan _next;
    private TimeSpan _readyAt;

    internal RpBinderData Data => _data ??= Storage.Load();
    private RpBinderStorage Storage => _storage ??= new(_resources.UserData, _serialization, _log.GetSawmill("rp-binder"));
    private ChatUIController Chat => UIManager.GetUIController<ChatUIController>();

    public void OnStateEntered(GameplayState state)
    {
        _inGame = true;
        _window?.Close();
        _bindsDirty = true;
        StartDepartmentTracking();
        _input.OnKeyBindingAdded += KeyBindingChanged;
        _input.OnKeyBindingRemoved += KeyBindingChanged;
    }

    public void OnStateExited(GameplayState state)
    {
        _inGame = false;
        StopDepartmentTracking();
        _input.OnKeyBindingAdded -= KeyBindingChanged;
        _input.OnKeyBindingRemoved -= KeyBindingChanged;
        ClearBindings();
        _window?.Close();
        Cancel(false);
        _readyAt = default;
    }

    internal bool IsInRound => _inGame;

    internal bool Save()
    {
        if (!Storage.Save(Data))
            return false;

        Cancel(false);
        _bindsDirty = true;
        return true;
    }

    internal bool SwitchProfile(int index)
    {
        var previous = Data.Active;
        if (previous == index)
            return true;

        Data.Active = index;
        if (Save())
        {
            _window?.RefreshProfile();
            return true;
        }

        Data.Active = previous;
        return false;
    }

    private void KeyBindingChanged(IKeyBinding binding)
    {
        if (!_bindings.Contains(binding))
            _bindsDirty = true;
    }

    private void ClearBindings()
    {
        var human = _input.Contexts.GetContext("human");
        foreach (var binding in _bindings)
        {
            _input.RemoveBinding(binding, markModified: false);
            _input.SetInputCommand(binding.Function, null);
            human.RemoveFunction(binding.Function);
        }
        _bindings.Clear();
    }

    private void Rebind()
    {
        ClearBindings();
        var human = _input.Contexts.GetContext("human");
        var slot = 0;
        var registered = new List<RpChord>();
        foreach (var entry in Data.Current.Entries)
        {
            if (!entry.IsAvailableIn(CurrentDepartment?.ID) || entry.Chord is not { IsValid: true } chord ||
                registered.Any(chord.Overlaps) || NativeConflicts(chord).Any())
                continue;

            registered.Add(chord);

            // These are runtime-only functions intercepted by SetInputCommand, not gameplay network binds.
            BoundKeyFunction function = $"ArcaneRpBinder{slot++}";
            var (a, b, c) = chord.Modifiers();
            human.AddFunction(function);
            _input.SetInputCommand(function, InputCmdHandler.FromDelegate(_ =>
            {
                if (!_bindsDirty && _window == null && UIManager.KeyboardFocused == null &&
                    _input.IsKeyDown(Keyboard.Key.Control) == chord.Ctrl &&
                    _input.IsKeyDown(Keyboard.Key.Alt) == chord.Alt &&
                    _input.IsKeyDown(Keyboard.Key.Shift) == chord.Shift &&
                    !_input.IsKeyDown(Keyboard.Key.LSystem) && !_input.IsKeyDown(Keyboard.Key.RSystem) &&
                    !UIManager.ModalRoot.Children.Any(c => c.VisibleInTree))
                    RunAvailable(entry);
            }));
            _bindings.Add(_input.RegisterBinding(new KeyBindingRegistration
            {
                Function = function,
                BaseKey = chord.Key,
                Mod1 = a,
                Mod2 = b,
                Mod3 = c,
            }, markModified: false));
        }
        _bindsDirty = false;
    }

    internal IEnumerable<string> NativeConflicts(RpChord chord)
    {
        var human = _input.Contexts.GetContext("human");
        return _input.AllBindings
            .Where(binding => !_bindings.Contains(binding) &&
                (human.FunctionExistsHierarchy(binding.Function) || binding.BindingType == KeyBindingType.Command) &&
                chord.Overlaps(binding.BaseKey, binding.Mod1, binding.Mod2, binding.Mod3))
            .Select(b => b.Function.FunctionName)
            .Distinct()
            .Select(name => _loc.TryGetString($"ui-options-function-{CaseConversion.PascalToKebab(name)}", out var label)
                ? label : Loc.GetString("arcane-rp-other-shortcut"))
            .Distinct()
            .Order(StringComparer.CurrentCulture);
    }

    internal RadialMenuOptionBase Wheel()
    {
        UpdateDepartment(force: true);
        var nested = new List<RadialMenuOptionBase>
        {
            Action(Loc.GetString("arcane-rp-editor"), SettingsIcon, () => OpenEditor(), 0),
            DepartmentWheel(null, null, 2),
        };
        if (CurrentDepartment is { } department)
            nested.Add(DepartmentWheel(department.ID, DepartmentIcon, 3));
        if (_queue != null)
            nested.Add(Action(Loc.GetString("arcane-rp-cancel"), StopIcon, () => Cancel(true), 1));

        if (Data.Profiles.Count > 1)
        {
            var profiles = Data.Profiles.Select((p, index) => Action(
                Loc.GetString(index == Data.Active ? "arcane-rp-active-profile" : "arcane-rp-use-profile",
                    ("profile", RpBinderWindow.ProfileLabel(p))), BinderIcon, () =>
                {
                    if (!SwitchProfile(index))
                        Notice("arcane-rp-save-error");
                }, index)).ToArray();
            nested.Add(new RadialMenuNestedLayerOption(profiles, 115)
            {
                ToolTip = Loc.GetString("arcane-rp-active-profile", ("profile", RpBinderWindow.ProfileLabel(Data.Current))),
                IconSpecifier = Icon(NextIcon),
                Order = 4,
            });
        }

        return new RadialMenuNestedLayerOption(nested, 125)
        {
            ToolTip = Loc.GetString("arcane-rp-title"),
            IconSpecifier = Icon(BinderIcon),
            Order = int.MaxValue,
        };
    }

    private RadialMenuOptionBase DepartmentWheel(string? department, SpriteSpecifier? sprite, int order)
    {
        return new RadialMenuNestedLayerOption(FolderLayer(department, -1), 115)
        {
            ToolTip = DepartmentName(department),
            IconSpecifier = RadialMenuIconSpecifier.With(sprite) ?? Icon(BinderIcon),
            Order = order,
        };
    }

    private List<RadialMenuOptionBase> FolderLayer(string? department, int parent)
    {
        var profile = Data.Current;
        var options = new List<RadialMenuOptionBase>();
        for (var i = 0; i < profile.Folders.Count; i++)
        {
            var folder = profile.Folders[i];
            if (folder.Parent != parent || !profile.FolderVisible(i, department))
                continue;

            options.Add(new RadialMenuNestedLayerOption(FolderLayer(department, i), 115)
            {
                ToolTip = folder.Name,
                IconSpecifier = Icon(folder.Icon ?? FolderIcon),
                Order = options.Count,
            });
        }

        foreach (var entry in profile.Entries.Where(e => e.Department == department && e.Folder == parent))
        {
            var title = entry.Chord is { } chord ? $"{entry.Name} · {chord.Display(_input)}" : entry.Name;
            options.Add(new RadialMenuActionOption<RpEntry>(RunAvailable, entry)
            {
                ToolTip = title,
                Order = options.Count,
                IconSpecifier = RadialMenuIconSpecifier.With(EntrySprite(entry)) ?? Icon(BinderIcon),
            });
        }

        if (options.Count == 0)
            options.Add(Action(Loc.GetString("arcane-rp-empty-folder-wheel"), SettingsIcon, () => OpenEditor(department ?? string.Empty), 0));

        return Page(0);

        List<RadialMenuOptionBase> Page(int start)
        {
            var page = options.Skip(start).Take(PageSize).ToList();
            if (start + PageSize < options.Count)
                page.Add(new RadialMenuNestedLayerOption(Page(start + PageSize), 115)
                {
                    ToolTip = Loc.GetString("arcane-rp-more"),
                    IconSpecifier = Icon(NextIcon),
                    Order = int.MaxValue,
                });
            return page;
        }
    }

    internal SpriteSpecifier? EntrySprite(RpEntry entry) => Sprite(entry.Icon)
        ?? (entry.Emote is { } id && _prototypes.TryIndex<EmotePrototype>(id, out var emote)
            ? emote.Icon
            : Sprite(BinderIcon));

    private RadialMenuOptionBase Action(string label, RpIcon icon, Action callback, int order)
        => new RadialMenuActionOption<Action>(act => act(), callback)
        {
            ToolTip = label,
            IconSpecifier = Icon(icon),
            Order = order,
        };

    private RadialMenuIconSpecifier? Icon(RpIcon? icon) => Sprite(icon) is { } sprite
        ? RadialMenuIconSpecifier.With(sprite)
        : null;

    internal SpriteSpecifier? Sprite(RpIcon? icon)
    {
        if (icon == null || !RpIcon.IsValid(icon))
            return null;

        if (icon.Kind == "entity")
            return _prototypes.TryIndex<EntityPrototype>(icon.Value, out var proto) && !proto.Abstract
                ? new SpriteSpecifier.EntityPrototype(icon.Value)
                : null;

        if (!icon.Value.StartsWith("/Textures/", StringComparison.Ordinal) || icon.Value.Contains("..", StringComparison.Ordinal))
            return null;

        var path = new ResPath(icon.Value);
        if (icon.Kind == "rsi" && path.Extension == "rsi" && icon.State is { } state &&
            _cache.TryGetResource<RSIResource>(path, out var rsi) && rsi.RSI.TryGetState(state, out _))
            return new SpriteSpecifier.Rsi(path, state);

        if (icon.Kind == "texture" && path.Extension == "png" && _resources.ContentFileExists(path))
            return new SpriteSpecifier.Texture(path);

        return null;
    }

    /// <summary>
    /// Resolves editor icons even when the main menu has no running entity systems.
    /// </summary>
    internal Texture? IconTexture(SpriteSpecifier? sprite)
    {
        switch (sprite)
        {
            case SpriteSpecifier.Texture texture:
                return _cache.TryGetResource<TextureResource>(SpriteSystem.TextureRoot / texture.TexturePath, out var png)
                    ? png.Texture
                    : null;
            case SpriteSpecifier.Rsi rsi:
                return _cache.TryGetResource<RSIResource>(SpriteSystem.TextureRoot / rsi.RsiPath, out var resource) &&
                       resource.RSI.TryGetState(rsi.RsiState, out var state)
                    ? state.Frame0
                    : null;
            case SpriteSpecifier.EntityPrototype entity:
                if (_entities.SystemOrNull<SpriteSystem>() is { } sprites)
                    return sprites.Frame0(entity);

                // Offline, use a prototype's static icon if it has one; rendering the entity itself needs a world.
                if (_prototypes.TryIndex<EntityPrototype>(entity.EntityPrototypeId, out var prototype) &&
                    prototype.TryComp(out IconComponent? icon, _componentFactory) &&
                    IconTexture(icon.Icon) is { } staticIcon)
                    return staticIcon;

                return IconTexture(Sprite(BinderIcon));
            default:
                return null;
        }
    }

    internal void OpenEditor(string? department = null)
    {
        if (_window is { IsOpen: true })
        {
            if (department != null)
                _window.OpenDepartment(department);
            _window.MoveToFront();
            return;
        }

        var window = new RpBinderWindow(this, department);
        _window = window;
        window.OnClose += () => _window = null;
        window.OpenCentered();
    }

    internal void RunAvailable(RpEntry entry)
    {
        if (!_inGame)
            return;

        UpdateDepartment(force: true);
        if (entry.IsAvailableIn(CurrentDepartment?.ID))
            Run(entry);
    }

    internal void Run(RpEntry entry)
    {
        if (!_inGame || _player.LocalEntity is not { } entity)
            return;

        if (_queue != null || _timing.RealTime < _readyAt)
        {
            Notice("arcane-rp-busy");
            return;
        }

        if (entry.Emote is { } id)
        {
            if ((Chat.CanSendChannels & ChatSelectChannel.Emotes) == 0 ||
                !_prototypes.TryIndex<EmotePrototype>(id, out var prototype) || !CanPlayNative(_entities, entity, prototype))
            {
                Notice("arcane-rp-unavailable");
                return;
            }

            _entities.RaisePredictiveEvent(new PlayEmoteMessage(prototype.ID));
            _readyAt = _timing.RealTime + TimeSpan.FromSeconds(1.5);
            return;
        }

        if (!RpScript.TryParse(entry.Script, entry.Delay, out var lines, Random.Shared)
            || lines.Any(line => line.Text.Length > Chat.MaxMessageLength))
        {
            Notice("arcane-rp-unavailable");
            return;
        }

        _actor = entity;
        _actorDepartment = CurrentDepartment?.ID;
        _queue = new Queue<RpLine>(lines);
        _next = _timing.RealTime;
        Tick();
    }

    /// <summary>
    /// Combines the wheel's presentation filters with the native server permission rule.
    /// </summary>
    internal static bool CanPlayNative(IEntityManager entities, EntityUid player, EmotePrototype emote)
        => emote.Category != EmoteCategory.Invalid && emote.ChatTriggers.Count > 0 &&
           entities.System<Content.Client.Chat.ChatSystem>().AllowedToUseEmote(player, emote);

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (!_inGame || !_baseClient.RunLevel.IsInGameLike())
            return;

        UpdateDepartment();
        if (_bindsDirty)
        {
            Rebind();
            _window?.UpdateShortcut(feedback: false);
        }

        Tick();
    }

    private void Tick()
    {
        if (_queue == null)
            return;

        if (_actor is not { } actor || actor != _player.LocalEntity)
        {
            Cancel(false);
            return;
        }

        // A running sequence observes replicated role changes immediately, independently of the wheel's polling.
        UpdateDepartment(force: true);
        if (_queue == null || _actorDepartment != CurrentDepartment?.ID)
        {
            Cancel(false);
            return;
        }

        var now = _timing.RealTime;
        if (now < _next)
            return;

        var line = _queue.Dequeue();
        var channel = line.Emote ? ChatSelectChannel.Emotes : ChatSelectChannel.Local;
        if ((Chat.CanSendChannels & channel) == 0 || line.Text.Length > Chat.MaxMessageLength)
        {
            Cancel(false);
            Notice("arcane-rp-unavailable");
            return;
        }

        // The fixed command leaves chat limits and target validation on the server, without interpreting radio prefixes.
        var mode = line.Emote ? "me" : "say";
        var department = _actorDepartment == null ? "general" : "department:" + _actorDepartment;
        _console.ExecuteCommand($"arcane-rp-local {mode} {_entities.GetNetEntity(actor)} \"{CommandParsing.Escape(department)}\" \"{CommandParsing.Escape(line.Text)}\"");
        _next = now + TimeSpan.FromSeconds(line.Pause);
        _readyAt = now + TimeSpan.FromSeconds(1.5);
        if (_queue.Count == 0)
            Cancel(false);
    }

    internal bool IsRunning => _queue != null;

    internal void Cancel(bool feedback)
    {
        var hadQueue = _queue != null;
        _queue = null;
        _actor = null;
        _actorDepartment = null;
        if (hadQueue && feedback)
            Notice("arcane-rp-stopped");
    }

    private void Notice(string key)
    {
        var box = UIManager.ActiveScreen?.GetWidget<ChatBox>() ?? UIManager.ActiveScreen?.GetWidget<ResizableChatBox>();
        box?.AddLine(Loc.GetString(key), Color.Orange);
    }
}
