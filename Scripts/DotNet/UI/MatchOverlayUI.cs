using Godot;
using System;
using Gameplay.Match;
using Gameplay.Teams;

namespace Gameplay.UI
{
    public partial class MatchOverlayUI : CanvasLayer
    {
        public bool IsShowing => _root != null && _root.Visible;

        private Control _root;
        private Control _candyLayer;
        private Control _crtLayer;
        private CenterContainer _center;
        private PanelContainer _card;
        private VBoxContainer _cardVBox;

        private Label _headerTag;
        private Label _swapBadge;
        private Label _titleLabel;
        private Label _goalLabel;
        private HBoxContainer _scoreRow;
        private PanelContainer _squadACard;
        private PanelContainer _squadBCard;
        private Label _squadATitle;
        private Label _squadANames;
        private Label _squadAScoreLbl;
        private Label _squadBTitle;
        private Label _squadBNames;
        private Label _squadBScoreLbl;
        private Label _countdownLabel;
        private HBoxContainer _btnRow;
        private Button _returnLobbyBtn;
        private Button _leaveBtn;
        private Label _waitHostLbl;

        private FontFile _goofyFont;
        private FontFile _bodyFont;
        private bool _isCandyTheme = true;
        private int _lastPopSecond = -1;
        private float _popScale = 1f;
        private Action _onReturnToLobby;
        private Action _onLeave;

        public override void _Ready()
        {
            Layer = 12;

            _goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            _bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            BuildUi();
            _root.Visible = false;
        }

        private void BuildUi()
        {
            _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_root);

            // --- Theme Backdrop 1: Candy-Crush Crazy (Kids) ---
            _candyLayer = new CandySprinkleLayer { MouseFilter = Control.MouseFilterEnum.Ignore };
            _candyLayer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(_candyLayer);

            // --- Theme Backdrop 2: Retro CRT Security (Guards) ---
            _crtLayer = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            _crtLayer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(_crtLayer);

            var crtBg = new ColorRect { Color = new Color(0.012f, 0.048f, 0.028f, 0.86f), MouseFilter = Control.MouseFilterEnum.Ignore };
            crtBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _crtLayer.AddChild(crtBg);

            var crtShaderRect = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
            crtShaderRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            var crtShader = ResourceLoader.Load<Shader>("res://Scripts/Shaders/SecurityCameraCRT.gdshader");
            if (crtShader != null) crtShaderRect.Material = new ShaderMaterial { Shader = crtShader };
            _crtLayer.AddChild(crtShaderRect);

            var crtGrid = new CrtGridLayer { MouseFilter = Control.MouseFilterEnum.Ignore };
            crtGrid.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _crtLayer.AddChild(crtGrid);

            // --- Center Card ---
            _center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            _center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(_center);

            _card = new PanelContainer { CustomMinimumSize = new Vector2(680f, 0f) };
            _center.AddChild(_card);

            _cardVBox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            _cardVBox.AddThemeConstantOverride("separation", 12);
            _card.AddChild(_cardVBox);

            _headerTag = new Label { Text = "ROUND 1  ·  FIRST TO 3 WINS", HorizontalAlignment = HorizontalAlignment.Center };
            if (_bodyFont != null) _headerTag.AddThemeFontOverride("font", _bodyFont);
            _headerTag.AddThemeFontSizeOverride("font_size", 16);
            _cardVBox.AddChild(_headerTag);

            _swapBadge = new Label
            {
                Text = "⇄  SIDES SWAPPED!  ⇄",
                HorizontalAlignment = HorizontalAlignment.Center,
                Visible = false
            };
            if (_goofyFont != null) _swapBadge.AddThemeFontOverride("font", _goofyFont);
            _swapBadge.AddThemeFontSizeOverride("font_size", 24);
            _cardVBox.AddChild(_swapBadge);

            _titleLabel = new Label
            {
                Text = "ESCAPE WITH THE CEREAL!",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            if (_goofyFont != null) _titleLabel.AddThemeFontOverride("font", _goofyFont);
            _titleLabel.AddThemeFontSizeOverride("font_size", 48);
            _cardVBox.AddChild(_titleLabel);

            _goalLabel = new Label
            {
                Text = "",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            if (_bodyFont != null) _goalLabel.AddThemeFontOverride("font", _bodyFont);
            _goalLabel.AddThemeFontSizeOverride("font_size", 17);
            _cardVBox.AddChild(_goalLabel);

            // Squad Scoreboard (persists across side swaps!)
            _scoreRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            _scoreRow.AddThemeConstantOverride("separation", 18);
            _cardVBox.AddChild(_scoreRow);

            (_squadACard, _squadATitle, _squadANames, _squadAScoreLbl) = CreateSquadBox();
            (_squadBCard, _squadBTitle, _squadBNames, _squadBScoreLbl) = CreateSquadBox();
            _scoreRow.AddChild(_squadACard);

            var vsLbl = new Label { Text = "VS", VerticalAlignment = VerticalAlignment.Center };
            if (_goofyFont != null) vsLbl.AddThemeFontOverride("font", _goofyFont);
            vsLbl.AddThemeFontSizeOverride("font_size", 28);
            vsLbl.Name = "VsLabel";
            _scoreRow.AddChild(vsLbl);

            _scoreRow.AddChild(_squadBCard);

            _countdownLabel = new Label
            {
                Text = "5",
                HorizontalAlignment = HorizontalAlignment.Center,
                PivotOffset = new Vector2(180f, 36f)
            };
            if (_goofyFont != null) _countdownLabel.AddThemeFontOverride("font", _goofyFont);
            _countdownLabel.AddThemeFontSizeOverride("font_size", 66);
            _cardVBox.AddChild(_countdownLabel);

            _btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, Visible = false };
            _btnRow.AddThemeConstantOverride("separation", 16);
            _cardVBox.AddChild(_btnRow);

            _returnLobbyBtn = new Button { Text = "Return to Lobby", CustomMinimumSize = new Vector2(210f, 48f) };
            _returnLobbyBtn.Pressed += () => _onReturnToLobby?.Invoke();
            _btnRow.AddChild(_returnLobbyBtn);

            _leaveBtn = new Button { Text = "Leave Match", CustomMinimumSize = new Vector2(170f, 48f) };
            _leaveBtn.Pressed += () => _onLeave?.Invoke();
            _btnRow.AddChild(_leaveBtn);

            _waitHostLbl = new Label
            {
                Text = "Waiting for Host to return to lobby...",
                HorizontalAlignment = HorizontalAlignment.Center,
                Visible = false
            };
            if (_bodyFont != null) _waitHostLbl.AddThemeFontOverride("font", _bodyFont);
            _waitHostLbl.AddThemeFontSizeOverride("font_size", 15);
            _cardVBox.AddChild(_waitHostLbl);
        }

        private (PanelContainer card, Label title, Label names, Label score) CreateSquadBox()
        {
            var box = new PanelContainer { CustomMinimumSize = new Vector2(245f, 88f) };
            var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            vb.AddThemeConstantOverride("separation", 2);
            box.AddChild(vb);

            var t = new Label { Text = "SQUAD A · KIDS", HorizontalAlignment = HorizontalAlignment.Center };
            if (_bodyFont != null) t.AddThemeFontOverride("font", _bodyFont);
            t.AddThemeFontSizeOverride("font_size", 14);
            vb.AddChild(t);

            var n = new Label
            {
                Text = "Player 1",
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true
            };
            if (_bodyFont != null) n.AddThemeFontOverride("font", _bodyFont);
            n.AddThemeFontSizeOverride("font_size", 13);
            vb.AddChild(n);

            var s = new Label { Text = "0  /  3", HorizontalAlignment = HorizontalAlignment.Center };
            if (_goofyFont != null) s.AddThemeFontOverride("font", _goofyFont);
            s.AddThemeFontSizeOverride("font_size", 28);
            vb.AddChild(s);

            return (box, t, n, s);
        }

        public void ShowPreRoundCountdown(
            TeamRole localTeam,
            int roundNum,
            int squadAScore,
            int squadBScore,
            bool squadAIsKids,
            string squadANames,
            string squadBNames,
            bool swappedThisRound,
            float remainingSec)
        {
            bool candy = localTeam == TeamRole.Kid;
            ApplyTheme(candy);

            _root.Visible = true;
            _root.MouseFilter = Control.MouseFilterEnum.Ignore;
            _btnRow.Visible = false;
            _waitHostLbl.Visible = false;

            _headerTag.Text = candy
                ? $"ROUND {roundNum}  ·  FIRST TO 3 WINS  ·  TEAM KIDS"
                : $"[SYS] ROUND {roundNum:00}  //  FIRST TO 03  //  SECURITY UNIT";

            _swapBadge.Visible = swappedThisRound;
            _swapBadge.Text = candy ? "⇄  SIDES SWAPPED!  ⇄" : ">> TEAMS REASSIGNED — SIDES SWAPPED <<";

            if (candy)
            {
                _titleLabel.Text = "STEAL THE CEREAL & ESCAPE!";
                _goalLabel.Text = "Grab the crunchy CerealKiller box, pass & hide in smoke, and rush the green EXIT!";
            }
            else
            {
                _titleLabel.Text = "GET THE CEREAL BACK!";
                _goalLabel.Text = "Stop the intruders! Catch a thrown box mid-air, hold a dropped box for 10s, or eliminate all Kids!";
            }

            UpdateScoreboard(squadAScore, squadBScore, squadAIsKids, squadANames, squadBNames, candy);

            int sec = Mathf.Max(1, Mathf.CeilToInt(remainingSec));
            _countdownLabel.Visible = true;
            _countdownLabel.Text = candy ? $"{sec}!" : $"STARTING IN 0{sec}";
            _countdownLabel.AddThemeFontSizeOverride("font_size", candy ? 68 : 42);
            TriggerTickPop(sec);
        }

        public void ShowRoundOverSeries(
            MatchManager.RoundWinner winner,
            string reason,
            float roundTime,
            int roundNum,
            int squadAScore,
            int squadBScore,
            bool squadAIsKids,
            string squadANames,
            string squadBNames,
            bool willSwapNext,
            float autoAdvanceRemaining)
        {
            bool candy = winner == MatchManager.RoundWinner.Kids;
            ApplyTheme(candy);

            _root.Visible = true;
            _root.MouseFilter = Control.MouseFilterEnum.Ignore;
            _btnRow.Visible = false;
            _waitHostLbl.Visible = false;

            int mins = Mathf.FloorToInt(Mathf.Max(roundTime, 0f)) / 60;
            int secs = Mathf.FloorToInt(Mathf.Max(roundTime, 0f)) % 60;

            _headerTag.Text = candy
                ? $"ROUND {roundNum} COMPLETE  ·  {mins:00}:{secs:00}"
                : $"[LOG] ROUND {roundNum:00} ENDED  //  TIME {mins:00}:{secs:00}";

            _swapBadge.Visible = willSwapNext;
            _swapBadge.Text = candy ? "⇄  TEAMS SWAP NEXT ROUND!  ⇄" : ">> ALERT: SIDES SWAP NEXT ROUND <<";

            _titleLabel.Text = candy
                ? $"SWEET VICTORY! KIDS WIN!"
                : "LOCKDOWN COMPLETE! GUARDS WIN!";
            _goalLabel.Text = reason;

            UpdateScoreboard(squadAScore, squadBScore, squadAIsKids, squadANames, squadBNames, candy);

            int left = Mathf.Max(0, Mathf.CeilToInt(autoAdvanceRemaining));
            _countdownLabel.Visible = true;
            _countdownLabel.Text = candy ? $"Next round in {left}s..." : $"NEXT DEPLOY IN {left:00}s";
            _countdownLabel.AddThemeFontSizeOverride("font_size", candy ? 36 : 30);
            TriggerTickPop(left);
        }

        public void ShowMatchOver(
            int winningSquadId,
            MatchManager.RoundWinner finalRoundWinner,
            string reason,
            float finalTime,
            int squadAScore,
            int squadBScore,
            bool squadAIsKids,
            string squadANames,
            string squadBNames,
            bool isHost,
            Action onReturnToLobby,
            Action onLeave)
        {
            bool candy = finalRoundWinner == MatchManager.RoundWinner.Kids;
            ApplyTheme(candy);

            _onReturnToLobby = onReturnToLobby;
            _onLeave = onLeave;

            _root.Visible = true;
            _root.MouseFilter = Control.MouseFilterEnum.Stop;
            _swapBadge.Visible = false;
            _countdownLabel.Visible = false;

            string champNames = winningSquadId == 0 ? squadANames : squadBNames;
            string champLabel = winningSquadId == 0 ? "SQUAD A" : "SQUAD B";

            _headerTag.Text = candy
                ? "MATCH OVER  ·  FINAL CHAMPION"
                : "[SYSTEM] MATCH TERMINATED  //  FINAL REPORT";
            _titleLabel.Text = candy
                ? $"{champLabel} WINS THE MATCH!"
                : $"{champLabel} SECURES THE FACTORY!";
            _goalLabel.Text = $"Champions: {champNames}\n{reason}";

            UpdateScoreboard(squadAScore, squadBScore, squadAIsKids, squadANames, squadBNames, candy);

            _btnRow.Visible = true;
            _returnLobbyBtn.Visible = isHost;
            _waitHostLbl.Visible = !isHost;
            StyleActionButtons(candy);
        }

        public void HideAll()
        {
            if (_root != null) _root.Visible = false;
            _lastPopSecond = -1;
        }

        private void UpdateScoreboard(int scoreA, int scoreB, bool squadAIsKids, string namesA, string namesB, bool candy)
        {
            string roleA = squadAIsKids ? "KIDS" : "GUARDS";
            string roleB = squadAIsKids ? "GUARDS" : "KIDS";
            _squadATitle.Text = $"SQUAD A  ·  {roleA}";
            _squadBTitle.Text = $"SQUAD B  ·  {roleB}";
            _squadANames.Text = namesA;
            _squadBNames.Text = namesB;
            _squadAScoreLbl.Text = BuildPips(scoreA, candy);
            _squadBScoreLbl.Text = BuildPips(scoreB, candy);

            StyleSquadCard(_squadACard, _squadATitle, _squadANames, _squadAScoreLbl, isKidsRole: squadAIsKids, candyTheme: candy);
            StyleSquadCard(_squadBCard, _squadBTitle, _squadBNames, _squadBScoreLbl, isKidsRole: !squadAIsKids, candyTheme: candy);
        }

        private static string BuildPips(int score, bool candy)
        {
            string on = candy ? "★" : "■";
            string off = candy ? "☆" : "□";
            return $"{(score >= 1 ? on : off)} {(score >= 2 ? on : off)} {(score >= 3 ? on : off)}  ({score})";
        }

        private void ApplyTheme(bool candy)
        {
            _isCandyTheme = candy;
            _candyLayer.Visible = candy;
            _crtLayer.Visible = !candy;

            var vsLbl = _scoreRow.GetNodeOrNull<Label>("VsLabel");

            if (candy)
            {
                // Candy-Crush Crazy card: glossy berry-cream with thick white frosting border!
                _card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(1.0f, 0.965f, 0.91f, 0.97f),
                    BorderColor = Colors.White,
                    BorderWidthLeft = 6,
                    BorderWidthRight = 6,
                    BorderWidthTop = 6,
                    BorderWidthBottom = 10,
                    ShadowColor = new Color(0.56f, 0.14f, 0.34f, 0.45f),
                    ShadowSize = 22,
                    CornerRadiusBottomLeft = 30,
                    CornerRadiusBottomRight = 30,
                    CornerRadiusTopLeft = 30,
                    CornerRadiusTopRight = 30,
                    ContentMarginLeft = 38,
                    ContentMarginRight = 38,
                    ContentMarginTop = 26,
                    ContentMarginBottom = 26
                });
                _headerTag.Modulate = new Color(0.86f, 0.22f, 0.48f);
                _swapBadge.Modulate = new Color(0.60f, 0.22f, 0.86f);
                _swapBadge.AddThemeColorOverride("font_outline_color", Colors.White);
                _swapBadge.AddThemeConstantOverride("outline_size", 4);
                _titleLabel.Modulate = new Color(1.0f, 0.42f, 0.12f);
                _titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.08f));
                _titleLabel.AddThemeConstantOverride("outline_size", 6);
                _goalLabel.Modulate = new Color(0.28f, 0.18f, 0.14f);
                _countdownLabel.Modulate = new Color(0.95f, 0.24f, 0.52f);
                _countdownLabel.AddThemeColorOverride("font_outline_color", Colors.White);
                _countdownLabel.AddThemeConstantOverride("outline_size", 8);
                if (vsLbl != null) vsLbl.Modulate = new Color(0.86f, 0.22f, 0.48f);
                _waitHostLbl.Modulate = new Color(0.45f, 0.30f, 0.24f);
            }
            else
            {
                // Retro CRT Security Terminal card: dark phosphor emerald + crisp glowing border!
                _card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.022f, 0.085f, 0.052f, 0.96f),
                    BorderColor = new Color(0.20f, 0.92f, 0.48f, 0.96f),
                    BorderWidthLeft = 3,
                    BorderWidthRight = 3,
                    BorderWidthTop = 3,
                    BorderWidthBottom = 3,
                    ShadowColor = new Color(0.05f, 0.45f, 0.22f, 0.55f),
                    ShadowSize = 18,
                    CornerRadiusBottomLeft = 6,
                    CornerRadiusBottomRight = 6,
                    CornerRadiusTopLeft = 6,
                    CornerRadiusTopRight = 6,
                    ContentMarginLeft = 36,
                    ContentMarginRight = 36,
                    ContentMarginTop = 26,
                    ContentMarginBottom = 26
                });
                _headerTag.Modulate = new Color(0.42f, 0.96f, 0.64f);
                _swapBadge.Modulate = new Color(1.0f, 0.78f, 0.22f);
                _swapBadge.AddThemeColorOverride("font_outline_color", new Color(0f, 0.08f, 0.04f));
                _swapBadge.AddThemeConstantOverride("outline_size", 2);
                _titleLabel.Modulate = new Color(0.32f, 1.0f, 0.58f);
                _titleLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.14f, 0.06f));
                _titleLabel.AddThemeConstantOverride("outline_size", 4);
                _goalLabel.Modulate = new Color(0.76f, 0.98f, 0.84f);
                _countdownLabel.Modulate = new Color(1.0f, 0.80f, 0.25f);
                _countdownLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.12f, 0.06f));
                _countdownLabel.AddThemeConstantOverride("outline_size", 3);
                if (vsLbl != null) vsLbl.Modulate = new Color(0.42f, 0.96f, 0.64f);
                _waitHostLbl.Modulate = new Color(0.65f, 0.95f, 0.78f);
            }
        }

        private void StyleSquadCard(PanelContainer card, Label title, Label names, Label score, bool isKidsRole, bool candyTheme)
        {
            if (candyTheme)
            {
                Color accent = isKidsRole ? new Color(1.0f, 0.50f, 0.18f) : new Color(0.28f, 0.58f, 0.88f);
                card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = Colors.White,
                    BorderColor = accent,
                    BorderWidthLeft = 3,
                    BorderWidthRight = 3,
                    BorderWidthTop = 3,
                    BorderWidthBottom = 5,
                    CornerRadiusBottomLeft = 18,
                    CornerRadiusBottomRight = 18,
                    CornerRadiusTopLeft = 18,
                    CornerRadiusTopRight = 18,
                    ContentMarginLeft = 12,
                    ContentMarginRight = 12,
                    ContentMarginTop = 8,
                    ContentMarginBottom = 8
                });
                title.Modulate = accent;
                names.Modulate = new Color(0.28f, 0.20f, 0.16f);
                score.Modulate = accent;
            }
            else
            {
                Color accent = isKidsRole ? new Color(1.0f, 0.72f, 0.22f) : new Color(0.24f, 0.92f, 0.52f);
                card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.03f, 0.12f, 0.075f, 0.95f),
                    BorderColor = accent,
                    BorderWidthLeft = 2,
                    BorderWidthRight = 2,
                    BorderWidthTop = 2,
                    BorderWidthBottom = 2,
                    CornerRadiusBottomLeft = 4,
                    CornerRadiusBottomRight = 4,
                    CornerRadiusTopLeft = 4,
                    CornerRadiusTopRight = 4,
                    ContentMarginLeft = 12,
                    ContentMarginRight = 12,
                    ContentMarginTop = 8,
                    ContentMarginBottom = 8
                });
                title.Modulate = accent;
                names.Modulate = new Color(0.80f, 0.98f, 0.86f);
                score.Modulate = accent;
            }
        }

        private void StyleActionButtons(bool candy)
        {
            if (candy)
            {
                StyleBtn(_returnLobbyBtn, new Color(0.94f, 0.45f, 0.20f), Colors.White, 16, _goofyFont, 22);
                StyleBtn(_leaveBtn, new Color(0.93f, 0.88f, 0.82f), new Color(0.24f, 0.17f, 0.12f), 16, _goofyFont, 19);
            }
            else
            {
                StyleBtn(_returnLobbyBtn, new Color(0.14f, 0.62f, 0.34f), new Color(0.94f, 1.0f, 0.96f), 4, _bodyFont, 19);
                StyleBtn(_leaveBtn, new Color(0.06f, 0.18f, 0.11f), new Color(0.66f, 0.96f, 0.78f), 4, _bodyFont, 17);
            }
        }

        private static void StyleBtn(Button btn, Color bg, Color fg, int radius, FontFile font, int size)
        {
            if (font != null) btn.AddThemeFontOverride("font", font);
            btn.AddThemeFontSizeOverride("font_size", size);
            btn.AddThemeColorOverride("font_color", fg);
            btn.AddThemeColorOverride("font_hover_color", fg);
            var st = new StyleBoxFlat
            {
                BgColor = bg,
                CornerRadiusBottomLeft = radius,
                CornerRadiusBottomRight = radius,
                CornerRadiusTopLeft = radius,
                CornerRadiusTopRight = radius,
                BorderColor = bg.Lightened(0.22f),
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 4
            };
            btn.AddThemeStyleboxOverride("normal", st);
            var hov = (StyleBoxFlat)st.Duplicate();
            hov.BgColor = bg.Lightened(0.10f);
            btn.AddThemeStyleboxOverride("hover", hov);
        }

        private void TriggerTickPop(int sec)
        {
            if (sec == _lastPopSecond) return;
            _lastPopSecond = sec;
            _popScale = _isCandyTheme ? 1.24f : 1.08f;
        }

        public override void _Process(double delta)
        {
            if (_root == null || !_root.Visible) return;
            float dt = (float)delta;

            if (_popScale > 1.001f)
            {
                _popScale = Mathf.Lerp(_popScale, 1.0f, Mathf.Clamp(dt * 8f, 0f, 1f));
                _countdownLabel.PivotOffset = _countdownLabel.Size * 0.5f;
                _countdownLabel.Scale = new Vector2(_popScale, _popScale);
            }
        }

        // Animated Candy-Crush Crazy backdrop with floating cereal rings, berries, and stars
        private partial class CandySprinkleLayer : Control
        {
            private float _time = 0f;
            private static readonly Color[] CandyPalette =
            {
                new(1.00f, 0.48f, 0.18f, 0.85f), // Tangerine
                new(1.00f, 0.29f, 0.55f, 0.82f), // Strawberry
                new(1.00f, 0.85f, 0.24f, 0.88f), // Lemon
                new(0.61f, 0.36f, 0.90f, 0.80f), // Berry
                new(0.22f, 0.85f, 0.66f, 0.82f)  // Mint
            };

            public override void _Process(double delta)
            {
                if (!Visible) return;
                _time += (float)delta;
                QueueRedraw();
            }

            public override void _Draw()
            {
                Vector2 sz = Size;
                DrawRect(new Rect2(Vector2.Zero, sz), new Color(0.98f, 0.56f, 0.26f, 0.52f));

                // Diagonal glossy candy stripes across screen
                float stripeW = 54f;
                for (float x = -sz.Y; x < sz.X + sz.Y; x += stripeW * 2.4f)
                {
                    float shift = (_time * 28f) % (stripeW * 2.4f);
                    Vector2[] poly =
                    {
                        new(x + shift, 0f),
                        new(x + shift + stripeW, 0f),
                        new(x + shift + stripeW - sz.Y * 0.55f, sz.Y),
                        new(x + shift - sz.Y * 0.55f, sz.Y)
                    };
                    DrawColoredPolygon(poly, new Color(1.0f, 0.92f, 0.72f, 0.14f));
                }

                // Floating cereal O-rings & candy confetti
                var rng = new RandomNumberGenerator { Seed = 7711 };
                for (int i = 0; i < 36; i++)
                {
                    float bx = rng.RandfRange(0f, sz.X);
                    float by = rng.RandfRange(0f, sz.Y);
                    float speed = rng.RandfRange(16f, 44f);
                    float rad = rng.RandfRange(10f, 28f);
                    float phase = rng.RandfRange(0f, Mathf.Tau);
                    float y = Mathf.PosMod(by - _time * speed, sz.Y + 80f) - 40f;
                    float x = bx + Mathf.Sin(_time * 1.4f + phase) * 20f;
                    Color c = CandyPalette[i % CandyPalette.Length];

                    if (i % 2 == 0)
                    {
                        DrawArc(new Vector2(x, y), rad, 0f, Mathf.Tau, 24, c, rad * 0.42f);
                        DrawArc(new Vector2(x, y), rad, -2.3f, -1.2f, 10, new Color(1f, 1f, 1f, 0.65f), rad * 0.16f);
                    }
                    else
                    {
                        DrawCircle(new Vector2(x, y), rad * 0.55f, c);
                        DrawCircle(new Vector2(x - rad * 0.18f, y - rad * 0.18f), rad * 0.18f, new Color(1f, 1f, 1f, 0.65f));
                    }
                }
            }
        }

        // Tactical Retro CRT phosphor grid overlay for Guards theme
        private partial class CrtGridLayer : Control
        {
            private float _time = 0f;

            public override void _Process(double delta)
            {
                if (!Visible) return;
                _time += (float)delta;
                QueueRedraw();
            }

            public override void _Draw()
            {
                Vector2 sz = Size;
                Color gridCol = new(0.18f, 0.88f, 0.46f, 0.08f);
                for (float x = 0f; x < sz.X; x += 64f) DrawLine(new Vector2(x, 0f), new Vector2(x, sz.Y), gridCol, 1f);
                for (float y = 0f; y < sz.Y; y += 64f) DrawLine(new Vector2(0f, y), new Vector2(sz.X, y), gridCol, 1f);

                // Corner security brackets
                Color brk = new(0.24f, 0.96f, 0.54f, 0.78f);
                float m = 28f, len = 44f, t = 3f;
                DrawLine(new Vector2(m, m), new Vector2(m + len, m), brk, t);
                DrawLine(new Vector2(m, m), new Vector2(m, m + len), brk, t);
                DrawLine(new Vector2(sz.X - m, m), new Vector2(sz.X - m - len, m), brk, t);
                DrawLine(new Vector2(sz.X - m, m), new Vector2(sz.X - m, m + len), brk, t);
                DrawLine(new Vector2(m, sz.Y - m), new Vector2(m + len, sz.Y - m), brk, t);
                DrawLine(new Vector2(m, sz.Y - m), new Vector2(m, sz.Y - m - len), brk, t);
                DrawLine(new Vector2(sz.X - m, sz.Y - m), new Vector2(sz.X - m - len, sz.Y - m), brk, t);
                DrawLine(new Vector2(sz.X - m, sz.Y - m), new Vector2(sz.X - m, sz.Y - m - len), brk, t);

                // Sweeping phosphor scanbar
                float scanY = Mathf.PosMod(_time * 90f, sz.Y);
                DrawRect(new Rect2(0f, scanY, sz.X, 4f), new Color(0.24f, 1.0f, 0.56f, 0.14f));
            }
        }
    }
}
