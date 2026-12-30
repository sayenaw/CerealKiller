using Godot;
using Gameplay.Characters;
using Gameplay.Environment;
using Gameplay.Match;
using Gameplay.Multiplayer;
using Gameplay.Teams;

namespace Gameplay.UI
{
    public partial class PauseMenu : CanvasLayer
    {
        public static bool IsOpen { get; private set; } = false;

        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);

        private Control _root;
        private PanelContainer _mainCard;
        private SettingsPanel _settingsPanel;
        private SteamInvitePopup _invitePopup;
        private Label _teamBadge;
        private HBoxContainer _teamRow;
        private Button _kidBtn;
        private Button _guardBtn;
        private Button _restartBtn;
        private Button _lightsBtn;
        private Button _returnLobbyBtn;
        private Button _menuBtn;
        private HBoxContainer _steamRow;
        private Button _copyLobbyBtn;
        private FontFile _goofyFont;
        private FontFile _bodyFont;

        public override void _Ready()
        {
            Layer = 20;
            IsOpen = false;
            _goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            _bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            BuildUi();
            _root.Visible = false;
        }

        public override void _ExitTree()
        {
            IsOpen = false;
        }

        private void BuildUi()
        {
            _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
            _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_root);

            var backdrop = new ColorRect
            {
                Color = new Color(0.18f, 0.13f, 0.09f, 0.55f),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(backdrop);

            var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(center);

            var panel = new PanelContainer { CustomMinimumSize = new Vector2(440f, 0f) };
            _mainCard = panel;
            var panelStyle = new StyleBoxFlat
            {
                BgColor = CardWhite,
                BorderColor = BorderCaramel,
                BorderWidthLeft = 3,
                BorderWidthRight = 3,
                BorderWidthTop = 3,
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                ContentMarginLeft = 30,
                ContentMarginRight = 30,
                ContentMarginTop = 24,
                ContentMarginBottom = 22
            };
            panel.AddThemeStyleboxOverride("panel", panelStyle);
            center.AddChild(panel);

            var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            vbox.AddThemeConstantOverride("separation", 10);
            panel.AddChild(vbox);

            var title = new Label
            {
                Text = "Paused!",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = TextCocoa
            };
            if (_goofyFont != null) title.AddThemeFontOverride("font", _goofyFont);
            title.AddThemeFontSizeOverride("font_size", 42);
            vbox.AddChild(title);

            _teamBadge = new Label
            {
                Text = "Team: Kid",
                HorizontalAlignment = HorizontalAlignment.Center
            };
            if (_bodyFont != null) _teamBadge.AddThemeFontOverride("font", _bodyFont);
            _teamBadge.AddThemeFontSizeOverride("font_size", 16);
            vbox.AddChild(_teamBadge);

            _teamRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            _teamRow.AddThemeConstantOverride("separation", 12);
            vbox.AddChild(_teamRow);

            _kidBtn = CreateButton("Join Kids", AccentHoney, Colors.White, new Vector2(180f, 44f), 20);
            _kidBtn.Pressed += () => SelectTeam(TeamRole.Kid);
            _teamRow.AddChild(_kidBtn);

            _guardBtn = CreateButton("Join Guards", AccentSky, Colors.White, new Vector2(180f, 44f), 20);
            _guardBtn.Pressed += () => SelectTeam(TeamRole.Guard);
            _teamRow.AddChild(_guardBtn);

            vbox.AddChild(new HSeparator());

            var resumeBtn = CreateButton("Resume", AccentHoney, Colors.White, new Vector2(0f, 44f), 21);
            resumeBtn.Pressed += CloseMenu;
            vbox.AddChild(resumeBtn);

            _restartBtn = CreateButton("Restart Round", SoftOat, TextCocoa, new Vector2(0f, 40f), 19);
            _restartBtn.Pressed += () =>
            {
                CloseMenu();
                MatchManager.Instance?.RequestRestartRound();
            };
            vbox.AddChild(_restartBtn);

            _lightsBtn = CreateButton("Toggle Lights", SoftOat, TextCocoa, new Vector2(0f, 40f), 19);
            _lightsBtn.Pressed += () =>
            {
                MatchManager.Instance?.RequestToggleLightingPhase();
                RefreshLabels();
            };
            vbox.AddChild(_lightsBtn);

            _returnLobbyBtn = CreateButton("Return to Lobby", AccentSky, Colors.White, new Vector2(0f, 40f), 19);
            _returnLobbyBtn.Visible = false;
            _returnLobbyBtn.Pressed += () =>
            {
                IsOpen = false;
                SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
                SpectatorCameraController.Instance?.StopSpectating(restorePlayerCamera: false);
                NetworkManager.Instance?.RequestReturnToLobby();
            };
            vbox.AddChild(_returnLobbyBtn);

            _steamRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, Visible = false };
            _steamRow.AddThemeConstantOverride("separation", 10);
            vbox.AddChild(_steamRow);

            var inviteBtn = CreateButton("Invite Steam Friend", AccentSky, Colors.White, new Vector2(180f, 40f), 16);
            inviteBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            inviteBtn.Pressed += () => _invitePopup?.Open();
            _steamRow.AddChild(inviteBtn);

            _copyLobbyBtn = CreateButton("Copy Lobby ID", SoftOat, TextCocoa, new Vector2(160f, 40f), 16);
            _copyLobbyBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _copyLobbyBtn.Pressed += () =>
            {
                ulong id = NetworkManager.Instance?.ActiveSteamLobbyId ?? 0UL;
                if (id == 0) return;
                DisplayServer.ClipboardSet(id.ToString());
                _copyLobbyBtn.Text = "Copied!";
                GetTree().CreateTimer(1.5).Timeout += () =>
                {
                    if (_copyLobbyBtn != null && IsInstanceValid(_copyLobbyBtn))
                    {
                        _copyLobbyBtn.Text = "Copy Lobby ID";
                    }
                };
            };
            _steamRow.AddChild(_copyLobbyBtn);

            _menuBtn = CreateButton("Main Menu", SoftOat, TextCocoa, new Vector2(0f, 40f), 18);
            _menuBtn.Pressed += () =>
            {
                IsOpen = false;
                SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
                SpectatorCameraController.Instance?.StopSpectating(restorePlayerCamera: false);
                NetworkManager.Instance?.Disconnect();
                Input.MouseMode = Input.MouseModeEnum.Visible;
                GetTree().ChangeSceneToFile(NetworkManager.StartMenuScenePath);
            };
            vbox.AddChild(_menuBtn);

            var settingsBtn = CreateButton("Settings", SoftOat, TextCocoa, new Vector2(0f, 40f), 18);
            settingsBtn.Pressed += () =>
            {
                _mainCard.Visible = false;
                _settingsPanel.Open();
            };
            vbox.AddChild(settingsBtn);

            var quitBtn = CreateButton("Quit", SoftOat, TextMocha, new Vector2(0f, 38f), 17);
            quitBtn.Pressed += () => GetTree().Quit();
            vbox.AddChild(quitBtn);

            var controls = new Label
            {
                Text = "WASD Move · Shift Sprint · Ctrl Crouch · Space Jump · T Flashlight · V PTT\nLMB Melee · F Parry · RMB Throw/Point · E Terminal/Chute · Q Door",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = TextMocha
            };
            if (_bodyFont != null) controls.AddThemeFontOverride("font", _bodyFont);
            controls.AddThemeFontSizeOverride("font_size", 11);
            vbox.AddChild(controls);

            _settingsPanel = new SettingsPanel { Visible = false };
            _settingsPanel.Closed += () => { if (_mainCard != null) _mainCard.Visible = true; };
            center.AddChild(_settingsPanel);

            _invitePopup = new SteamInvitePopup { Name = "SteamInvitePopup" };
            AddChild(_invitePopup);
        }

        private Button CreateButton(string text, Color bgColor, Color fgColor, Vector2 minSize, int fontSize)
        {
            var btn = new Button
            {
                Text = text,
                CustomMinimumSize = minSize
            };
            if (_goofyFont != null) btn.AddThemeFontOverride("font", _goofyFont);
            btn.AddThemeFontSizeOverride("font_size", fontSize);
            btn.AddThemeColorOverride("font_color", fgColor);
            btn.AddThemeColorOverride("font_hover_color", fgColor);
            btn.AddThemeColorOverride("font_pressed_color", fgColor);
            ApplyButtonStyle(btn, bgColor, selected: false);
            return btn;
        }

        private static void ApplyButtonStyle(Button btn, Color bgColor, bool selected)
        {
            var normal = new StyleBoxFlat
            {
                BgColor = bgColor,
                BorderColor = selected ? TextCocoa : bgColor.Darkened(0.12f),
                BorderWidthLeft = selected ? 3 : 0,
                BorderWidthRight = selected ? 3 : 0,
                BorderWidthTop = selected ? 3 : 0,
                BorderWidthBottom = selected ? 4 : 3,
                CornerRadiusBottomLeft = 14,
                CornerRadiusBottomRight = 14,
                CornerRadiusTopLeft = 14,
                CornerRadiusTopRight = 14
            };
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = bgColor.Lightened(0.08f);

            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", normal);
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo && keyEvent.Keycode == Key.Escape)
            {
                if (_invitePopup != null && _invitePopup.IsPopupOpen)
                {
                    _invitePopup.Close();
                    GetViewport().SetInputAsHandled();
                    return;
                }

                if (MatchManager.IsRoundOver || MatchManager.IsOpeningCutscene) return;

                if (IsOpen) CloseMenu();
                else OpenMenu();

                GetViewport().SetInputAsHandled();
            }
        }

        private void OpenMenu()
        {
            IsOpen = true;
            _root.Visible = true;
            if (_mainCard != null) _mainCard.Visible = true;
            if (_settingsPanel != null) _settingsPanel.Visible = false;
            Input.MouseMode = Input.MouseModeEnum.Visible;

            var player = GetLocalPlayer();
            if (player != null) player.IsLocked = true;

            RefreshLabels();
        }

        private void CloseMenu()
        {
            IsOpen = false;
            _root.Visible = false;

            var player = GetLocalPlayer();
            if (SecurityTerminal.IsAnyLocalFeedActive)
            {
                if (player != null) player.IsLocked = true;
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            else if (SpectatorCameraController.Instance != null && SpectatorCameraController.Instance.IsSpectating)
            {
                if (player != null) player.IsLocked = true;
                if (!MatchManager.IsInputFrozen) Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            else if (MatchManager.IsInputFrozen)
            {
                if (player != null) player.IsLocked = true;
            }
            else if (player != null && !player.IsDead)
            {
                player.IsLocked = false;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }

        private void SelectTeam(TeamRole role)
        {
            if (GameSessionConfig.IsLobbyMatch) return;
            var player = GetLocalPlayer();
            if (player != null)
            {
                player.RequestTeamSwitch(role);
            }
            else
            {
                GameSessionConfig.StartingTeam = role;
            }

            CloseMenu();
        }

        private void RefreshLabels()
        {
            var player = GetLocalPlayer();
            TeamRole currentTeam = player != null ? player.Team : GameSessionConfig.StartingTeam;
            TeamPreset cfg = TeamConfig.Get(currentTeam);
            bool isHost = NetworkManager.Instance == null || NetworkManager.Instance.IsHost;
            bool isLobbyMatch = GameSessionConfig.IsLobbyMatch;

            if (_teamBadge != null)
            {
                _teamBadge.Text = $"Team: {cfg.DisplayName}";
                _teamBadge.Modulate = cfg.BaseColor;
            }

            // Lock down sandbox team switching & dev toggles during real BO5 lobby matches
            if (_teamRow != null) _teamRow.Visible = !isLobbyMatch;
            if (_restartBtn != null)
            {
                _restartBtn.Visible = !isLobbyMatch;
                _restartBtn.Disabled = !isHost;
            }
            if (_lightsBtn != null)
            {
                _lightsBtn.Visible = !isLobbyMatch;
                _lightsBtn.Disabled = !isHost;
                _lightsBtn.Text = MatchManager.IsDarkPhase ? "Toggle Lights (Dark)" : "Toggle Lights (On)";
            }
            if (_returnLobbyBtn != null)
            {
                _returnLobbyBtn.Visible = isLobbyMatch && isHost;
            }
            if (_menuBtn != null)
            {
                _menuBtn.Text = isLobbyMatch ? "Leave Match" : "Main Menu";
            }

            ApplyButtonStyle(_kidBtn, AccentHoney, currentTeam == TeamRole.Kid);
            ApplyButtonStyle(_guardBtn, AccentSky, currentTeam == TeamRole.Guard);

            if (_steamRow != null)
            {
                bool showSteam = NetworkManager.Instance != null
                    && NetworkManager.Instance.IsSteamSession
                    && NetworkManager.Instance.ActiveSteamLobbyId != 0;
                _steamRow.Visible = showSteam;
            }
        }

        private PlayerCharacter GetLocalPlayer()
        {
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc) && pc.IsMultiplayerAuthority())
                {
                    return pc;
                }
            }
            return null;
        }
    }
}
