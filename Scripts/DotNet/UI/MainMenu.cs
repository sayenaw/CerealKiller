using Godot;
using Gameplay.Multiplayer;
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
        private Button _testArenaBtn;
        private Button _mainFactoryBtn;
        private PanelContainer _howToPanel;
        private PanelContainer _multiplayerPanel;

        private LineEdit _ipField;
        private LineEdit _portField;
        private CheckBox _dummiesCheck;
        private CheckBox _upnpCheck;
        private Label _netStatusLabel;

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
            RefreshMapButtons();

            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.StatusChanged += OnNetworkStatusChanged;
                if (!string.IsNullOrEmpty(NetworkManager.Instance.LastStatus))
                {
                    _netStatusLabel.Text = NetworkManager.Instance.LastStatus;
                }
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

        private void BuildUi()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);

            var bg = new ColorRect { Color = BgCream };
            bg.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(bg);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(LayoutPreset.FullRect);
            margin.AddThemeConstantOverride("margin_left", 72);
            margin.AddThemeConstantOverride("margin_right", 72);
            margin.AddThemeConstantOverride("margin_top", 56);
            margin.AddThemeConstantOverride("margin_bottom", 56);
            AddChild(margin);

            var columns = new HBoxContainer();
            columns.AddThemeConstantOverride("separation", 54);
            margin.AddChild(columns);

            // Left column
            var leftCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Alignment = BoxContainer.AlignmentMode.Center
            };
            leftCol.AddThemeConstantOverride("separation", 16);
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
            titleA.AddThemeFontSizeOverride("font_size", 82);
            titleRow.AddChild(titleA);

            var titleB = new Label { Text = "Killer!", Modulate = AccentHoney };
            if (_goofyFont != null) titleB.AddThemeFontOverride("font", _goofyFont);
            titleB.AddThemeFontSizeOverride("font_size", 82);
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

            var mapCaption = new Label
            {
                Text = "Pick your map",
                Modulate = TextCocoa
            };
            if (_bodyFont != null) mapCaption.AddThemeFontOverride("font", _bodyFont);
            mapCaption.AddThemeFontSizeOverride("font_size", 14);
            leftCol.AddChild(mapCaption);

            var mapRow = new HBoxContainer();
            mapRow.AddThemeConstantOverride("separation", 12);
            leftCol.AddChild(mapRow);

            _testArenaBtn = CreateButton("Test Arena", SoftOat, TextCocoa, new Vector2(180f, 40f), 19);
            _testArenaBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/MechanicsTestArena.tscn";
                RefreshMapButtons();
            };
            mapRow.AddChild(_testArenaBtn);

            _mainFactoryBtn = CreateButton("Main Factory", SoftOat, TextCocoa, new Vector2(180f, 40f), 19);
            _mainFactoryBtn.Pressed += () =>
            {
                GameSessionConfig.SelectedLevelPath = "res://Scenes/MainFactoryLevel.tscn";
                RefreshMapButtons();
            };
            mapRow.AddChild(_mainFactoryBtn);

            var btnStack = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(372f, 0f),
                SizeFlagsHorizontal = SizeFlags.ShrinkBegin
            };
            btnStack.AddThemeConstantOverride("separation", 10);
            leftCol.AddChild(btnStack);

            var playBtn = CreateButton("Play Solo", AccentHoney, Colors.White, new Vector2(0f, 52f), 24);
            playBtn.Pressed += () =>
            {
                if (NetworkManager.Instance != null) NetworkManager.Instance.StartSolo();
                else GetTree().ChangeSceneToFile(GameSessionConfig.SelectedLevelPath);
            };
            btnStack.AddChild(playBtn);

            var mpBtn = CreateButton("Co-op / Online Play", AccentSky, Colors.White, new Vector2(0f, 48f), 22);
            mpBtn.Pressed += () =>
            {
                bool show = !_multiplayerPanel.Visible;
                _multiplayerPanel.Visible = show;
                if (show) _howToPanel.Visible = false;
            };
            btnStack.AddChild(mpBtn);

            var howBtn = CreateButton("How To Play", SoftOat, TextCocoa, new Vector2(0f, 44f), 20);
            howBtn.Pressed += () =>
            {
                bool show = !_howToPanel.Visible;
                _howToPanel.Visible = show;
                if (show) _multiplayerPanel.Visible = false;
            };
            btnStack.AddChild(howBtn);

            var quitBtn = CreateButton("Quit", SoftOat, TextMocha, new Vector2(0f, 40f), 18);
            quitBtn.Pressed += () => GetTree().Quit();
            btnStack.AddChild(quitBtn);

            // Right column
            var rightCol = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(440f, 0f),
                Alignment = BoxContainer.AlignmentMode.Center
            };
            columns.AddChild(rightCol);

            _howToPanel = CreateHowToPanel();
            _howToPanel.Visible = false;
            rightCol.AddChild(_howToPanel);

            _multiplayerPanel = CreateMultiplayerPanel();
            _multiplayerPanel.Visible = false;
            rightCol.AddChild(_multiplayerPanel);
        }

        private PanelContainer CreateHowToPanel()
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", CreateCardStyle());

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 12);
            panel.AddChild(vbox);

            var heading = new Label { Text = "How To Play", Modulate = AccentHoney };
            if (_goofyFont != null) heading.AddThemeFontOverride("font", _goofyFont);
            heading.AddThemeFontSizeOverride("font_size", 30);
            vbox.AddChild(heading);

            var body = new Label
            {
                Text =
                    "Kids: Touch the cereal box to grab it, hold Right Click to throw it to a teammate, hide inside smoke spots, and escape through the green EXIT.\n\n" +
                    "Guards: Stronger and faster! Use the terminal (E) to check cameras and toggle doors (Q or Left Click). Catch a thrown box mid-air or defeat the carrier to win.\n\n" +
                    "Combat: Tap Left Click for a light hit, hold for a heavy wind-up (turn away to fake!). Press F to parry.\n\n" +
                    "Pause: Press Esc anytime to switch teams, restart the round, or toggle lights.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) body.AddThemeFontOverride("font", _bodyFont);
            body.AddThemeFontSizeOverride("font_size", 15);
            vbox.AddChild(body);

            return panel;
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

            var ipLabel = new Label { Text = "Host IP Address", Modulate = TextCocoa };
            if (_bodyFont != null) ipLabel.AddThemeFontOverride("font", _bodyFont);
            ipLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(ipLabel);

            _ipField = CreateLineEdit("127.0.0.1", "127.0.0.1 or friend's IP");
            vbox.AddChild(_ipField);

            var portLabel = new Label { Text = "Port (UDP)", Modulate = TextCocoa };
            if (_bodyFont != null) portLabel.AddThemeFontOverride("font", _bodyFont);
            portLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(portLabel);

            _portField = CreateLineEdit("7777", "7777");
            vbox.AddChild(_portField);

            _dummiesCheck = new CheckBox
            {
                Text = "Include test dummies (Host)",
                ButtonPressed = true,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _dummiesCheck.AddThemeFontOverride("font", _bodyFont);
            vbox.AddChild(_dummiesCheck);

            _upnpCheck = new CheckBox
            {
                Text = "Try UPnP port forward (Online)",
                ButtonPressed = false,
                Modulate = TextCocoa
            };
            if (_bodyFont != null) _upnpCheck.AddThemeFontOverride("font", _bodyFont);
            vbox.AddChild(_upnpCheck);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            vbox.AddChild(row);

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
            vbox.AddChild(localBtn);

            _netStatusLabel = new Label
            {
                Text = "Ready! Host first, then join or open a 2nd window.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _netStatusLabel.AddThemeFontOverride("font", _bodyFont);
            _netStatusLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(_netStatusLabel);

            var tip = new Label
            {
                Text = "Same PC: 127.0.0.1  ·  LAN: Host IP  ·  Free Online: Tailscale / ZeroTier / Playit.gg (UDP) or UPnP",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) tip.AddThemeFontOverride("font", _bodyFont);
            tip.AddThemeFontSizeOverride("font_size", 12);
            vbox.AddChild(tip);

            return panel;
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
        }

        private void RefreshMapButtons()
        {
            bool isMain = GameSessionConfig.SelectedLevelPath.Contains("MainFactoryLevel");
            ApplyButtonStyle(_testArenaBtn, SoftOat, !isMain);
            ApplyButtonStyle(_mainFactoryBtn, SoftOat, isMain);
        }
    }
}
