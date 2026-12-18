using Content.Client.CartridgeLoader;
using Content.Shared.CartridgeLoader;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.PDA;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Arcane.Common.PDA;
using Content.Client._Arcane.PDA;
using Content.Server.CartridgeLoader.Cartridges;
using Content.Shared.IdentityManagement;
using Content.Shared.MedicalScanner;
using Content.Trauma.Common.Medical.HealthAnalyzer;
// Arcane-End

namespace Content.Client.PDA
{
    [UsedImplicitly]
    public sealed partial class PdaBoundUserInterface : CartridgeLoaderBoundUserInterface // Trauma - made partial
    {
        private readonly PdaSystem _pdaSystem;

        [ViewVariables]
        private PdaMenu? _menu;

        // Arcane-Start
        private bool _creatingMenu;
        private bool _hasMedTek;
        private bool _ringsNotificationsConfirmed;

        private PdaClientUiStateComponent ClientUiState =>
            EntMan.EnsureComponent<PdaClientUiStateComponent>(Owner);
        // Arcane-End

        public PdaBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            _pdaSystem = EntMan.System<PdaSystem>();
        }

        protected override void Open()
        {
            base.Open();

            EnsureMenu(); // Arcane-Edit: reuse and re-theme menu on reopen
            SendMessage(new PdaRequestUpdateInterfaceMessage()); // Arcane
        }

        // Arcane-Start
        /// <summary>
        /// Re-applies border colors, bezel overlays, and interior CRT palette to the open PDA window.
        /// </summary>
        public void RefreshTheme()
        {
            if (_menu is null || _menu.Disposed)
                return;

            var borderColorComponent = GetBorderColorComponent();
            _menu.BorderColor = borderColorComponent?.BorderColor;
            _menu.AccentHColor = borderColorComponent?.AccentHColor;
            _menu.AccentVColor = borderColorComponent?.AccentVColor;
            _menu.AccentEdgeColor = borderColorComponent?.AccentEdgeColor;
            _menu.SetAccentOverlays(borderColorComponent?.AccentOverlays);

            var (palette, explicitText) = PdaInteriorTheme.ResolveTheme(borderColorComponent);
            _menu.ApplyInteriorTheme(palette, explicitText);
            _menu.RingsNotifications.Label.FontColorOverride = palette.Fg;
        }

        /// <summary>
        /// Updates any open window from the PDA entity's replicated orientation.
        /// </summary>
        public void RefreshDeviceOrientation()
        {
            if (_menu is { Disposed: false } && EntMan.TryGetComponent(Owner, out PdaComponent? pda))
                _menu.SetPdaOrientation(pda.Landscape);
        }

        private void EnsureMenu()
        {
            if (_menu is { Disposed: false })
            {
                RefreshTheme();
                ApplyPreferredView();
                return;
            }

            if (_creatingMenu)
                return;

            _creatingMenu = true;
            try
            {
                CreateMenu();
            }
            finally
            {
                _creatingMenu = false;
            }
        }

        private void ApplyPreferredView()
        {
            if (_menu is null || _menu.Disposed)
                return;

            if (ClientUiState.MedTekSessionActive)
            {
                ShowCachedMedTek();
                return;
            }

            _menu.RestoreView(ClientUiState.LastView);
        }

        private void ShowCachedMedTek()
        {
            if (_menu is not { Disposed: false, IsOnHealthScanView: false })
                return;

            var saved = ClientUiState.LastHealthScan ?? default;
            saved.ScanMode = false;
            _menu.ShowHealthScan(saved, ClientUiState.LastHealthScanName);
        }

        private void EndMedTekSession()
        {
            ClientUiState.MedTekSessionActive = false;
        }

        private void OnProgramItemPressed(EntityUid uid)
        {
            if (TryOpenMedTek(uid))
                return;

            EndMedTekSession();
            ActivateCartridge(uid);
        }

        private bool TryOpenMedTek(EntityUid uid)
        {
            if (!EntMan.HasComponent<MedTekCartridgeComponent>(uid)
                || !EntMan.TryGetComponent<CartridgeComponent>(uid, out var cartridge)
                || cartridge.InstallationStatus == InstallationStatus.Cartridge)
            {
                return false;
            }

            EnsureMenu();
            ClientUiState.MedTekSessionActive = true;
            ShowCachedMedTek();
            return true;
        }
        // Arcane-End

        private void CreateMenu()
        {
            _menu = this.CreateWindowCenteredLeft<PdaMenu>();
            // Arcane-Start
            _menu.Visible = false;

            _menu.OnRotateRequested += () => SendMessage(new PdaRotateMessage());
            _menu.OnViewChanged += view =>
            {
                if (view != PdaMenu.HealthScanViewIndex)
                    ClientUiState.LastView = view;
            };

            _menu.OnClose += () =>
            {
                if (_menu is { Disposed: false, IsOnHealthScanView: true })
                    ClientUiState.MedTekSessionActive = true;
            };

            _menu.HealthScanView.OnBodyPartSelected += (part, _) => SendMessage(new HealthAnalyzerPartMessage(part));
            // Arcane-End

            _menu.FlashLightToggleButton.OnToggled += _ =>
            {
                SendMessage(new PdaToggleFlashlightMessage());
            };

            _menu.EjectIdButton.OnPressed += _ =>
            {
                SendPredictedMessage(new ItemSlotButtonPressedEvent(PdaComponent.PdaIdSlotId));
            };

            _menu.EjectPenButton.OnPressed += _ =>
            {
                SendPredictedMessage(new ItemSlotButtonPressedEvent(PdaComponent.PdaPenSlotId));
            };

            _menu.EjectPaiButton.OnPressed += _ =>
            {
                SendPredictedMessage(new ItemSlotButtonPressedEvent(PdaComponent.PdaPaiSlotId));
            };

            _menu.ActivateMusicButton.OnPressed += _ =>
            {
                SendMessage(new PdaShowMusicMessage());
            };

            _menu.AccessRingtoneButton.OnPressed += _ =>
            {
                SendMessage(new PdaShowRingtoneMessage());
            };

            // Arcane-Start
            _menu.RingsNotifications.OnPressed += _ =>
            {
                var checkBox = _menu.RingsNotifications;
                var requested = checkBox.Pressed;
                // A message can be rejected by the generic PDA interaction check before Rings sees it.
                checkBox.Pressed = _ringsNotificationsConfirmed;
                SendMessage(new RingsSettingsMessage(requested));
            };
            // Arcane-End

            _menu.ShowUplinkButton.OnPressed += _ =>
            {
                SendMessage(new PdaShowUplinkMessage());
            };

            _menu.LockUplinkButton.OnPressed += _ =>
            {
                SendMessage(new PdaLockUplinkMessage());
            };

            SetupBui(); // Trauma

            _menu.OnProgramItemPressed += OnProgramItemPressed; // Arcane-Edit: intercept MedTek cartridge press
            _menu.OnInstallButtonPressed += InstallCartridge;
            _menu.OnUninstallButtonPressed += UninstallCartridge;
            // Arcane-Edit-Start
            _menu.ProgramCloseButton.OnPressed += _ =>
            {
                EndMedTekSession();
                DeactivateActiveCartridge();
            };

            _menu.OnLeftMedTekView += EndMedTekSession;

            RefreshTheme();
            RefreshDeviceOrientation();
            ApplyPreferredView();
            _menu.Visible = true;
            // Arcane-Edit-End
        }

        // Arcane-Start
        protected override void ReceiveMessage(BoundUserInterfaceMessage message)
        {
            base.ReceiveMessage(message);

            if (message is RingsSettingsMessage rings && _menu != null)
            {
                _menu.RingsNotifications.Visible = rings.Available;
                _menu.RingsNotifications.Disabled = !rings.NotificationsAllowed;
                _ringsNotificationsConfirmed = rings.Enabled && rings.NotificationsAllowed;
                _menu.RingsNotifications.Pressed = _ringsNotificationsConfirmed;
                _menu.RefreshRingsLocalization();
                return;
            }

            if (message is not HealthAnalyzerScannedUserMessage scanMessage)
                return;

            var state = scanMessage.State;
            var clientUiState = ClientUiState;
            if (state.ScanMode == false && state.Body is null)
            {
                if (clientUiState.LastHealthScan is { } last && last.TargetEntity == state.TargetEntity)
                {
                    state = last;
                    state.ScanMode = false;
                }
            }
            else
            {
                clientUiState.LastHealthScan = state;
                var target = EntMan.GetEntity(state.TargetEntity);
                clientUiState.LastHealthScanName = target is { } patient && EntMan.HasComponent<MetaDataComponent>(patient)
                    ? Identity.Name(patient, EntMan)
                    : null;
            }

            if (scanMessage.OpenUi)
            {
                ClientUiState.MedTekSessionActive = true;
                EnsureMenu();
                _menu?.ShowHealthScan(state, clientUiState.LastHealthScanName);
                return;
            }

            if (_menu is { Disposed: false, IsOnHealthScanView: true })
                _menu.UpdateHealthScanData(state, clientUiState.LastHealthScanName);
        }
        // Arcane-End

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            // Arcane-Edit-Start
            EnsureMenu();

            if (_menu == null)
            {
                _pdaSystem.Log.Error("PDA state received before menu was created.");
                return;
            }

            if (state is PdaUpdateState deviceState)
            {
                _menu.SetPdaOrientation(EntMan.TryGetComponent(Owner, out PdaComponent? pda)
                    ? pda.Landscape
                    : deviceState.Landscape);
            }

            base.UpdateState(state);

            _menu.ThemeProgramView();

            if (state is PdaUpdateState updateState)
                _menu.UpdateState(updateState);

            ApplyPreferredView();
            // Arcane-Edit-End
        }

        protected override void AttachCartridgeUI(Control cartridgeUIFragment, string? title)
        {
            _menu?.ProgramView.AddChild(cartridgeUIFragment);
            // Arcane-Start
            if (ClientUiState.MedTekSessionActive)
            {
                ShowCachedMedTek();
                return;
            }

            EndMedTekSession();
            // Arcane-End
            _menu?.ToProgramView(title ?? Loc.GetString("comp-pda-io-program-fallback-title"));
            _menu?.ThemeProgramView(); // Arcane
        }

        protected override void DetachCartridgeUI(Control cartridgeUIFragment)
        {
            if (_menu is null)
                return;

            _menu.ProgramView.RemoveChild(cartridgeUIFragment); // Arcane-Edit: remove before early return on MedTek
            // Arcane-Start
            if (ClientUiState.MedTekSessionActive)
                return;
            // Arcane-End

            _menu.ToHomeScreen();
            _menu.HideProgramHeader();
        }

        protected override void UpdateAvailablePrograms(List<(EntityUid, CartridgeComponent)> programs)
        {
            // Arcane-Start
            _hasMedTek = false;
            foreach (var (uid, _) in programs)
            {
                if (EntMan.HasComponent<MedTekCartridgeComponent>(uid))
                {
                    _hasMedTek = true;
                    break;
                }
            }

            if (!_hasMedTek && ClientUiState.MedTekSessionActive)
            {
                EndMedTekSession();
                if (_menu is { Disposed: false, IsOnHealthScanView: true })
                {
                    _menu.HideProgramHeader();
                    _menu.ToHomeScreen();
                }
            }
            // Arcane-End

            _menu?.UpdateAvailablePrograms(programs);
        }

        private PdaBorderColorComponent? GetBorderColorComponent()
        {
            return EntMan.GetComponentOrNull<PdaBorderColorComponent>(Owner);
        }
    }
}
