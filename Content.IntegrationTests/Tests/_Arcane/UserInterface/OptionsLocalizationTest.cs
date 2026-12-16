#nullable enable
using System.Globalization;
using System.IO;
using System.Linq;
using Content.Client.Localizations;
using Content.Arcane.Client.Options.UI.Tabs;
using Content.Arcane.Client.TTS;
using Content.Client.Gameplay;
using Content.Client.Options.UI;
using Content.Client.Options.UI.Tabs;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Content.Client.Bed.Cryostorage;
using Content.Shared.Bed.Cryostorage;

// CI selects shards by fully qualified name; retain the fixture's original assignment.
namespace Content.IntegrationTests.Tests.UserInterface;

[TestFixture]
public sealed class OptionsLocalizationTest : GameTest
{
    private static readonly EntProtoId LocalizedCrate = "CrateNPCDuck";
    private static readonly EntProtoId InheritedOre = "Coal90Unprocessed";
    private static PoolSettings ReconnectSettings => new() { Connected = true, DummyTicker = false };

    private static PoolSettings CleanClientSettings => new() { Fresh = true, Destructive = true };

    private static PoolSettings SavedEnglishSettings => new()
    {
        Fresh = true,
        Destructive = true,
        ClientBeforeIoC = (_, _) =>
        {
            using var config = new MemoryStream("[loc]\nculture_name = \"en-US\"\n"u8.ToArray());
            IoCManager.Resolve<IConfigurationManager>().LoadFromTomlStream(config);
        },
    };

    [Test]
    [PairConfig(nameof(CleanClientSettings))]
    public async Task CleanClientStartsInRussian()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.CfgMan.GetCVar(CVars.LocCultureName), Is.EqualTo("ru-RU"));
            Assert.That(Client.ResolveDependency<ILocalizationManager>().DefaultCulture!.Name, Is.EqualTo("ru-RU"));
        });
    }

    [Test]
    [PairConfig(nameof(SavedEnglishSettings))]
    public async Task StartupKeepsEnglishReadFromConfig()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.CfgMan.GetCVar(CVars.LocCultureName), Is.EqualTo("en-US"));
            Assert.That(Client.ResolveDependency<ILocalizationManager>().DefaultCulture!.Name, Is.EqualTo("en-US"));
        });
    }

    [Test]
    public async Task LanguageDropdownMatchesSavedCultureIgnoringCase()
    {
        var cfg = Client.CfgMan;
        OptionsMenu window = null!;
        Button defaults = null!;
        var previous = "ru-RU";
        var previousTheme = "";
        var previousMode = default(BaseButton.ActionMode);
        try
        {
            await Client.WaitAssertion(() =>
            {
                previous = cfg.GetCVar(CVars.LocCultureName);
                previousTheme = cfg.GetCVar(CVars.InterfaceTheme);
                cfg.SetCVar(CVars.LocCultureName, "ru-RU");
                cfg.SetCVar(CVars.InterfaceTheme, "");
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<OptionsUIController>().OpenWindow();
                window = ui.WindowRoot.Children.OfType<OptionsMenu>().Single();
                var misc = window.FindControl<MiscTab>("MiscTab");
                var language = misc.FindControl<OptionDropDown>("DropDownLanguage").Button;
                var theme = misc.FindControl<OptionDropDown>("DropDownHudTheme").Button;
                var apply = misc.Control.FindControl<Button>("ApplyButton");
                defaults = misc.Control.FindControl<Button>("DefaultButton");
                previousMode = defaults.Mode;

                Assert.That(cfg.GetCVar(CVars.InterfaceTheme), Is.Empty,
                    "An unset HUD theme must not make a clean settings tab dirty.");
                foreach (var (saved, canonical) in new[]
                         {
                             ("ru-RU", "ru-RU"),
                             ("ru-ru", "ru-RU"),
                             ("RU-RU", "ru-RU"),
                             ("en-us", "en-US"),
                         })
                {
                    cfg.SetCVar(CVars.LocCultureName, saved);
                    misc.Control.ReloadValues();
                    Assert.That(language.SelectedMetadata, Is.EqualTo(canonical));
                    Assert.That(theme.SelectedMetadata, Is.EqualTo("SS14DefaultTheme"));
                    Assert.That(apply.Disabled, Is.True, "Casing alone is not a pending change.");
                    // Defaults is shared by the entire tab, not just the language setting.
                    Assert.That(misc.LanguageOption.IsModifiedFromDefault(), Is.EqualTo(canonical != "ru-RU"),
                        "The language option must compare against the Russian client default.");
                    Assert.That(cfg.GetCVar(CVars.LocCultureName), Is.EqualTo(saved));
                }

                Assert.That(defaults.Disabled, Is.False, "Saved English differs from the client default.");
                // Deliver a click directly to the control in the headless client.
                defaults.Mode = BaseButton.ActionMode.Press;
            });

            await Client.DoGuiEvent(defaults, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick, BoundKeyState.Down, default, default, default, default));
            await Client.DoGuiEvent(defaults, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick, BoundKeyState.Up, default, default, default, default));

            await Client.WaitAssertion(() =>
            {
                var misc = window.FindControl<MiscTab>("MiscTab");
                var language = misc.FindControl<OptionDropDown>("DropDownLanguage").Button;
                Assert.That(language.SelectedMetadata, Is.EqualTo("ru-RU"));
                Assert.That(misc.LanguageOption.IsModifiedFromDefault(), Is.False);
                Assert.That(misc.Control.FindControl<Button>("ApplyButton").Disabled, Is.False,
                    "Resetting saved English to Russian is a real pending change.");
                Assert.That(cfg.GetCVar(CVars.LocCultureName), Is.EqualTo("en-us"),
                    "Resetting options does not save before Apply.");
                Assert.That(cfg.GetCVar(CVars.InterfaceTheme), Is.Empty);
            });
        }
        finally
        {
            await Client.WaitAssertion(() =>
            {
                cfg.SetCVar(CVars.LocCultureName, previous);
                cfg.SetCVar(CVars.InterfaceTheme, previousTheme);
                if (defaults != null)
                    defaults.Mode = previousMode;
                window?.Close();
            });
        }
    }

    [Test]
    public async Task RefreshPreservesPendingValues()
    {
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var culture = Client.CfgMan.GetCVar(CVars.LocCultureName);
            var controller = ui.GetUIController<OptionsUIController>();
            controller.OpenWindow();
            var window = ui.WindowRoot.Children.OfType<OptionsMenu>().Single();
            var graphics = window.FindControl<GraphicsTab>("GraphicsTab");
            var audio = window.FindControl<AudioTab>("AudioTab");
            var network = window.FindControl<NetworkTab>("NetworkTab");
            var tts = window.Tabs.Children.OfType<TTSOptionsTab>().Single();
            var ttsVolume = tts.FindControl<OptionSlider>("SliderVolumeTTS");
            var slider = graphics.FindControl<OptionSlider>("SharpnessSlider");
            var filter = graphics.FindControl<OptionDropDown>("DropDownFilterMode");
            var hearSelf = audio.FindControl<CheckBox>("HearSelfCheckBox");
            var prediction = network.FindControl<CheckBox>("NetPredictCheckbox");
            try
            {
                slider.Slider.Value = slider.Slider.Value == 0 ? 10 : 0;
                filter.Button.SelectId(1);
                hearSelf.Pressed = !hearSelf.Pressed;
                prediction.Pressed = !prediction.Pressed;
                ttsVolume.Slider.Value = ttsVolume.Slider.Value == 0 ? 10 : 0;
                var ttsValue = ttsVolume.Slider.Value;
                var ttsApply = tts.Control.FindControl<Button>("ApplyButton").Disabled;
                var value = slider.Slider.Value;
                var hear = hearSelf.Pressed;
                var predict = prediction.Pressed;
                var apply = graphics.Control.FindControl<Button>("ApplyButton").Disabled;
                var selectedTab = window.Tabs.CurrentTab;

                Client.CfgMan.SetCVar(CVars.LocCultureName, OtherCulture().Name);

                Assert.Multiple(() =>
                {
                    Assert.That(slider.Slider.Value, Is.EqualTo(value));
                    Assert.That(filter.Button.SelectedMetadata, Is.EqualTo("bilinear"));
                    Assert.That(hearSelf.Pressed, Is.EqualTo(hear));
                    Assert.That(prediction.Pressed, Is.EqualTo(predict));
                    Assert.That(ttsVolume.Slider.Value, Is.EqualTo(ttsValue));
                    Assert.That(tts.Control.FindControl<Button>("ApplyButton").Disabled, Is.EqualTo(ttsApply));
                    Assert.That(graphics.Control.FindControl<Button>("ApplyButton").Disabled, Is.EqualTo(apply));
                    Assert.That(window.Tabs.CurrentTab, Is.EqualTo(selectedTab));
                    Assert.That(slider.ValueLabel.Text, Is.EqualTo(loc.GetString("ui-options-value-percent", ("value", value / 10f))));
                    Assert.That(SelectedLabel(filter), Is.EqualTo(loc.GetString("ui-options-filter-bilinear")));
                });
                AssertLocalized(window, loc);
            }
            finally
            {
                Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
                window.UpdateTabs();
                window.Close();
            }
        });
    }

    [Test]
    [PairConfig(nameof(ReconnectSettings))]
    public async Task RefreshAfterReconnect()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        OptionsMenu window = null!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IStateManager>().CurrentState, Is.TypeOf<GameplayState>());
            ui.GetUIController<OptionsUIController>().OpenWindow();
            window = ui.WindowRoot.Children.OfType<OptionsMenu>().Single();
        });

        await Pair.Disconnect();
        await Client.WaitAssertion(() => Assert.That(ui.TryGetFirstWindow<OptionsMenu>(out _), Is.False));
        await Pair.Connect();
        await Client.WaitAssertion(() =>
        {
            var culture = Client.CfgMan.GetCVar(CVars.LocCultureName);
            try
            {
                ui.GetUIController<OptionsUIController>().OpenWindow();
                Assert.That(window.IsOpen, Is.True, "The controller must reuse its existing window.");
                Client.CfgMan.SetCVar(CVars.LocCultureName, OtherCulture().Name);
                AssertLocalized(window, Client.ResolveDependency<ILocalizationManager>());
            }
            finally
            {
                Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
                window.Close();
            }
        });
    }

    [Test]
    public async Task CultureCacheChangesOnlyForActualSwitch()
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var manager = Client.ResolveDependency<DynamicLocalizationManager>();
            var culture = Client.CfgMan.GetCVar(CVars.LocCultureName);
            var notifications = 0;
            void Changed(CultureInfo previous, CultureInfo current) => notifications++;
            try
            {
                Client.CfgMan.SetCVar(CVars.LocCultureName, "en-US");
                manager.CultureChanged += Changed;
                var english = loc.GetEntityData(LocalizedCrate.Id);
                var englishName = english.Name;
                var englishDescription = english.Desc;
                var prototype = Client.ResolveDependency<IPrototypeManager>().Index(LocalizedCrate);
                Assert.That(englishName, Is.EqualTo(prototype.SetName), "The child's declared name takes precedence over its parent's fallback.");
                Assert.That(englishDescription, Is.EqualTo(prototype.SetDesc));
                Assert.That(englishName, Is.Not.Empty.And.Not.EqualTo(LocalizedCrate.Id));
                Assert.That(englishDescription, Is.Not.Empty);
                var inheritedDescription = loc.GetEntityData(InheritedOre.Id).Desc;
                Assert.That(inheritedDescription, Is.Not.Empty);

                Client.CfgMan.SetCVar(CVars.LocCultureName, "EN-US");
                Assert.That(loc.GetEntityData(LocalizedCrate.Id), Is.SameAs(english));
                Assert.That(notifications, Is.Zero);

                Client.CfgMan.SetCVar(CVars.LocCultureName, "ru-RU");
                var russian = loc.GetEntityData(LocalizedCrate.Id);
                Assert.That(russian, Is.Not.SameAs(english));
                Assert.That(russian.Name, Is.Not.Empty.And.Not.EqualTo(englishName));
                Assert.That(russian.Desc, Is.Not.Empty.And.Not.EqualTo(englishDescription));
                // A Russian parent fallback is not the duck crate's own translation.
                var key = $"ent-{LocalizedCrate.Id}";
                Assert.That(loc.TryGetString(key, out var localizedName), Is.True);
                Assert.That(loc.TryGetString($"{key}.desc", out var localizedDescription), Is.True);
                Assert.That(russian.Name, Is.EqualTo(localizedName));
                Assert.That(russian.Desc, Is.EqualTo(localizedDescription));
                Assert.That(loc.GetEntityData(InheritedOre.Id).Desc,
                    Is.EqualTo(loc.GetString("ent-Coal.desc")).And.Not.EqualTo(inheritedDescription),
                    "Switching cultures must replace the inherited YAML description through nested Fluent references.");
                Assert.That(notifications, Is.EqualTo(1));
                Assert.That(CultureInfo.CurrentCulture, Is.EqualTo(CultureInfo.InvariantCulture),
                    "Switching UI language must not change the culture used for machine-readable numbers.");

                Client.CfgMan.SetCVar(CVars.LocCultureName, "en-US");
                var restored = loc.GetEntityData(LocalizedCrate.Id);
                Assert.That(restored, Is.Not.SameAs(russian));
                Assert.That(restored.Name, Is.EqualTo(englishName));
                Assert.That(restored.Desc, Is.EqualTo(englishDescription));
                Assert.That(notifications, Is.EqualTo(2));
            }
            finally
            {
                manager.CultureChanged -= Changed;
                Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
            }
        });
    }

    [Test]
    public async Task CryostorageRowsRefreshAcrossCultureChangesAndReattachment()
    {
        CryostorageEntryControl entry = null!;
        Button remove = null!;
        string? removedSlot = null;
        var originalCulture = Client.CfgMan.GetCVar(CVars.LocCultureName);
        try
        {
            await Client.WaitAssertion(() =>
            {
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                var loc = Client.ResolveDependency<ILocalizationManager>();
                entry = new CryostorageEntryControl(new CryostorageContainedPlayerData
                {
                    PlayerName = "Cryostorage culture test",
                    ItemSlots = [("undershirt", "Legacy shirt label", "Shirt")],
                    HeldItems = new() { ["right"] = "Tool" },
                });
                entry.SlotRemoveButtonPressed += slot => removedSlot = slot;
                ui.RootControl.AddChild(entry);
                var collapsible = entry.FindControl<Collapsible>("Collapsible");
                collapsible.BodyVisible = true;
                var items = entry.FindControl<BoxContainer>("ItemsContainer");
                var first = items.Children.First();

                Client.CfgMan.SetCVar(CVars.LocCultureName, OtherCulture().Name);
                Assert.That(items.Children.First(), Is.Not.SameAs(first), "An open row must refresh without new server data.");
                Assert.That(collapsible.BodyVisible, Is.True);
                var shirt = (CryostorageSlotControl) items.Children.First();
                Assert.That(shirt.FindControl<RichTextLabel>("SlotLabel").Text,
                    Is.EqualTo(loc.GetString("cryostorage-ui-label-slot-name", ("slot", loc.GetString("cryostorage-ui-slot-undershirt")))));
                Assert.That(shirt.Button.Text, Is.EqualTo(loc.GetString("cryostorage-ui-button-remove")));
                Assert.That(items.Children.Last().FindControl<RichTextLabel>("SlotLabel").Text,
                    Is.EqualTo(loc.GetString("cryostorage-ui-label-slot-name", ("slot", loc.GetString("cryostorage-ui-filler-hand")))));

                ui.RootControl.RemoveChild(entry);
                first = items.Children.First();
                Client.CfgMan.SetCVar(CVars.LocCultureName, OtherCulture().Name);
                Assert.That(items.Children.First(), Is.SameAs(first), "Detached rows must unsubscribe.");
                ui.RootControl.AddChild(entry);
                Assert.That(items.Children.First(), Is.Not.SameAs(first));
                remove = ((CryostorageSlotControl) items.Children.First()).Button;
                Assert.That(remove.Text, Is.EqualTo(loc.GetString("cryostorage-ui-button-remove")));
                Assert.That(collapsible.BodyVisible, Is.True);
                remove.Mode = BaseButton.ActionMode.Press;
            });
            await Client.DoGuiEvent(remove, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick, BoundKeyState.Down, default, default, default, default));
            await Client.DoGuiEvent(remove, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick, BoundKeyState.Up, default, default, default, default));
            await Client.WaitAssertion(() => Assert.That(removedSlot, Is.EqualTo("undershirt")));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                entry?.Parent?.RemoveChild(entry);
                Client.CfgMan.SetCVar(CVars.LocCultureName, originalCulture);
            });
        }
    }

    private CultureInfo OtherCulture()
    {
        var manager = Client.ResolveDependency<DynamicLocalizationManager>();
        var current = Client.ResolveDependency<ILocalizationManager>().DefaultCulture!;
        return manager.GetAvailableCultures().First(culture => !culture.Equals(current));
    }

    private static string? SelectedLabel(OptionDropDown dropDown)
        => dropDown.Button.Children.Single().Children.OfType<Label>().Single().Text;

    private static void AssertLocalized(OptionsMenu window, ILocalizationManager loc)
    {
        Assert.Multiple(() =>
        {
            Assert.That(window.Title, Is.EqualTo(loc.GetString("ui-options-title")));
            var tts = window.Tabs.Children.OfType<TTSOptionsTab>().Single();
            Assert.That(TabContainer.GetTabTitle(tts), Is.EqualTo(loc.GetString("ui-options-tab-tts")));
            Assert.That(tts.FindControl<OptionSlider>("SliderVolumeTTS").Title, Is.EqualTo(loc.GetString("ui-options-tts-volume")));
            Assert.That(tts.FindControl<Label>("RadioChannelsHeader").Text, Is.EqualTo(loc.GetString("ui-options-tts-radio-channels-header")));
            var animations = window.FindControl<AnimationsTab>("AnimationsTab");
            Assert.That(TabContainer.GetTabTitle(animations), Is.EqualTo(loc.GetString("ui-options-tab-animations")));
            Assert.That(animations.FindControl<OptionDropDown>("MotionProfile").Title, Is.EqualTo(loc.GetString("ui-motion-profile")));
            Assert.That(window.FindControl<MiscTab>("MiscTab").FindControl<OptionDropDown>("DropDownHudTheme").Title, Is.EqualTo(loc.GetString("ui-options-hud-theme")));
            Assert.That(window.FindControl<GraphicsTab>("GraphicsTab").FindControl<CheckBox>("VSyncCheckBox").Text, Is.EqualTo(loc.GetString("ui-options-vsync")));
            Assert.That(window.FindControl<GraphicsTab>("GraphicsTab").FindControl<OptionDropDown>("DropDownLightingShaderQuality").Title, Is.EqualTo(loc.GetString("arcane-ui-options-lighting-shader-quality")));
            var audio = window.FindControl<AudioTab>("AudioTab");
            Assert.That(audio.FindControl<OptionSlider>("SliderVolumeRadioBarks").Title, Is.EqualTo(loc.GetString("ui-options-radio-bark-volume")));
            Assert.That(audio.FindControl<OptionSlider>("SliderVolumeStationRadio").Title, Is.EqualTo(loc.GetString("ui-options-station-radio-volume")));
            var customize = window.Tabs.Children.OfType<CustomizationTab>().Single();
            Assert.That(customize.FindControl<OptionDropDown>("ThemeDropDown").Title, Is.EqualTo(loc.GetString("ui-options-arcane-theme")));
            Assert.That(window.FindControl<KeyRebindTab>("KeyRebindTab").FindControl<Button>("ResetAllButton").Text, Is.EqualTo(loc.GetString("ui-options-binds-reset-all")));
            Assert.That(window.FindControl<AudioTab>("AudioTab").FindControl<CheckBox>("HearSelfCheckBox").Text, Is.EqualTo(loc.GetString("ui-options-hear-self")));
            Assert.That(window.FindControl<AccessibilityTab>("AccessibilityTab").FindControl<CheckBox>("ReducedMotionCheckBox").ToolTip, Is.EqualTo(loc.GetString("ui-options-reduced-motion-tooltip")));
            Assert.That(window.FindControl<AdminOptionsTab>("AdminOptionsTab").FindControl<OptionDropDown>("DropDownOverlayAntagFormat").Title, Is.EqualTo(loc.GetString("ui-options-admin-overlay-antag-format")));
            Assert.That(window.FindControl<NetworkTab>("NetworkTab").FindControl<CheckBox>("NetPredictCheckbox").Text, Is.EqualTo(loc.GetString("ui-options-net-predict")));
            Assert.That(window.Tabs.Children.OfType<CustomizationTab>().Single().FindControl<OptionDropDown>("RunechatFontDropDown").Title, Is.EqualTo(loc.GetString("ui-options-runechat-font")));
        });
    }
}
