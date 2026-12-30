using Godot;
using System.Collections.Generic;
using Gameplay.Multiplayer;
using Gameplay.Multiplayer.Steam;
using Gameplay.Teams;

namespace Gameplay.UI
{
    public partial class StartMenu : Control
    {
        // Cute, cohesive CerealKiller palette matching the legacy menu
        private static readonly Color BgCream = new(1.0f, 0.973f, 0.925f);
        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color AccentBerry = new(0.89f, 0.30f, 0.52f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);

        private FontFile _goofyFont;
        private FontFile _bodyFont;

        private LineEdit _nicknameField;
        private PanelContainer _lobbyEntryPanel;
        private PanelContainer _howToPanel;
        private PanelContainer _creditsPanel;
        private SettingsPanel _settingsPanel;

        private Button _steamTabBtn;
        private Button _lanTabBtn;
        private VBoxContainer _steamTabContent;
        private VBoxContainer _lanTabContent;
        private Label _steamBadgeLabel;
        private LineEdit _lobbyIdField;
        private VBoxContainer _lobbyListBox;
        private LineEdit _ipField;
        private LineEdit _portField;
        private CheckBox _upnpCheck;
        private Label _netStatusLabel;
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

            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.StatusChanged += OnNetworkStatusChanged;
                if (!string.IsNullOrEmpty(NetworkManager.Instance.LastStatus))
                {
                    _netStatusLabel.Text = NetworkManager.Instance.LastStatus;
                }
            }

            bool steamUp = NetworkManager.Instance?.Steam?.IsAvailable == true;
            RefreshSteamBadge();
            SetLobbyTab(useSteam: steamUp);
            if (steamUp && !_steamRefreshedOnce)
            {
                _steamRefreshedOnce = true;
                RefreshSteamLobbiesAsync();
            }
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

        private string GetNickname()
        {
            string raw = _nicknameField?.Text?.Trim() ?? "";
            if (!string.IsNullOrEmpty(raw))
            {
                GameSessionConfig.LocalPlayerNickname = raw;
                return raw;
            }
            string steamName = NetworkManager.Instance?.Steam?.IsAvailable == true
                ? NetworkManager.Instance.Steam.LocalPlayerName
                : "Player";
            return GameSessionConfig.GetSafeNickname(steamName);
        }

        private void BuildUi()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);

            var bg = new ColorRect { Color = BgCream };
            bg.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(bg);

            // Playful drifting cereal loops, glossy M&Ms, rainbow sprinkles & marshmallows
            var candyBackdrop = new CerealCandyBackdrop();
            candyBackdrop.SetAnchorsPreset(LayoutPreset.FullRect);
            candyBackdrop.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(candyBackdrop);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(LayoutPreset.FullRect);
            margin.AddThemeConstantOverride("margin_left", 60);
            margin.AddThemeConstantOverride("margin_right", 52);
            margin.AddThemeConstantOverride("margin_top", 28);
            margin.AddThemeConstantOverride("margin_bottom", 28);
            AddChild(margin);

            var columns = new HBoxContainer();
            columns.AddThemeConstantOverride("separation", 40);
            margin.AddChild(columns);

            // --- Left Column: Branding + Name + Core Menu Actions (NO team/char/map picker!) ---
            var leftCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = 0.92f,
                Alignment = BoxContainer.AlignmentMode.Center
            };
            leftCol.AddThemeConstantOverride("separation", 12);
            columns.AddChild(leftCol);

            var tag = new Label
            {
                Text = "2–4 player factory heist  ·  First to 3 wins!",
                Modulate = AccentBerry
            };
            if (_bodyFont != null) tag.AddThemeFontOverride("font", _bodyFont);
            tag.AddThemeFontSizeOverride("font_size", 16);
            leftCol.AddChild(tag);

            var titleRow = new HBoxContainer();
            titleRow.AddThemeConstantOverride("separation", 4);
            leftCol.AddChild(titleRow);

            var titleA = new Label { Text = "Cereal", Modulate = TextCocoa };
            if (_goofyFont != null) titleA.AddThemeFontOverride("font", _goofyFont);
            titleA.AddThemeFontSizeOverride("font_size", 74);
            titleRow.AddChild(titleA);

            var titleB = new Label { Text = "Killer!", Modulate = AccentHoney };
            if (_goofyFont != null) titleB.AddThemeFontOverride("font", _goofyFont);
            titleB.AddThemeFontSizeOverride("font_size", 74);
            titleRow.AddChild(titleB);

            var subtitle = new Label
            {
                Text = "Create or join a lobby with friends! Pick your skins inside the lobby — teams are assigned randomly and swap every 2 rounds.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha,
                CustomMinimumSize = new Vector2(460f, 0f)
            };
            if (_bodyFont != null) subtitle.AddThemeFontOverride("font", _bodyFont);
            subtitle.AddThemeFontSizeOverride("font_size", 16);
            leftCol.AddChild(subtitle);

            var nameBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            nameBox.AddThemeConstantOverride("separation", 4);
            leftCol.AddChild(nameBox);

            var nameLbl = new Label { Text = "Your Display Name", Modulate = TextCocoa };
            if (_bodyFont != null) nameLbl.AddThemeFontOverride("font", _bodyFont);
            nameLbl.AddThemeFontSizeOverride("font_size", 14);
            nameBox.AddChild(nameLbl);

            string initialName = NetworkManager.Instance?.GetLocalDisplayName() ?? "Player";
            _nicknameField = CreateLineEdit(initialName, "Enter your nickname...");
            _nicknameField.MaxLength = 20;
            _nicknameField.TextChanged += (txt) => GameSessionConfig.LocalPlayerNickname = txt.Trim();
            nameBox.AddChild(_nicknameField);

            var btnStack = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            btnStack.AddThemeConstantOverride("separation", 10);
            leftCol.AddChild(btnStack);

            var playLobbyBtn = CreateButton("Play Online / Lobby", AccentHoney, Colors.White, new Vector2(0f, 48f), 22);
            playLobbyBtn.Pressed += () =>
            {
                _lobbyEntryPanel.Visible = true;
                _howToPanel.Visible = false;
                _creditsPanel.Visible = false;
                _settingsPanel.Visible = false;
                RefreshSteamBadge();
                if (!_steamRefreshedOnce && NetworkManager.Instance?.Steam?.IsAvailable == true)
                {
                    _steamRefreshedOnce = true;
                    RefreshSteamLobbiesAsync();
                }
            };
            btnStack.AddChild(playLobbyBtn);

            var howBtn = CreateButton("How To Play", SoftOat, TextCocoa, new Vector2(0f, 40f), 18);
            howBtn.Pressed += () =>
            {
                bool show = !_howToPanel.Visible;
                _howToPanel.Visible = show;
                _lobbyEntryPanel.Visible = !show;
                if (show)
                {
                    _creditsPanel.Visible = false;
                    _settingsPanel.Visible = false;
                }
            };
            btnStack.AddChild(howBtn);

            var creditsBtn = CreateButton("Credits", SoftOat, AccentBerry, new Vector2(0f, 38f), 18);
            creditsBtn.Pressed += () =>
            {
                bool show = !_creditsPanel.Visible;
                _creditsPanel.Visible = show;
                _lobbyEntryPanel.Visible = !show;
                if (show)
                {
                    _howToPanel.Visible = false;
                    _settingsPanel.Visible = false;
                }
            };
            btnStack.AddChild(creditsBtn);

            var settingsBtn = CreateButton("Settings", SoftOat, TextCocoa, new Vector2(0f, 38f), 18);
            settingsBtn.Pressed += () =>
            {
                bool show = !_settingsPanel.Visible;
                if (show)
                {
                    _lobbyEntryPanel.Visible = false;
                    _howToPanel.Visible = false;
                    _creditsPanel.Visible = false;
                    _settingsPanel.Open();
                }
                else
                {
                    _settingsPanel.Visible = false;
                    _lobbyEntryPanel.Visible = true;
                }
            };
            btnStack.AddChild(settingsBtn);

            var soloBtn = CreateButton("Solo Practice", SoftOat, AccentSky, new Vector2(0f, 38f), 17);
            soloBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = NetworkManager.DefaultLobbyMapPath;
                GameSessionConfig.IsLobbyMatch = false;
                if (NetworkManager.Instance != null) NetworkManager.Instance.StartSolo();
                else GetTree().ChangeSceneToFile(NetworkManager.DefaultLobbyMapPath);
            };
            btnStack.AddChild(soloBtn);

            var introBtn = CreateButton("Watch Intro", SoftOat, TextCocoa, new Vector2(0f, 36f), 16);
            introBtn.Pressed += () =>
            {
                NetworkManager.Instance?.Disconnect();
                GetTree().ChangeSceneToFile("res://Scenes/IntroCutscene.tscn");
            };
            btnStack.AddChild(introBtn);

            var quitBtn = CreateButton("Quit", SoftOat, TextMocha, new Vector2(0f, 36f), 16);
            quitBtn.Pressed += () => GetTree().Quit();
            btnStack.AddChild(quitBtn);

            // --- Right Column: Create / Join Lobby Card (responsive flex!) ---
            var rightCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = 1.08f,
                CustomMinimumSize = new Vector2(520f, 0f),
                Alignment = BoxContainer.AlignmentMode.Center
            };
            columns.AddChild(rightCol);

            _lobbyEntryPanel = CreateLobbyEntryPanel();
            rightCol.AddChild(_lobbyEntryPanel);

            _howToPanel = CreateHowToPanel();
            _howToPanel.Visible = false;
            rightCol.AddChild(_howToPanel);

            _creditsPanel = CreateCreditsPanel();
            _creditsPanel.Visible = false;
            rightCol.AddChild(_creditsPanel);

            _settingsPanel = new SettingsPanel { Visible = false };
            _settingsPanel.Closed += () =>
            {
                if (_lobbyEntryPanel != null && !_howToPanel.Visible && !_creditsPanel.Visible)
                {
                    _lobbyEntryPanel.Visible = true;
                }
            };
            rightCol.AddChild(_settingsPanel);
        }

        private PanelContainer CreateLobbyEntryPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 10);
            panel.AddChild(vbox);

            var heading = new Label { Text = "Create or Join a Lobby", Modulate = AccentSky };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 32);
            vbox.AddChild(heading);

            var desc = new Label
            {
                Text = "Gather 2 to 4 players in the lobby to pick characters & map before starting the First-to-3 match!",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) desc.AddThemeFontOverride("font", _bodyFont);
            desc.AddThemeFontSizeOverride("font_size", 14);
            vbox.AddChild(desc);

            var tabRow = new HBoxContainer();
            tabRow.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(tabRow);

            _steamTabBtn = CreateButton("Steam Online", AccentHoney, Colors.White, new Vector2(0f, 38f), 17);
            _steamTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _steamTabBtn.Pressed += () => SetLobbyTab(useSteam: true);
            tabRow.AddChild(_steamTabBtn);

            _lanTabBtn = CreateButton("LAN / Direct IP", SoftOat, TextCocoa, new Vector2(0f, 38f), 17);
            _lanTabBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _lanTabBtn.Pressed += () => SetLobbyTab(useSteam: false);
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

            var steamActionRow = new HBoxContainer();
            steamActionRow.AddThemeConstantOverride("separation", 8);
            _steamTabContent.AddChild(steamActionRow);

            var createSteamBtn = CreateButton("Create Steam Lobby", AccentHoney, Colors.White, new Vector2(0f, 44f), 19);
            createSteamBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            createSteamBtn.Pressed += () =>
            {
                _ = NetworkManager.Instance?.HostLobbySteamAsync(GetNickname());
            };
            steamActionRow.AddChild(createSteamBtn);

            var refreshBtn = CreateButton("Refresh Lobbies", AccentSky, Colors.White, new Vector2(0f, 44f), 18);
            refreshBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            refreshBtn.Pressed += () => RefreshSteamLobbiesAsync();
            steamActionRow.AddChild(refreshBtn);

            var scrollBg = new PanelContainer();
            scrollBg.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            _steamTabContent.AddChild(scrollBg);

            var lobbyScroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(0f, 128f),
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            scrollBg.AddChild(lobbyScroll);

            _lobbyListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _lobbyListBox.AddThemeConstantOverride("separation", 6);
            lobbyScroll.AddChild(_lobbyListBox);
            PopulateLobbyListPlaceholder("Click Refresh Lobbies to browse friends' games.");

            var idJoinRow = new HBoxContainer();
            idJoinRow.AddThemeConstantOverride("separation", 8);
            _steamTabContent.AddChild(idJoinRow);

            _lobbyIdField = CreateLineEdit("", "Paste Steam Lobby ID...");
            _lobbyIdField.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            idJoinRow.AddChild(_lobbyIdField);

            var joinIdBtn = CreateButton("Join by ID", AccentSky, Colors.White, new Vector2(126f, 38f), 16);
            joinIdBtn.Pressed += () =>
            {
                string raw = _lobbyIdField.Text?.Trim() ?? "";
                if (ulong.TryParse(raw, out ulong lobbyId) && lobbyId > 0)
                {
                    _ = NetworkManager.Instance?.JoinLobbySteamAsync(lobbyId, GetNickname());
                }
                else
                {
                    OnNetworkStatusChanged("Enter a valid numeric Steam Lobby ID.");
                }
            };
            idJoinRow.AddChild(joinIdBtn);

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

            var hostBtn = CreateButton("Create LAN Lobby", AccentHoney, Colors.White, new Vector2(190f, 46f), 20);
            hostBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hostBtn.Pressed += () =>
            {
                NetworkManager.Instance?.HostLobbyLan(ParsePort(), _upnpCheck.ButtonPressed, GetNickname());
            };
            row.AddChild(hostBtn);

            var joinBtn = CreateButton("Join LAN Lobby", AccentSky, Colors.White, new Vector2(190f, 46f), 20);
            joinBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            joinBtn.Pressed += () =>
            {
                NetworkManager.Instance?.JoinLobbyLan(_ipField.Text, ParsePort(), GetNickname());
            };
            row.AddChild(joinBtn);

            var tip = new Label
            {
                Text = "Tip: Inside the LAN Lobby, click 'Open 2nd Local Window' to test with two windows on one PC!",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) tip.AddThemeFontOverride("font", _bodyFont);
            tip.AddThemeFontSizeOverride("font_size", 12);
            _lanTabContent.AddChild(tip);

            _netStatusLabel = new Label
            {
                Text = "Ready! Create a lobby or join a friend.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _netStatusLabel.AddThemeFontOverride("font", _bodyFont);
            _netStatusLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(_netStatusLabel);

            return panel;
        }

        private PanelContainer CreateHowToPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(490f, 500f),
                SizeFlagsVertical = SizeFlags.ExpandFill,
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

            vbox.AddChild(CreateHelpSectionCard(
                "1. Story & Match Rules (First to 3!)",
                AccentHoney,
                "2–4 players join a lobby, pick their unique Kid & Guard skins, and get randomly assigned into teams! " +
                "Each round starts with a 5-second goal countdown. After every 2 rounds, teams SWAP sides. First squad to win 3 rounds wins the match!"));

            vbox.AddChild(CreateHelpSectionCard(
                "2. Shared Controls",
                TextCocoa,
                "• Move: WASD  |  Sprint: Shift  |  Jump: Space (keeps momentum; stamina pauses in air)\n" +
                "• Melee: Tap LMB = Light Attack  |  Hold LMB = Heavy wind-up (turn away to fake!)\n" +
                "• Parry: F for 360° block — stuns attackers!\n" +
                "• Cereal / Point: Hold RMB with box to throw/pass  |  Empty-handed RMB to point\n" +
                "• Voice & Lights: Proximity mic fades with distance/walls. Factory lights turn on at 3:00!"));

            var split = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            split.AddThemeConstantOverride("separation", 10);
            vbox.AddChild(split);

            var guardCard = CreateHelpSectionCard(
                "GUARDS (Sibil & Abroo)",
                AccentSky,
                "• 140 HP, 145 Stamina, 15/45 dmg\n" +
                "• 30s respawn — watch cameras & close doors on the CRT map while dead!\n" +
                "• [T] Dual-cone flashlight\n" +
                "• [E] Security Terminal ([Tab]/[1-9] cam, [A]/[D] pan, [Q] door)\n" +
                "• Mid-air catch = instant win; dropped box hold = 10s win");
            guardCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            split.AddChild(guardCard);

            var kidCard = CreateHelpSectionCard(
                "KIDS (Girl & Boy)",
                AccentHoney,
                "• 80 HP, 85 Stamina, 8/25 dmg\n" +
                "• Faster & smaller — 1 life per round!\n" +
                "• Dead Kids spectate living teammate ([Space] toggles 3P / 1P!)\n" +
                "• [Ctrl] Crouch through vents, near-silent steps\n" +
                "• Stronger dark-phase vision, smoke Hide Spots & Transporters");
            kidCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            split.AddChild(kidCard);

            vbox.AddChild(CreateHelpSectionCard(
                "4. Tips & Strategy",
                new Color(0.22f, 0.56f, 0.34f),
                "• Fake Heavy attacks to bait out parries.\n" +
                "• Follow the dim colored ceiling pipes from Kid Spawn toward different EXIT routes.\n" +
                "• Dead Guards win rounds by locking doors ahead of fleeing Kids on the retro CRT floorplan map!"));

            return panel;
        }

        private PanelContainer CreateCreditsPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(490f, 500f),
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            panel.AddChild(scroll);

            var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            vbox.AddThemeConstantOverride("separation", 10);
            scroll.AddChild(vbox);

            var heading = new Label { Text = "Credits", Modulate = AccentBerry };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 32);
            vbox.AddChild(heading);

            vbox.AddChild(CreateHelpSectionCard(
                "Dynamo Team",
                AccentHoney,
                "• Ali — Game Design and Programming\n" +
                "• Sayena Barahmand — Level Design and Environment\n" +
                "• Alireza Dorost kar — Artist\n\n" +
                "With the help of Gemini"));

            vbox.AddChild(CreateHelpSectionCard(
                "Custom Characters & Engine",
                AccentSky,
                "• Girl, Boy, Sibil & Abroo character models & animations — Alireza Dorost kar (Dynamo Team)\n" +
                "• Godot Engine 4.7 (.NET 10 / C#) — MIT License\n" +
                "• Facepunch.Steamworks — MIT License\n" +
                "• Fonts: Chewy & Fredoka — Google Fonts (SIL OFL / Apache 2.0)"));

            vbox.AddChild(CreateHelpSectionCard(
                "3D Models & Textures (Final Build Only)",
                TextCocoa,
                "• Grain Sparkles Cereal Box — 'Cereal Box Game Prop' by KRISH202 (@krishnoghosh230), Sketchfab (CC BY 4.0)\n" +
                "• Grab3D Cozy Factory, Cozy Industrial & Cozy Office kits — CC0 1.0\n" +
                "• KayKit Furniture, Restaurant & Prototype Bits — CC0 1.0\n" +
                "• Kenney Conveyor Kit & Poly.pizza Building Kit — CC0 1.0\n" +
                "• Mint.gg Cafe Bistro Table & Tall Wooden Side Table\n" +
                "• Poly Haven (7 props: security camera, laptop, TV, fire alarm, extinguisher, wet floor sign, rubber duck) & 2 factory PBR sets — CC0 1.0\n" +
                "• ambientCG colorful PBR materials (PaintedPlaster017, Plastic013A/015A/017A, Sign031A, Tiles132A/139) — CC0 1.0"));

            vbox.AddChild(CreateHelpSectionCard(
                "Music, Ambient & SFX (OpenGameArt)",
                new Color(0.22f, 0.56f, 0.34f),
                "• Reveal Music: 'Fantasy Choir 1' by César da Rocha (cesisco) — CC0 1.0\n" +
                "• Footsteps (walk/run/crouch/jump/land): 'Footsteps (Leather, Cloth, Armor)' — CC0 1.0\n" +
                "• Stair Footsteps: 'Footsteps on Different Surfaces' — CC BY 3.0\n" +
                "• Ambient: 'Generator (loop)', 'Steamboat Engine Sound' (CC0 1.0) & '12 Ambient Machine Sounds' (CC BY)\n" +
                "• SFX: '100 CC0 SFX', '50 CC0 Sci-Fi SFX', 'Kenney 50 RPG SFX', 'Steam Release Sounds', 'Swishes Sound Pack', '10 Impact/Shield Blocks', 'Bell Dings/Chimes' (CC0 1.0) & 'Punch, Slap, n' Kick' by CGEffex (CC BY 3.0)"));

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

        private void SetLobbyTab(bool useSteam)
        {
            if (_steamTabContent != null) _steamTabContent.Visible = useSteam;
            if (_lanTabContent != null) _lanTabContent.Visible = !useSteam;
            if (_steamTabBtn != null)
            {
                ApplyButtonStyle(_steamTabBtn, useSteam ? AccentHoney : SoftOat, useSteam);
                _steamTabBtn.AddThemeColorOverride("font_color", useSteam ? Colors.White : TextCocoa);
                _steamTabBtn.AddThemeColorOverride("font_hover_color", useSteam ? Colors.White : TextCocoa);
            }
            if (_lanTabBtn != null)
            {
                ApplyButtonStyle(_lanTabBtn, !useSteam ? AccentSky : SoftOat, !useSteam);
                _lanTabBtn.AddThemeColorOverride("font_color", !useSteam ? Colors.White : TextCocoa);
                _lanTabBtn.AddThemeColorOverride("font_hover_color", !useSteam ? Colors.White : TextCocoa);
            }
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
                _steamBadgeLabel.Text = "Steam Offline — open Steam for online lobbies, or use the LAN / Direct IP tab.";
                _steamBadgeLabel.Modulate = new Color(0.68f, 0.34f, 0.16f);
            }
        }

        private async void RefreshSteamLobbiesAsync()
        {
            var steam = NetworkManager.Instance?.Steam;
            if (steam == null || !steam.IsAvailable)
            {
                RefreshSteamBadge();
                PopulateLobbyListPlaceholder("Open the Steam desktop app to browse online lobbies.");
                return;
            }

            PopulateLobbyListPlaceholder("Searching Steam lobbies...");
            List<SteamLobbyInfo> lobbies = await steam.RefreshLobbiesAsync();
            if (!IsInstanceValid(_lobbyListBox)) return;

            ClearLobbyList();
            if (lobbies.Count == 0)
            {
                PopulateLobbyListPlaceholder("No open CerealKiller lobbies found. Create one!");
                return;
            }

            foreach (SteamLobbyInfo info in lobbies)
            {
                ulong id = info.LobbyId;
                var btn = CreateButton(
                    $"Join: {info.HostName} · {info.MapDisplayName} ({info.MemberCount}/{info.MaxMembers})",
                    SoftOat,
                    TextCocoa,
                    new Vector2(0f, 36f),
                    14);
                btn.Pressed += () =>
                {
                    _ = NetworkManager.Instance?.JoinLobbySteamAsync(id, GetNickname());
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
                CustomMinimumSize = new Vector2(0f, 44f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            if (_bodyFont != null) le.AddThemeFontOverride("font", _bodyFont);
            le.AddThemeFontSizeOverride("font_size", 16);
            le.AddThemeColorOverride("font_color", TextCocoa);
            le.AddThemeColorOverride("font_placeholder_color", TextMocha.Lightened(0.18f));
            var normal = new StyleBoxFlat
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
                ContentMarginLeft = 14,
                ContentMarginRight = 14
            };
            var focus = (StyleBoxFlat)normal.Duplicate();
            focus.BorderColor = AccentHoney;
            le.AddThemeStyleboxOverride("normal", normal);
            le.AddThemeStyleboxOverride("focus", focus);
            return le;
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
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12,
                ContentMarginLeft = 10,
                ContentMarginRight = 10,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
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
                CornerRadiusBottomLeft = 22,
                CornerRadiusBottomRight = 22,
                CornerRadiusTopLeft = 22,
                CornerRadiusTopRight = 22,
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
    }
}
