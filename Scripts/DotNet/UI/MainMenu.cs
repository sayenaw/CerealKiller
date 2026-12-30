using Godot;
using System.Collections.Generic;
using Gameplay.Multiplayer;
using Gameplay.Multiplayer.Steam;
using Gameplay.Teams;

namespace Gameplay.UI
{
    public partial class MainMenu : Control
    {
        // Cute, simple, cohesive cereal-box palette
        private static readonly Color BgCream = new(1.0f, 0.973f, 0.925f);
        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);

        private FontFile _goofyFont;
        private FontFile _bodyFont;

        private Button _kidStartBtn;
        private Button _guardStartBtn;
        private Button _skinABtn;
        private Button _skinBBtn;
        private Button _testArenaBtn;
        private Button _mainFactoryBtn;
        private Button _backupFactoryBtn;
        private Button _kidShowcaseBtn;
        private Button _guardShowcaseBtn;
        private PanelContainer _howToPanel;
        private PanelContainer _multiplayerPanel;
        private SettingsPanel _settingsPanel;

        private LineEdit _ipField;
        private LineEdit _portField;
        private CheckBox _dummiesCheck;
        private CheckBox _steamDummiesCheck;
        private CheckBox _upnpCheck;
        private Label _netStatusLabel;
        private Label _steamBadgeLabel;
        private LineEdit _lobbyIdField;
        private VBoxContainer _lobbyListBox;
        private Button _steamTabBtn;
        private Button _lanTabBtn;
        private VBoxContainer _steamTabContent;
        private VBoxContainer _lanTabContent;
        private bool _steamRefreshedOnce = false;

        public override void _Ready()
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;

            _goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            _bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            BuildUi();
            RefreshTeamButtons();
            RefreshSkinButtons();
            RefreshMapButtons();

            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.StatusChanged += OnNetworkStatusChanged;
                if (!string.IsNullOrEmpty(NetworkManager.Instance.LastStatus))
                {
                    _netStatusLabel.Text = NetworkManager.Instance.LastStatus;
                }
            }
            RefreshSteamBadge();
        }

        public override void _ExitTree()
        {
            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.StatusChanged -= OnNetworkStatusChanged;
            }
        }

        private void OnNetworkStatusChanged(string msg)
        {
            if (_netStatusLabel != null && IsInstanceValid(_netStatusLabel))
            {
                _netStatusLabel.Text = msg;
            }
        }

        private void BuildUi()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);

            var bg = new ColorRect { Color = BgCream };
            bg.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(bg);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(LayoutPreset.FullRect);
            margin.AddThemeConstantOverride("margin_left", 60);
            margin.AddThemeConstantOverride("margin_right", 52);
            margin.AddThemeConstantOverride("margin_top", 20);
            margin.AddThemeConstantOverride("margin_bottom", 20);
            AddChild(margin);

            var columns = new HBoxContainer();
            columns.AddThemeConstantOverride("separation", 40);
            margin.AddChild(columns);

            // Left column
            var leftCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Alignment = BoxContainer.AlignmentMode.Center
            };
            leftCol.AddThemeConstantOverride("separation", 7);
            columns.AddChild(leftCol);

            var tag = new Label
            {
                Text = "2v2 cereal-stealing chaos",
                Modulate = TextMocha
            };
            if (_bodyFont != null) tag.AddThemeFontOverride("font", _bodyFont);
            tag.AddThemeFontSizeOverride("font_size", 16);
            leftCol.AddChild(tag);

            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 4);
            leftCol.AddChild(titleRow);

            var titleA = new Label { Text = "Cereal", Modulate = TextCocoa };
            if (_goofyFont != null) titleA.AddThemeFontOverride("font", _goofyFont);
            titleA.AddThemeFontSizeOverride("font_size", 68);
            titleRow.AddChild(titleA);

            var titleB = new Label { Text = "Killer!", Modulate = AccentHoney };
            if (_goofyFont != null) titleB.AddThemeFontOverride("font", _goofyFont);
            titleB.AddThemeFontSizeOverride("font_size", 68);
            titleRow.AddChild(titleB);

            var subtitle = new Label
            {
                Text = "Sneak in for the last crunchy box, pass it to your pal, or stop those sneaky kids with cameras, locked doors, and big parries.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha,
                CustomMinimumSize = new Vector2(470f, 0f)
            };
            if (_bodyFont != null) subtitle.AddThemeFontOverride("font", _bodyFont);
            subtitle.AddThemeFontSizeOverride("font_size", 16);
            leftCol.AddChild(subtitle);

            var teamCaption = new Label
            {
                Text = "Pick your team",
                Modulate = TextCocoa
            };
            if (_bodyFont != null) teamCaption.AddThemeFontOverride("font", _bodyFont);
            teamCaption.AddThemeFontSizeOverride("font_size", 14);
            leftCol.AddChild(teamCaption);

            var teamRow = new HBoxContainer();
            teamRow.AddThemeConstantOverride("separation", 12);
            leftCol.AddChild(teamRow);

            _kidStartBtn = CreateButton("Kids", AccentHoney, Colors.White, new Vector2(180f, 46f), 22);
            _kidStartBtn.Pressed += () =>
            {
                GameSessionConfig.StartingTeam = TeamRole.Kid;
                RefreshTeamButtons();
            };
            teamRow.AddChild(_kidStartBtn);

            _guardStartBtn = CreateButton("Guards", AccentSky, Colors.White, new Vector2(180f, 46f), 22);
            _guardStartBtn.Pressed += () =>
            {
                GameSessionConfig.StartingTeam = TeamRole.Guard;
                RefreshTeamButtons();
            };
            teamRow.AddChild(_guardStartBtn);

            var skinCaption = new Label
            {
                Text = "Pick your character",
                Modulate = TextCocoa
            };
            if (_bodyFont != null) skinCaption.AddThemeFontOverride("font", _bodyFont);
            skinCaption.AddThemeFontSizeOverride("font_size", 14);
            leftCol.AddChild(skinCaption);

            var skinRow = new HBoxContainer();
            skinRow.AddThemeConstantOverride("separation", 12);
            leftCol.AddChild(skinRow);

            _skinABtn = CreateButton("Girl", SoftOat, TextCocoa, new Vector2(180f, 38f), 18);
            _skinABtn.Pressed += () =>
            {
                if (GameSessionConfig.StartingTeam == TeamRole.Kid) GameSessionConfig.PreferredKidVariant = 0;
                else GameSessionConfig.PreferredGuardVariant = 0;
                RefreshSkinButtons();
            };
            skinRow.AddChild(_skinABtn);

            _skinBBtn = CreateButton("Boy", SoftOat, TextCocoa, new Vector2(180f, 38f), 18);
            _skinBBtn.Pressed += () =>
            {
                if (GameSessionConfig.StartingTeam == TeamRole.Kid) GameSessionConfig.PreferredKidVariant = 1;
                else GameSessionConfig.PreferredGuardVariant = 1;
                RefreshSkinButtons();
            };
            skinRow.AddChild(_skinBBtn);

            var mapCaption = new Label
            {
                Text = "Pick your map",
                Modulate = TextCocoa
            };
            if (_bodyFont != null) mapCaption.AddThemeFontOverride("font", _bodyFont);
            mapCaption.AddThemeFontSizeOverride("font_size", 14);
            leftCol.AddChild(mapCaption);

            var mapRow = new HBoxContainer();
            mapRow.AddThemeConstantOverride("separation", 8);
            leftCol.AddChild(mapRow);

            _testArenaBtn = CreateButton("Test Arena", SoftOat, TextCocoa, new Vector2(120f, 36f), 16);
            _testArenaBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/MechanicsTestArena.tscn";
                RefreshMapButtons();
            };
            mapRow.AddChild(_testArenaBtn);

            _mainFactoryBtn = CreateButton("Main Factory", SoftOat, TextCocoa, new Vector2(128f, 36f), 16);
            _mainFactoryBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/MainFactoryLevel.tscn";
                RefreshMapButtons();
            };
            mapRow.AddChild(_mainFactoryBtn);

            _backupFactoryBtn = CreateButton("Factory (Backup)", SoftOat, TextCocoa, new Vector2(138f, 36f), 15);
            _backupFactoryBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/MainFactoryLevel_Enhanced.tscn";
                RefreshMapButtons();
            };
            mapRow.AddChild(_backupFactoryBtn);

            var showcaseRow = new HBoxContainer();
            showcaseRow.AddThemeConstantOverride("separation", 8);
            leftCol.AddChild(showcaseRow);

            _kidShowcaseBtn = CreateButton("Kid Animations", SoftOat, TextCocoa, new Vector2(197f, 34f), 15);
            _kidShowcaseBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/ShowcaseKidsArena.tscn";
                RefreshMapButtons();
            };
            showcaseRow.AddChild(_kidShowcaseBtn);

            _guardShowcaseBtn = CreateButton("Guard Animations", SoftOat, TextCocoa, new Vector2(197f, 34f), 15);
            _guardShowcaseBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/ShowcaseGuardsArena.tscn";
                RefreshMapButtons();
            };
            showcaseRow.AddChild(_guardShowcaseBtn);

            var btnStack = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(372f, 0f),
                SizeFlagsHorizontal = SizeFlags.ShrinkBegin
            };
            btnStack.AddThemeConstantOverride("separation", 8);
            leftCol.AddChild(btnStack);

            var playBtn = CreateButton("Play Solo", AccentHoney, Colors.White, new Vector2(0f, 42f), 21);
            playBtn.Pressed += () =>
            {
                if (NetworkManager.Instance != null) NetworkManager.Instance.StartSolo();
                else GetTree().ChangeSceneToFile(GameSessionConfig.SelectedLevelPath);
            };
            btnStack.AddChild(playBtn);

            var mpBtn = CreateButton("Co-op / Online Play", AccentSky, Colors.White, new Vector2(0f, 40f), 19);
            mpBtn.Pressed += () =>
            {
                bool show = !_multiplayerPanel.Visible;
                _multiplayerPanel.Visible = show;
                if (show)
                {
                    _howToPanel.Visible = false;
                    if (_settingsPanel != null) _settingsPanel.Visible = false;
                    RefreshSteamBadge();
                    if (!_steamRefreshedOnce && NetworkManager.Instance?.Steam?.IsAvailable == true)
                    {
                        _steamRefreshedOnce = true;
                        RefreshSteamLobbiesAsync();
                    }
                }
            };
            btnStack.AddChild(mpBtn);

            var howBtn = CreateButton("How To Play", SoftOat, TextCocoa, new Vector2(0f, 36f), 17);
            howBtn.Pressed += () =>
            {
                bool show = !_howToPanel.Visible;
                _howToPanel.Visible = show;
                if (show)
                {
                    _multiplayerPanel.Visible = false;
                    if (_settingsPanel != null) _settingsPanel.Visible = false;
                }
            };
            btnStack.AddChild(howBtn);

            var settingsBtn = CreateButton("Settings", SoftOat, TextCocoa, new Vector2(0f, 34f), 17);
            settingsBtn.Pressed += () =>
            {
                bool show = !_settingsPanel.Visible;
                if (show)
                {
                    _multiplayerPanel.Visible = false;
                    _howToPanel.Visible = false;
                    _settingsPanel.Open();
                }
                else
                {
                    _settingsPanel.Visible = false;
                }
            };
            btnStack.AddChild(settingsBtn);

            var quitBtn = CreateButton("Quit", SoftOat, TextMocha, new Vector2(0f, 34f), 16);
            quitBtn.Pressed += () => GetTree().Quit();
            btnStack.AddChild(quitBtn);

            // Right column (wider for crisp 4-part How To Play side-by-side layout)
            var rightCol = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(560f, 0f),
                Alignment = BoxContainer.AlignmentMode.Center
            };
            columns.AddChild(rightCol);

            _howToPanel = CreateHowToPanel();
            _howToPanel.Visible = false;
            rightCol.AddChild(_howToPanel);

            _multiplayerPanel = CreateMultiplayerPanel();
            _multiplayerPanel.Visible = false;
            rightCol.AddChild(_multiplayerPanel);

            _settingsPanel = new SettingsPanel { Visible = false };
            rightCol.AddChild(_settingsPanel);
        }

        private PanelContainer CreateHowToPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(500f, 520f),
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            panel.AddChild(scroll);

            var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            vbox.AddThemeConstantOverride("separation", 10);
            scroll.AddChild(vbox);

            var heading = new Label { Text = "How To Play", Modulate = AccentHoney };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 30);
            vbox.AddChild(heading);

            // PART 1: Story & Main Goal
            vbox.AddChild(CreateHelpSectionCard(
                "1. Story & Main Goal",
                AccentHoney,
                "In a world obsessed with one ridiculously delicious cereal, only the last boxes remain inside the factory. " +
                "Two sneaky Kids break in to steal the CerealKiller box and carry it to the green EXIT. " +
                "Two Factory Guards must stop them — eliminate all Kids, catch a thrown box mid-air, or hold a dropped box for 10 seconds to win!"));

            // PART 2: Shared Mechanics (Both Sides)
            vbox.AddChild(CreateHelpSectionCard(
                "2. Shared Mechanics (Both Teams)",
                TextCocoa,
                "• Move: WASD  |  Sprint: Shift (uses stamina, louder footsteps)  |  Jump: Space (keeps sprint momentum; stamina pauses mid-air).\n" +
                "• Melee: Tap LMB = Light Attack (quick, lower DPS)  |  Hold LMB = Heavy wind-up (aim & turn away to fake!).\n" +
                "• Parry: Press F for 360° block — stuns attackers! Short cooldown on success, long penalty on whiff.\n" +
                "• Cereal & Gestures: Hold RMB with box to throw/pass  |  Hold RMB empty-handed to point with your finger.\n" +
                "• Voice & Lights: Proximity voice chat fades with distance & walls. Lights stay dark for 2:00, then turn on!"));

            // PART 3: Unique Mechanics — Two Columns Side by Side!
            var part3Title = new Label { Text = "3. Unique Team Mechanics", Modulate = AccentSky };
            if (_goofyFont != null) part3Title.AddThemeFontOverride("font", _goofyFont);
            part3Title.AddThemeFontSizeOverride("font_size", 18);
            vbox.AddChild(part3Title);

            var split = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            split.AddThemeConstantOverride("separation", 10);
            vbox.AddChild(split);

            var guardCard = CreateHelpSectionCard(
                "GUARDS (Sibil & Abroo)",
                AccentSky,
                "• 140 HP, 145 Stamina, 15/45 dmg\n" +
                "• Unlimited respawns (cooldown grows longer as match progresses)\n" +
                "• Cannot crouch\n" +
                "• [T] Dual-cone flashlight\n" +
                "• [E] Security Terminal & Cameras ([Tab]/[1–6] switch, [A]/[D] pan)\n" +
                "• [Q] / [LMB] Close/Open doors (non-resetting timer)\n" +
                "• Mid-air catch = instant win; dropped box hold = 10s win");
            guardCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            split.AddChild(guardCard);

            var kidCard = CreateHelpSectionCard(
                "KIDS (Girl & Boy)",
                AccentHoney,
                "• 80 HP, 85 Stamina, 8/25 dmg\n" +
                "• Faster & smaller — 1 life (no respawn!)\n" +
                "• Can crouch (Ctrl/C) through low vents with near-silent steps\n" +
                "• Stronger dark-phase night vision\n" +
                "• Hide Spots (fade unseen in smoke or shadow alcoves)\n" +
                "• Cereal Transporters warp the box between rooms\n" +
                "• Boost on top of teammate & pass over Guards");
            kidCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            split.AddChild(kidCard);

            // PART 4: Tips & Strategy
            vbox.AddChild(CreateHelpSectionCard(
                "4. Tips & Strategy",
                new Color(0.22f, 0.56f, 0.34f),
                "• Fake a Heavy wind-up and turn away to bait the enemy into wasting their Parry!\n" +
                "• Follow the colored glowing ceiling pipes from Kid Spawn to find different routes to the EXIT.\n" +
                "• Guards: melee inside smoke vents and dark hiding alcoves to flush sneaky Kids out.\n" +
                "• Watch door lights: Red = locked, Yellow = opening soon, Blue = cooldown.\n" +
                "• Save stamina before chases and use pointing or proximity voice chat to call passes."));

            return panel;
        }

        private PanelContainer CreateHelpSectionCard(string title, Color titleColor, string text)
        {
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", CreateInsetStyle());

            var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            v.AddThemeConstantOverride("separation", 4);
            card.AddChild(v);

            var t = new Label { Text = title, Modulate = titleColor };
            if (_goofyFont != null) t.AddThemeFontOverride("font", _goofyFont);
            t.AddThemeFontSizeOverride("font_size", 17);
            v.AddChild(t);

            var b = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) b.AddThemeFontOverride("font", _bodyFont);
            b.AddThemeFontSizeOverride("font_size", 13);
            v.AddChild(b);

            return card;
        }

        private PanelContainer CreateMultiplayerPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 10);
            panel.AddChild(vbox);

            var heading = new Label { Text = "Co-op & Online", Modulate = AccentSky };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 30);
            vbox.AddChild(heading);

            // Tab switcher: Steam Online (default) | LAN / Direct IP
            var tabRow = new HBoxContainer();
            tabRow.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(tabRow);

            _steamTabBtn = CreateButton("Steam Online", AccentHoney, Colors.White, new Vector2(0f, 38f), 17);
            _steamTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _steamTabBtn.Pressed += () => SetMultiplayerTab(useSteam: true);
            tabRow.AddChild(_steamTabBtn);

            _lanTabBtn = CreateButton("LAN / Direct IP", SoftOat, TextCocoa, new Vector2(0f, 38f), 17);
            _lanTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _lanTabBtn.Pressed += () => SetMultiplayerTab(useSteam: false);
            tabRow.AddChild(_lanTabBtn);

            // --- Steam Online Tab ---
            _steamTabContent = new VBoxContainer();
            _steamTabContent.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(_steamTabContent);

            _steamBadgeLabel = new Label
            {
                Text = "Checking Steam status...",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _steamBadgeLabel.AddThemeFontOverride("font", _bodyFont);
            _steamBadgeLabel.AddThemeFontSizeOverride("font_size", 13);
            _steamTabContent.AddChild(_steamBadgeLabel);

            _steamDummiesCheck = new CheckBox
            {
                Text = "Include test dummies (Host)",
                ButtonPressed = true,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _steamDummiesCheck.AddThemeFontOverride("font", _bodyFont);
            _steamTabContent.AddChild(_steamDummiesCheck);

            var steamActionRow = new HBoxContainer();
            steamActionRow.AddThemeConstantOverride("separation", 8);
            _steamTabContent.AddChild(steamActionRow);

            var hostSteamBtn = CreateButton("Host Steam Lobby", AccentHoney, Colors.White, new Vector2(0f, 42f), 18);
            hostSteamBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hostSteamBtn.Pressed += () =>
            {
                _ = NetworkManager.Instance?.HostSteamGameAsync(_steamDummiesCheck.ButtonPressed, GameSessionConfig.StartingTeam);
            };
            steamActionRow.AddChild(hostSteamBtn);

            var refreshBtn = CreateButton("Refresh Lobbies", AccentSky, Colors.White, new Vector2(0f, 42f), 18);
            refreshBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            refreshBtn.Pressed += () => RefreshSteamLobbiesAsync();
            steamActionRow.AddChild(refreshBtn);

            var lobbyScroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(0f, 118f),
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            var scrollBg = new PanelContainer();
            scrollBg.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            scrollBg.AddChild(lobbyScroll);
            _steamTabContent.AddChild(scrollBg);

            _lobbyListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _lobbyListBox.AddThemeConstantOverride("separation", 6);
            lobbyScroll.AddChild(_lobbyListBox);
            PopulateLobbyListPlaceholder("Click Refresh Lobbies to find games.");

            var idJoinRow = new HBoxContainer();
            idJoinRow.AddThemeConstantOverride("separation", 8);
            _steamTabContent.AddChild(idJoinRow);

            _lobbyIdField = CreateLineEdit("", "Paste Steam Lobby ID...");
            _lobbyIdField.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            idJoinRow.AddChild(_lobbyIdField);

            var joinIdBtn = CreateButton("Join Lobby ID", AccentSky, Colors.White, new Vector2(132f, 36f), 16);
            joinIdBtn.Pressed += () =>
            {
                string raw = _lobbyIdField.Text?.Trim() ?? "";
                if (ulong.TryParse(raw, out ulong lobbyId) && lobbyId > 0)
                {
                    _ = NetworkManager.Instance?.JoinSteamLobbyAsync(lobbyId, GameSessionConfig.StartingTeam);
                }
                else
                {
                    OnNetworkStatusChanged("Enter a valid numeric Steam Lobby ID.");
                }
            };
            idJoinRow.AddChild(joinIdBtn);

            var steamTip = new Label
            {
                Text = "Zero port forwarding! Powered by Steam Relay (AppID 480 dev mode).",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) steamTip.AddThemeFontOverride("font", _bodyFont);
            steamTip.AddThemeFontSizeOverride("font_size", 12);
            _steamTabContent.AddChild(steamTip);

            // --- LAN / Direct IP Tab ---
            _lanTabContent = new VBoxContainer { Visible = false };
            _lanTabContent.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(_lanTabContent);

            var ipLabel = new Label { Text = "Host IP Address", Modulate = TextCocoa };
            if (_bodyFont != null) ipLabel.AddThemeFontOverride("font", _bodyFont);
            ipLabel.AddThemeFontSizeOverride("font_size", 13);
            _lanTabContent.AddChild(ipLabel);

            _ipField = CreateLineEdit("127.0.0.1", "127.0.0.1 or friend's IP");
            _lanTabContent.AddChild(_ipField);

            var portLabel = new Label { Text = "Port (UDP)", Modulate = TextCocoa };
            if (_bodyFont != null) portLabel.AddThemeFontOverride("font", _bodyFont);
            portLabel.AddThemeFontSizeOverride("font_size", 13);
            _lanTabContent.AddChild(portLabel);

            _portField = CreateLineEdit("7777", "7777");
            _lanTabContent.AddChild(_portField);

            _dummiesCheck = new CheckBox
            {
                Text = "Include test dummies (Host)",
                ButtonPressed = true,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _dummiesCheck.AddThemeFontOverride("font", _bodyFont);
            _lanTabContent.AddChild(_dummiesCheck);

            _upnpCheck = new CheckBox
            {
                Text = "Try UPnP port forward (Online)",
                ButtonPressed = false,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _upnpCheck.AddThemeFontOverride("font", _bodyFont);
            _lanTabContent.AddChild(_upnpCheck);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            _lanTabContent.AddChild(row);

            var hostBtn = CreateButton("Host Game", AccentHoney, Colors.White, new Vector2(184f, 44f), 20);
            hostBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hostBtn.Pressed += () =>
            {
                int port = ParsePort();
                NetworkManager.Instance?.HostGame(port, _upnpCheck.ButtonPressed, _dummiesCheck.ButtonPressed, GameSessionConfig.StartingTeam);
            };
            row.AddChild(hostBtn);

            var joinBtn = CreateButton("Join Game", AccentSky, Colors.White, new Vector2(184f, 44f), 20);
            joinBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            joinBtn.Pressed += () =>
            {
                int port = ParsePort();
                NetworkManager.Instance?.JoinGame(_ipField.Text, port, GameSessionConfig.StartingTeam);
            };
            row.AddChild(joinBtn);

            var localBtn = CreateButton("Open 2nd Local Window", SoftOat, TextCocoa, new Vector2(0f, 40f), 18);
            localBtn.Pressed += () =>
            {
                int port = ParsePort();
                TeamRole otherTeam = GameSessionConfig.StartingTeam == TeamRole.Kid ? TeamRole.Guard : TeamRole.Kid;
                NetworkManager.Instance?.LaunchSecondLocalInstance("127.0.0.1", port, otherTeam);
            };
            _lanTabContent.AddChild(localBtn);

            var tip = new Label
            {
                Text = "Same PC: Open 2nd Window (127.0.0.1)  ·  LAN: Host IP  ·  Online: Steam tab or Tailscale/ZeroTier/Playit.gg",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) tip.AddThemeFontOverride("font", _bodyFont);
            tip.AddThemeFontSizeOverride("font_size", 12);
            _lanTabContent.AddChild(tip);

            _netStatusLabel = new Label
            {
                Text = "Ready! Host a Steam lobby, or switch to LAN for 2 local windows.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _netStatusLabel.AddThemeFontOverride("font", _bodyFont);
            _netStatusLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(_netStatusLabel);

            SetMultiplayerTab(useSteam: true);
            return panel;
        }

        private void SetMultiplayerTab(bool useSteam)
        {
            if (_steamTabContent != null) _steamTabContent.Visible = useSteam;
            if (_lanTabContent != null) _lanTabContent.Visible = !useSteam;
            if (_steamTabBtn != null) ApplyButtonStyle(_steamTabBtn, useSteam ? AccentHoney : SoftOat, useSteam);
            if (_lanTabBtn != null) ApplyButtonStyle(_lanTabBtn, !useSteam ? AccentSky : SoftOat, !useSteam);
            if (_steamTabBtn != null) _steamTabBtn.AddThemeColorOverride("font_color", useSteam ? Colors.White : TextCocoa);
            if (_lanTabBtn != null) _lanTabBtn.AddThemeColorOverride("font_color", !useSteam ? Colors.White : TextCocoa);
            if (_steamTabBtn != null) _steamTabBtn.AddThemeColorOverride("font_hover_color", useSteam ? Colors.White : TextCocoa);
            if (_lanTabBtn != null) _lanTabBtn.AddThemeColorOverride("font_hover_color", !useSteam ? Colors.White : TextCocoa);
        }

        private void RefreshSteamBadge()
        {
            if (_steamBadgeLabel == null || !IsInstanceValid(_steamBadgeLabel)) return;
            var steam = NetworkManager.Instance?.Steam;
            if (steam != null && steam.IsAvailable)
            {
                _steamBadgeLabel.Text = $"Steam Online: {steam.LocalPlayerName} (AppID {steam.ActiveAppId})";
                _steamBadgeLabel.Modulate = new Color(0.18f, 0.52f, 0.25f);
            }
            else
            {
                _steamBadgeLabel.Text = "Steam Offline — open the Steam app for online lobbies (or use LAN tab).";
                _steamBadgeLabel.Modulate = new Color(0.68f, 0.34f, 0.16f);
            }
        }

        private async void RefreshSteamLobbiesAsync()
        {
            var steam = NetworkManager.Instance?.Steam;
            if (steam == null || !steam.IsAvailable)
            {
                RefreshSteamBadge();
                PopulateLobbyListPlaceholder("Open Steam desktop app to browse online lobbies.");
                return;
            }

            PopulateLobbyListPlaceholder("Searching Steam lobbies...");
            List<SteamLobbyInfo> lobbies = await steam.RefreshLobbiesAsync();
            if (!IsInstanceValid(_lobbyListBox)) return;

            ClearLobbyList();
            if (lobbies.Count == 0)
            {
                PopulateLobbyListPlaceholder("No open CerealKiller lobbies found. Host one!");
                return;
            }

            foreach (SteamLobbyInfo info in lobbies)
            {
                ulong id = info.LobbyId;
                var btn = CreateButton(
                    $"Join: {info.HostName} · {info.MapDisplayName} ({info.MemberCount}/{info.MaxMembers})",
                    SoftOat,
                    TextCocoa,
                    new Vector2(0f, 34f),
                    14);
                btn.Pressed += () =>
                {
                    _ = NetworkManager.Instance?.JoinSteamLobbyAsync(id, GameSessionConfig.StartingTeam);
                };
                _lobbyListBox.AddChild(btn);
            }
        }

        private void ClearLobbyList()
        {
            if (_lobbyListBox == null) return;
            foreach (Node child in _lobbyListBox.GetChildren())
            {
                child.QueueFree();
            }
        }

        private void PopulateLobbyListPlaceholder(string text)
        {
            ClearLobbyList();
            if (_lobbyListBox == null) return;
            var lbl = new Label
            {
                Text = text,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) lbl.AddThemeFontOverride("font", _bodyFont);
            lbl.AddThemeFontSizeOverride("font_size", 13);
            _lobbyListBox.AddChild(lbl);
        }

        private static StyleBoxFlat CreateInsetStyle()
        {
            return new StyleBoxFlat
            {
                BgColor = BgCream,
                BorderColor = BorderCaramel,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 8,
                ContentMarginBottom = 8
            };
        }

        private int ParsePort()
        {
            return int.TryParse(_portField.Text, out int p) && p > 0 && p <= 65535 ? p : 7777;
        }

        private LineEdit CreateLineEdit(string text, string placeholder)
        {
            var le = new LineEdit
            {
                Text = text,
                PlaceholderText = placeholder,
                CustomMinimumSize = new Vector2(0f, 36f)
            };
            if (_bodyFont != null) le.AddThemeFontOverride("font", _bodyFont);
            le.AddThemeColorOverride("font_color", TextCocoa);
            var style = new StyleBoxFlat
            {
                BgColor = BgCream,
                BorderColor = BorderCaramel,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 8,
                CornerRadiusBottomRight = 8,
                CornerRadiusTopLeft = 8,
                CornerRadiusTopRight = 8,
                ContentMarginLeft = 10,
                ContentMarginRight = 10
            };
            le.AddThemeStyleboxOverride("normal", style);
            return le;
        }

        private static StyleBoxFlat CreateCardStyle()
        {
            return new StyleBoxFlat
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
                ContentMarginLeft = 28,
                ContentMarginRight = 28,
                ContentMarginTop = 24,
                ContentMarginBottom = 24
            };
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

        private void RefreshTeamButtons()
        {
            ApplyButtonStyle(_kidStartBtn, AccentHoney, GameSessionConfig.StartingTeam == TeamRole.Kid);
            ApplyButtonStyle(_guardStartBtn, AccentSky, GameSessionConfig.StartingTeam == TeamRole.Guard);
            RefreshSkinButtons();
        }

        private void RefreshSkinButtons()
        {
            if (_skinABtn == null || _skinBBtn == null) return;
            bool isKid = GameSessionConfig.StartingTeam == TeamRole.Kid;
            _skinABtn.Text = isKid ? "Girl" : "Sibil";
            _skinBBtn.Text = isKid ? "Boy" : "Abroo";
            int v = isKid ? GameSessionConfig.PreferredKidVariant : GameSessionConfig.PreferredGuardVariant;
            Color accent = isKid ? AccentHoney : AccentSky;
            ApplyButtonStyle(_skinABtn, v == 0 ? accent : SoftOat, v == 0);
            ApplyButtonStyle(_skinBBtn, v == 1 ? accent : SoftOat, v == 1);
            _skinABtn.AddThemeColorOverride("font_color", v == 0 ? Colors.White : TextCocoa);
            _skinBBtn.AddThemeColorOverride("font_color", v == 1 ? Colors.White : TextCocoa);
        }

        private void RefreshMapButtons()
        {
            string p = GameSessionConfig.SelectedLevelPath ?? "";
            bool isBackup = p.Contains("MainFactoryLevel_Enhanced");
            bool isMain = !isBackup && p.Contains("MainFactoryLevel");
            bool isKidShow = p.Contains("ShowcaseKidsArena");
            bool isGuardShow = p.Contains("ShowcaseGuardsArena");
            ApplyButtonStyle(_testArenaBtn, SoftOat, !isMain && !isBackup && !isKidShow && !isGuardShow);
            ApplyButtonStyle(_mainFactoryBtn, SoftOat, isMain);
            if (_backupFactoryBtn != null) ApplyButtonStyle(_backupFactoryBtn, SoftOat, isBackup);
            if (_kidShowcaseBtn != null) ApplyButtonStyle(_kidShowcaseBtn, SoftOat, isKidShow);
            if (_guardShowcaseBtn != null) ApplyButtonStyle(_guardShowcaseBtn, SoftOat, isGuardShow);
        }
    }
}
