using Godot;
using System.Collections.Generic;
using Gameplay.Multiplayer;

namespace Gameplay.UI
{
    public partial class MultiplayerLobby : Control
    {
        private static readonly Color BgCream = new(1.0f, 0.973f, 0.925f);
        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentCrt = new(0.18f, 0.58f, 0.48f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);
        private static readonly Color DisabledGrayBg = new(0.80f, 0.78f, 0.75f);
        private static readonly Color DisabledGrayText = new(0.47f, 0.45f, 0.42f);

        private FontFile _goofyFont;
        private FontFile _bodyFont;

        private Label _playerCountBadge;
        private Label _lanInfoLabel;
        private Button _inviteBtn;
        private Button _copyIdBtn;
        private Button _launchSecondBtn;
        private SteamInvitePopup _invitePopup;
        private float _resyncTimer = 0f;

        private LobbyModelStage _modelStage;
        private Button _girlBtn;
        private Button _boyBtn;
        private Button _sibilBtn;
        private Button _abrooBtn;

        private VBoxContainer _rosterBox;
        private Label _mapValueLabel;
        private Button _startBtn;
        private Label _waitingHostLabel;
        private Label _statusLabel;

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

            _invitePopup = new SteamInvitePopup { Name = "SteamInvitePopup" };
            AddChild(_invitePopup);

            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.LobbyRosterUpdated += RefreshLobbyUi;
                NetworkManager.Instance.LobbyMapChanged += OnLobbyMapChanged;
                NetworkManager.Instance.StatusChanged += OnStatusChanged;
            }

            RefreshLobbyUi();
            if (NetworkManager.Instance != null && !NetworkManager.Instance.IsHost && NetworkManager.Instance.LobbyRoster.Count == 0)
            {
                NetworkManager.Instance.RequestLobbyRosterResync();
            }
        }

        public override void _Process(double delta)
        {
            var nm = NetworkManager.Instance;
            if (nm == null || nm.IsHost || nm.LobbyRoster.Count > 0 || !nm.IsOnline) return;
            _resyncTimer += (float)delta;
            if (_resyncTimer >= 1.0f)
            {
                _resyncTimer = 0f;
                nm.RequestLobbyRosterResync();
            }
        }

        public override void _ExitTree()
        {
            if (NetworkManager.Instance != null)
            {
                NetworkManager.Instance.LobbyRosterUpdated -= RefreshLobbyUi;
                NetworkManager.Instance.LobbyMapChanged -= OnLobbyMapChanged;
                NetworkManager.Instance.StatusChanged -= OnStatusChanged;
            }
        }

        private void OnStatusChanged(string msg)
        {
            if (_statusLabel != null && IsInstanceValid(_statusLabel))
            {
                _statusLabel.Text = msg;
            }
        }

        private void OnLobbyMapChanged(string _)
        {
            RefreshMapButtons();
        }

        private void BuildUi()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);

            var bg = new ColorRect { Color = BgCream };
            bg.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(bg);

            var candyBackdrop = new CerealCandyBackdrop();
            candyBackdrop.SetAnchorsPreset(LayoutPreset.FullRect);
            candyBackdrop.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(candyBackdrop);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(LayoutPreset.FullRect);
            margin.AddThemeConstantOverride("margin_left", 36);
            margin.AddThemeConstantOverride("margin_right", 36);
            margin.AddThemeConstantOverride("margin_top", 22);
            margin.AddThemeConstantOverride("margin_bottom", 22);
            AddChild(margin);

            var rootVBox = new VBoxContainer();
            rootVBox.AddThemeConstantOverride("separation", 14);
            margin.AddChild(rootVBox);

            // --- Header Bar ---
            var header = new HBoxContainer();
            header.AddThemeConstantOverride("separation", 12);
            rootVBox.AddChild(header);

            var title = new Label { Text = "Multiplayer Lobby", Modulate = TextCocoa };
            if (_goofyFont != null) title.AddThemeFontOverride("font", _goofyFont);
            title.AddThemeFontSizeOverride("font_size", 42);
            header.AddChild(title);

            _playerCountBadge = new Label
            {
                Text = "1 / 4 Players  ·  Need 2+",
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Modulate = AccentHoney
            };
            if (_bodyFont != null) _playerCountBadge.AddThemeFontOverride("font", _bodyFont);
            _playerCountBadge.AddThemeFontSizeOverride("font_size", 17);
            header.AddChild(_playerCountBadge);

            _lanInfoLabel = new Label
            {
                Text = "",
                VerticalAlignment = VerticalAlignment.Center,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _lanInfoLabel.AddThemeFontOverride("font", _bodyFont);
            _lanInfoLabel.AddThemeFontSizeOverride("font_size", 14);
            header.AddChild(_lanInfoLabel);

            _inviteBtn = CreateButton("Invite Friend", AccentSky, Colors.White, new Vector2(138f, 38f), 16);
            _inviteBtn.Pressed += () => _invitePopup?.Open();
            header.AddChild(_inviteBtn);

            _copyIdBtn = CreateButton("Copy Lobby ID", SoftOat, TextCocoa, new Vector2(138f, 38f), 15);
            _copyIdBtn.Pressed += () =>
            {
                ulong id = NetworkManager.Instance?.ActiveSteamLobbyId ?? 0UL;
                if (id == 0) return;
                DisplayServer.ClipboardSet(id.ToString());
                _copyIdBtn.Text = "Copied!";
                GetTree().CreateTimer(1.4).Timeout += () =>
                {
                    if (_copyIdBtn != null && IsInstanceValid(_copyIdBtn)) _copyIdBtn.Text = "Copy Lobby ID";
                };
            };
            header.AddChild(_copyIdBtn);

            _launchSecondBtn = CreateButton("Open 2nd Window", SoftOat, TextCocoa, new Vector2(162f, 38f), 15);
            _launchSecondBtn.Pressed += () =>
            {
                int port = NetworkManager.Instance?.LastPort ?? 7777;
                int nextIdx = (NetworkManager.Instance?.LobbyRoster.Count ?? 1) + 1;
                NetworkManager.Instance?.LaunchSecondLocalLobbyInstance("127.0.0.1", port, $"Friend {nextIdx}");
            };
            header.AddChild(_launchSecondBtn);

            var leaveBtn = CreateButton("Leave Lobby", SoftOat, new Color(0.75f, 0.25f, 0.22f), new Vector2(124f, 38f), 16);
            leaveBtn.Pressed += () =>
            {
                NetworkManager.Instance?.Disconnect();
                GetTree().ChangeSceneToFile(NetworkManager.StartMenuScenePath);
            };
            header.AddChild(leaveBtn);

            // --- Two-Column Body ---
            var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            body.AddThemeConstantOverride("separation", 22);
            rootVBox.AddChild(body);

            // Left Column: Live 3D Stage + Kid/Guard Skin Pickers (responsive flex)
            var leftCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = 1.15f
            };
            leftCol.AddThemeConstantOverride("separation", 12);
            body.AddChild(leftCol);

            _modelStage = new LobbyModelStage { SizeFlagsVertical = SizeFlags.ExpandFill };
            leftCol.AddChild(_modelStage);

            var previewHint = new Label
            {
                Text = "Drag preview to rotate  ·  Pick BOTH a Kid and a Guard skin (teams swap every 2 rounds!)",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = TextMocha
            };
            if (_bodyFont != null) previewHint.AddThemeFontOverride("font", _bodyFont);
            previewHint.AddThemeFontSizeOverride("font_size", 13);
            leftCol.AddChild(previewHint);

            var pickersRow = new HBoxContainer();
            pickersRow.AddThemeConstantOverride("separation", 12);
            leftCol.AddChild(pickersRow);

            // Kid Picker Card
            var kidCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            kidCard.AddThemeStyleboxOverride("panel", CreateCardStyle());
            pickersRow.AddChild(kidCard);

            var kidV = new VBoxContainer();
            kidV.AddThemeConstantOverride("separation", 8);
            kidCard.AddChild(kidV);

            var kidLbl = new Label { Text = "Kid Character", HorizontalAlignment = HorizontalAlignment.Center, Modulate = AccentHoney };
            if (_goofyFont != null) kidLbl.AddThemeFontOverride("font", _goofyFont);
            kidLbl.AddThemeFontSizeOverride("font_size", 22);
            kidV.AddChild(kidLbl);

            var kidBtns = new HBoxContainer();
            kidBtns.AddThemeConstantOverride("separation", 8);
            kidV.AddChild(kidBtns);

            _girlBtn = CreateButton("Girl", SoftOat, TextCocoa, new Vector2(0f, 44f), 18);
            _girlBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _girlBtn.Pressed += () => NetworkManager.Instance?.RequestSelectSkin(isKidSkin: true, variant: 0);
            kidBtns.AddChild(_girlBtn);

            _boyBtn = CreateButton("Boy", SoftOat, TextCocoa, new Vector2(0f, 44f), 18);
            _boyBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _boyBtn.Pressed += () => NetworkManager.Instance?.RequestSelectSkin(isKidSkin: true, variant: 1);
            kidBtns.AddChild(_boyBtn);

            // Guard Picker Card
            var guardCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            guardCard.AddThemeStyleboxOverride("panel", CreateCardStyle());
            pickersRow.AddChild(guardCard);

            var guardV = new VBoxContainer();
            guardV.AddThemeConstantOverride("separation", 8);
            guardCard.AddChild(guardV);

            var guardLbl = new Label { Text = "Guard Character", HorizontalAlignment = HorizontalAlignment.Center, Modulate = AccentCrt };
            if (_goofyFont != null) guardLbl.AddThemeFontOverride("font", _goofyFont);
            guardLbl.AddThemeFontSizeOverride("font_size", 22);
            guardV.AddChild(guardLbl);

            var guardBtns = new HBoxContainer();
            guardBtns.AddThemeConstantOverride("separation", 8);
            guardV.AddChild(guardBtns);

            _sibilBtn = CreateButton("Sibil", SoftOat, TextCocoa, new Vector2(0f, 44f), 18);
            _sibilBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _sibilBtn.Pressed += () => NetworkManager.Instance?.RequestSelectSkin(isKidSkin: false, variant: 0);
            guardBtns.AddChild(_sibilBtn);

            _abrooBtn = CreateButton("Abroo", SoftOat, TextCocoa, new Vector2(0f, 44f), 18);
            _abrooBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _abrooBtn.Pressed += () => NetworkManager.Instance?.RequestSelectSkin(isKidSkin: false, variant: 1);
            guardBtns.AddChild(_abrooBtn);

            // Right Column: Roster + Rules + Map + Start Button (responsive flex)
            var rightCol = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = 0.85f,
                CustomMinimumSize = new Vector2(440f, 0f)
            };
            rightCol.AddThemeConstantOverride("separation", 12);
            body.AddChild(rightCol);

            var rosterCard = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            rosterCard.AddThemeStyleboxOverride("panel", CreateCardStyle());
            rightCol.AddChild(rosterCard);

            var rosterV = new VBoxContainer();
            rosterV.AddThemeConstantOverride("separation", 8);
            rosterCard.AddChild(rosterV);

            var rosterHeadingRow = new HBoxContainer();
            rosterHeadingRow.AddThemeConstantOverride("separation", 8);
            rosterV.AddChild(rosterHeadingRow);

            var rosterHeading = new Label { Text = "Teams & Teammates", SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = TextCocoa };
            if (_goofyFont != null) rosterHeading.AddThemeFontOverride("font", _goofyFont);
            rosterHeading.AddThemeFontSizeOverride("font_size", 24);
            rosterHeadingRow.AddChild(rosterHeading);

            var shuffleBtn = CreateButton("Shuffle", SoftOat, TextCocoa, new Vector2(96f, 34f), 15);
            shuffleBtn.Name = "ShuffleTeamsButton";
            shuffleBtn.Pressed += () => NetworkManager.Instance?.RequestShuffleSquads();
            rosterHeadingRow.AddChild(shuffleBtn);

            _rosterBox = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            _rosterBox.AddThemeConstantOverride("separation", 10);
            rosterV.AddChild(_rosterBox);

            // Rules pill
            var rulesCard = new PanelContainer();
            rulesCard.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            rightCol.AddChild(rulesCard);

            var rulesLbl = new Label
            {
                Text = "Pick teammates above or Shuffle (2–4p)  ·  First to 3 wins  ·  Sides swap every 2 rounds\n5s goal countdown  ·  3s Exit hold  ·  10s Guard hold  ·  30s Guard respawn w/ cameras",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) rulesLbl.AddThemeFontOverride("font", _bodyFont);
            rulesLbl.AddThemeFontSizeOverride("font_size", 12);
            rulesCard.AddChild(rulesLbl);

            // Locked Final Map Card
            var mapCard = new PanelContainer();
            mapCard.AddThemeStyleboxOverride("panel", CreateCardStyle());
            rightCol.AddChild(mapCard);

            var mapV = new VBoxContainer();
            mapV.AddThemeConstantOverride("separation", 4);
            mapCard.AddChild(mapV);

            _mapValueLabel = new Label
            {
                Text = "Map: Main Factory (2v2 Cereal Heist)",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = AccentSky
            };
            if (_goofyFont != null) _mapValueLabel.AddThemeFontOverride("font", _goofyFont);
            _mapValueLabel.AddThemeFontSizeOverride("font_size", 22);
            mapV.AddChild(_mapValueLabel);

            // Start Button Area
            _startBtn = CreateButton("Need at least 2 players (1/4)", AccentHoney, Colors.White, new Vector2(0f, 54f), 24);
            _startBtn.Pressed += () => NetworkManager.Instance?.RequestStartLobbyMatch();
            rightCol.AddChild(_startBtn);

            _waitingHostLabel = new Label
            {
                Text = "Waiting for Host to start the match...",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = TextMocha,
                Visible = false
            };
            if (_goofyFont != null) _waitingHostLabel.AddThemeFontOverride("font", _goofyFont);
            _waitingHostLabel.AddThemeFontSizeOverride("font_size", 21);
            rightCol.AddChild(_waitingHostLabel);

            _statusLabel = new Label
            {
                Text = NetworkManager.Instance?.LastStatus ?? "",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _statusLabel.AddThemeFontOverride("font", _bodyFont);
            _statusLabel.AddThemeFontSizeOverride("font_size", 12);
            rightCol.AddChild(_statusLabel);
        }

        private void RefreshLobbyUi()
        {
            var nm = NetworkManager.Instance;
            if (nm == null) return;

            IReadOnlyList<LobbyPlayerInfo> roster = nm.LobbyRoster;
            long myId = nm.LocalPeerId;
            bool isHost = nm.IsHost;
            bool isSteam = nm.IsSteamSession && nm.ActiveSteamLobbyId != 0;

            _inviteBtn.Visible = isSteam;
            _copyIdBtn.Visible = isSteam;
            _launchSecondBtn.Visible = isHost && !isSteam;
            _lanInfoLabel.Text = isSteam ? $"Steam Lobby: {nm.ActiveSteamLobbyId}" : $"LAN Port: {nm.LastPort}";

            bool readyCount = roster.Count >= NetworkManager.MinLobbyPlayers;
            if (!isHost && roster.Count == 0)
            {
                _playerCountBadge.Text = "Connecting / syncing players from Host...";
                _playerCountBadge.Modulate = AccentSky;
            }
            else
            {
                _playerCountBadge.Text = readyCount
                    ? $"{roster.Count} / {NetworkManager.MaxLobbyPlayers} Players  ·  Ready to Start!"
                    : $"{roster.Count} / {NetworkManager.MaxLobbyPlayers} Players  ·  Need at least {NetworkManager.MinLobbyPlayers}";
                _playerCountBadge.Modulate = readyCount ? new Color(0.18f, 0.56f, 0.30f) : AccentHoney;
            }

            // Update 3D preview & skin picker buttons with duplicate gray-out
            LobbyPlayerInfo me = nm.GetLobbyPlayer(myId);
            int myKid = me?.KidVariant ?? -1;
            int myGuard = me?.GuardVariant ?? -1;
            _modelStage?.SetPreviewSkins(myKid, myGuard);

            UpdateSkinButton(_girlBtn, "Girl", true, 0, myId, myKid == 0, AccentHoney);
            UpdateSkinButton(_boyBtn, "Boy", true, 1, myId, myKid == 1, AccentHoney);
            UpdateSkinButton(_sibilBtn, "Sibil", false, 0, myId, myGuard == 0, AccentCrt);
            UpdateSkinButton(_abrooBtn, "Abroo", false, 1, myId, myGuard == 1, AccentCrt);

            // Rebuild two team sections (Team 1 & Team 2, up to 2 players each) with Join / Swap controls
            foreach (Node ch in _rosterBox.GetChildren()) ch.QueueFree();
            var shuffleBtnNode = GetNodeOrNull<Button>("ShuffleTeamsButton") ?? FindButtonByName(this, "ShuffleTeamsButton");
            if (shuffleBtnNode != null)
            {
                shuffleBtnNode.Visible = isHost && roster.Count >= 2;
            }

            int mySquad = me?.SquadId ?? 0;
            for (int squad = 0; squad <= 1; squad++)
            {
                var teamMembers = new List<LobbyPlayerInfo>();
                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i].SquadId == squad) teamMembers.Add(roster[i]);
                }

                Color teamColor = squad == 0 ? AccentHoney : AccentSky;
                var section = new VBoxContainer();
                section.AddThemeConstantOverride("separation", 6);
                _rosterBox.AddChild(section);

                var headerRow = new HBoxContainer();
                headerRow.AddThemeConstantOverride("separation", 8);
                section.AddChild(headerRow);

                var teamLbl = new Label
                {
                    Text = $"Team {squad + 1} ({teamMembers.Count}/2)",
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    Modulate = teamColor
                };
                if (_goofyFont != null) teamLbl.AddThemeFontOverride("font", _goofyFont);
                teamLbl.AddThemeFontSizeOverride("font_size", 19);
                headerRow.AddChild(teamLbl);

                if (me != null && mySquad != squad && roster.Count >= 2)
                {
                    int target = squad;
                    var joinBtn = CreateButton(teamMembers.Count < 2 ? $"Join Team {squad + 1}" : $"Swap to Team {squad + 1}", SoftOat, teamColor, new Vector2(138f, 30f), 13);
                    joinBtn.Pressed += () => NetworkManager.Instance?.RequestSwitchSquad(target);
                    headerRow.AddChild(joinBtn);
                }

                for (int slot = 0; slot < 2; slot++)
                {
                    if (slot < teamMembers.Count)
                    {
                        var info = teamMembers[slot];
                        bool canSwapWithMe = me != null && info.PeerId != myId && info.SquadId != mySquad && roster.Count >= 2;
                        section.AddChild(CreatePlayerSlotCard(info, info.PeerId == myId, canSwapWithMe, myId, teamColor));
                    }
                    else
                    {
                        section.AddChild(CreateEmptySlotCard(squad + 1, slot + 1));
                    }
                }
            }

            // Host vs Client controls
            RefreshMapButtons();
            _startBtn.Visible = isHost;
            _waitingHostLabel.Visible = !isHost;
            if (isHost)
            {
                _startBtn.Disabled = !readyCount;
                _startBtn.Text = readyCount
                    ? $"Start Match! ({roster.Count} Players)"
                    : $"Need at least 2 players ({roster.Count}/4)";
                ApplyButtonStyle(_startBtn, readyCount ? AccentHoney : DisabledGrayBg, selected: false);
                _startBtn.AddThemeColorOverride("font_color", readyCount ? Colors.White : DisabledGrayText);
                _startBtn.AddThemeColorOverride("font_disabled_color", DisabledGrayText);
            }
        }

        private void UpdateSkinButton(Button btn, string label, bool isKid, int variant, long myId, bool isMine, Color accent)
        {
            if (btn == null || NetworkManager.Instance == null) return;
            bool canPick = NetworkManager.Instance.CanPlayerSelectSkin(myId, isKid, variant, out string takenBy);

            if (isMine)
            {
                btn.Disabled = false;
                btn.Text = $"{label} ✓";
                ApplyButtonStyle(btn, accent, selected: true);
                btn.AddThemeColorOverride("font_color", Colors.White);
                btn.AddThemeColorOverride("font_hover_color", Colors.White);
                btn.TooltipText = "Click again to release this skin";
            }
            else if (!canPick)
            {
                btn.Disabled = true;
                btn.Text = string.IsNullOrEmpty(takenBy) ? $"{label} (Taken)" : $"{label} ({takenBy})";
                ApplyButtonStyle(btn, DisabledGrayBg, selected: false);
                btn.AddThemeColorOverride("font_disabled_color", DisabledGrayText);
                btn.TooltipText = $"Already picked by {takenBy}";
            }
            else
            {
                btn.Disabled = false;
                btn.Text = label;
                ApplyButtonStyle(btn, SoftOat, selected: false);
                btn.AddThemeColorOverride("font_color", TextCocoa);
                btn.AddThemeColorOverride("font_hover_color", TextCocoa);
                btn.TooltipText = $"Pick {label}";
            }
        }

        private PanelContainer CreatePlayerSlotCard(LobbyPlayerInfo info, bool isMe, bool canSwapWithMe, long myId, Color teamColor)
        {
            var card = new PanelContainer();
            var st = new StyleBoxFlat
            {
                BgColor = isMe ? new Color(1.0f, 0.94f, 0.85f) : BgCream,
                BorderColor = isMe ? AccentHoney : teamColor.Lightened(0.28f),
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 6,
                ContentMarginBottom = 6
            };
            card.AddThemeStyleboxOverride("panel", st);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            card.AddChild(row);

            string badge = info.IsHost ? " [HOST]" : (isMe ? " [YOU]" : "");
            var nameLbl = new Label
            {
                Text = $"{info.DisplayName}{badge}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Modulate = TextCocoa
            };
            if (_goofyFont != null) nameLbl.AddThemeFontOverride("font", _goofyFont);
            nameLbl.AddThemeFontSizeOverride("font_size", 17);
            row.AddChild(nameLbl);

            string kidTxt = info.KidVariant == 0 ? "Girl" : (info.KidVariant == 1 ? "Boy" : "—");
            string guardTxt = info.GuardVariant == 0 ? "Sibil" : (info.GuardVariant == 1 ? "Abroo" : "—");

            row.AddChild(CreateChip($"K:{kidTxt}", new Color(0.94f, 0.55f, 0.23f, 0.18f), new Color(0.68f, 0.34f, 0.08f)));
            row.AddChild(CreateChip($"G:{guardTxt}", new Color(0.18f, 0.58f, 0.48f, 0.18f), new Color(0.11f, 0.39f, 0.32f)));

            if (canSwapWithMe)
            {
                long targetId = info.PeerId;
                var swapBtn = CreateButton("⇄ Swap", SoftOat, TextCocoa, new Vector2(68f, 28f), 12);
                swapBtn.TooltipText = $"Swap teams with {info.DisplayName}";
                swapBtn.Pressed += () => NetworkManager.Instance?.RequestSwapPlayers(myId, targetId);
                row.AddChild(swapBtn);
            }
            return card;
        }

        private PanelContainer CreateEmptySlotCard(int teamNum, int slotNum)
        {
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            var lbl = new Label
            {
                Text = $"Team {teamNum} Slot {slotNum} — Open",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.62f, 0.54f, 0.48f)
            };
            if (_bodyFont != null) lbl.AddThemeFontOverride("font", _bodyFont);
            lbl.AddThemeFontSizeOverride("font_size", 13);
            card.AddChild(lbl);
            return card;
        }

        private static Button FindButtonByName(Node root, string targetName)
        {
            if (root == null) return null;
            if (root is Button b && b.Name == targetName) return b;
            foreach (Node ch in root.GetChildren())
            {
                var found = FindButtonByName(ch, targetName);
                if (found != null) return found;
            }
            return null;
        }

        private PanelContainer CreateChip(string text, Color bg, Color fg)
        {
            var p = new PanelContainer();
            p.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = bg,
                CornerRadiusBottomLeft = 8,
                CornerRadiusBottomRight = 8,
                CornerRadiusTopLeft = 8,
                CornerRadiusTopRight = 8,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 3,
                ContentMarginBottom = 3
            });
            var l = new Label { Text = text, Modulate = fg };
            if (_bodyFont != null) l.AddThemeFontOverride("font", _bodyFont);
            l.AddThemeFontSizeOverride("font_size", 12);
            p.AddChild(l);
            return p;
        }

        private void RefreshMapButtons()
        {
            if (_mapValueLabel != null)
            {
                _mapValueLabel.Text = "Map: Main Factory (2v2 Cereal Heist)";
            }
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
                ContentMarginTop = 9,
                ContentMarginBottom = 9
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
                CornerRadiusBottomLeft = 18,
                CornerRadiusBottomRight = 18,
                CornerRadiusTopLeft = 18,
                CornerRadiusTopRight = 18,
                ContentMarginLeft = 18,
                ContentMarginRight = 18,
                ContentMarginTop = 14,
                ContentMarginBottom = 14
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
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12
            };
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = bgColor.Lightened(0.08f);

            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", normal);
            btn.AddThemeStyleboxOverride("disabled", normal);
        }
    }
}
