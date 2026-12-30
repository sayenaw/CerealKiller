using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Multiplayer;
using Gameplay.Multiplayer.Steam;

namespace Gameplay.UI
{
    /// <summary>
    /// Built-in Steam Friends Invite modal that works even when Steam Overlay is disabled
    /// (for example when launching the standalone CerealKiller.exe directly from Windows Explorer).
    /// Sends native Steam lobby invites via Lobby.InviteFriend(SteamId).
    /// </summary>
    public partial class SteamInvitePopup : CanvasLayer
    {
        private static readonly Color BgCream = new(1.0f, 0.973f, 0.925f);
        private static readonly Color CardWhite = new(1.0f, 1.0f, 1.0f);
        private static readonly Color BorderCaramel = new(0.90f, 0.83f, 0.71f);
        private static readonly Color TextCocoa = new(0.24f, 0.17f, 0.12f);
        private static readonly Color TextMocha = new(0.48f, 0.38f, 0.32f);
        private static readonly Color AccentHoney = new(0.94f, 0.55f, 0.23f);
        private static readonly Color AccentSky = new(0.36f, 0.60f, 0.82f);
        private static readonly Color AccentGreen = new(0.20f, 0.62f, 0.38f);
        private static readonly Color SoftOat = new(0.937f, 0.894f, 0.824f);

        private Control _root;
        private Label _lobbyIdLabel;
        private Label _statusLabel;
        private LineEdit _searchField;
        private Button _copyBtn;
        private Button _overlayBtn;
        private VBoxContainer _friendsBox;

        private FontFile _goofyFont;
        private FontFile _bodyFont;

        private readonly List<SteamFriendEntry> _allFriends = new();
        private readonly HashSet<ulong> _invitedIds = new();

        public override void _Ready()
        {
            Layer = 30;
            _goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            _bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            BuildUi();
            _root.Visible = false;
        }

        public void Open()
        {
            _root.Visible = true;
            RefreshFriends();
        }

        public void Close()
        {
            _root.Visible = false;
        }

        public bool IsPopupOpen => _root != null && _root.Visible;

        private void BuildUi()
        {
            _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
            _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_root);

            var dim = new ColorRect
            {
                Color = new Color(0.14f, 0.10f, 0.07f, 0.62f),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(dim);

            var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.AddChild(center);

            var card = new PanelContainer { CustomMinimumSize = new Vector2(620f, 520f) };
            card.AddThemeStyleboxOverride("panel", CreateCardStyle());
            center.AddChild(card);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 10);
            card.AddChild(vbox);

            // Header
            var header = new HBoxContainer();
            header.AddThemeConstantOverride("separation", 10);
            vbox.AddChild(header);

            var title = new Label
            {
                Text = "Invite Steam Friends",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Modulate = TextCocoa
            };
            if (_goofyFont != null) title.AddThemeFontOverride("font", _goofyFont);
            title.AddThemeFontSizeOverride("font_size", 32);
            header.AddChild(title);

            _overlayBtn = CreateButton("Steam Overlay", AccentSky, Colors.White, new Vector2(148f, 38f), 15);
            _overlayBtn.Pressed += () =>
            {
                bool ok = NetworkManager.Instance?.Steam?.OpenInviteOverlay() == true;
                if (!ok && _statusLabel != null)
                {
                    _statusLabel.Text = "Steam Overlay unavailable (game not launched from Steam) — use the Invite buttons below!";
                }
            };
            header.AddChild(_overlayBtn);

            var closeBtn = CreateButton("Close", SoftOat, TextCocoa, new Vector2(88f, 38f), 16);
            closeBtn.Pressed += Close;
            header.AddChild(closeBtn);

            // Lobby ID bar
            var idRow = new HBoxContainer();
            idRow.AddThemeConstantOverride("separation", 8);
            vbox.AddChild(idRow);

            _lobbyIdLabel = new Label
            {
                Text = "Lobby ID: —",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _lobbyIdLabel.AddThemeFontOverride("font", _bodyFont);
            _lobbyIdLabel.AddThemeFontSizeOverride("font_size", 14);
            idRow.AddChild(_lobbyIdLabel);

            _copyBtn = CreateButton("Copy Lobby ID", SoftOat, TextCocoa, new Vector2(144f, 36f), 15);
            _copyBtn.Pressed += () =>
            {
                ulong id = NetworkManager.Instance?.ActiveSteamLobbyId ?? 0UL;
                if (id == 0) return;
                DisplayServer.ClipboardSet(id.ToString());
                _copyBtn.Text = "Copied!";
                GetTree().CreateTimer(1.4).Timeout += () =>
                {
                    if (_copyBtn != null && IsInstanceValid(_copyBtn)) _copyBtn.Text = "Copy Lobby ID";
                };
            };
            idRow.AddChild(_copyBtn);

            var refreshBtn = CreateButton("Refresh", SoftOat, TextCocoa, new Vector2(104f, 36f), 15);
            refreshBtn.Pressed += RefreshFriends;
            idRow.AddChild(refreshBtn);

            // Search bar
            _searchField = new LineEdit
            {
                PlaceholderText = "Search Steam friends...",
                CustomMinimumSize = new Vector2(0f, 42f),
                ClearButtonEnabled = true
            };
            if (_bodyFont != null) _searchField.AddThemeFontOverride("font", _bodyFont);
            _searchField.AddThemeFontSizeOverride("font_size", 16);
            _searchField.AddThemeColorOverride("font_color", TextCocoa);
            _searchField.AddThemeColorOverride("font_placeholder_color", TextMocha.Lightened(0.16f));
            _searchField.AddThemeStyleboxOverride("normal", CreateInputStyle(BorderCaramel));
            _searchField.AddThemeStyleboxOverride("focus", CreateInputStyle(AccentHoney));
            _searchField.TextChanged += (_) => RebuildFriendRows();
            vbox.AddChild(_searchField);

            // Scrollable Friends List
            var listBg = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            listBg.AddThemeStyleboxOverride("panel", CreateInsetStyle());
            vbox.AddChild(listBg);

            var scroll = new ScrollContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            listBg.AddChild(scroll);

            _friendsBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _friendsBox.AddThemeConstantOverride("separation", 6);
            scroll.AddChild(_friendsBox);

            // Footer status
            _statusLabel = new Label
            {
                Text = "Click Invite next to any friend — works even without Steam Overlay!",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = TextMocha
            };
            if (_bodyFont != null) _statusLabel.AddThemeFontOverride("font", _bodyFont);
            _statusLabel.AddThemeFontSizeOverride("font_size", 13);
            vbox.AddChild(_statusLabel);
        }

        private void RefreshFriends()
        {
            ulong lobbyId = NetworkManager.Instance?.ActiveSteamLobbyId ?? 0UL;
            if (_lobbyIdLabel != null)
            {
                _lobbyIdLabel.Text = lobbyId > 0 ? $"Lobby ID: {lobbyId}" : "Lobby ID: (No active Steam lobby)";
            }

            var steam = NetworkManager.Instance?.Steam;
            if (_overlayBtn != null)
            {
                bool overlayOk = steam != null && steam.IsOverlayEnabled;
                _overlayBtn.Disabled = !overlayOk;
                _overlayBtn.TooltipText = overlayOk
                    ? "Open native Steam invite overlay"
                    : "Launch via Steam client to enable overlay — use the Invite buttons below anytime!";
            }

            _allFriends.Clear();
            if (steam != null && steam.IsAvailable)
            {
                _allFriends.AddRange(steam.GetSteamFriends());
            }

            if (_statusLabel != null)
            {
                if (steam == null || !steam.IsAvailable)
                    _statusLabel.Text = "Steam is offline. Open Steam and sign in to invite friends.";
                else if (_allFriends.Count == 0)
                    _statusLabel.Text = "No Steam friends found. Share the Lobby ID above!";
                else
                    _statusLabel.Text = $"Showing {_allFriends.Count} Steam friends. Click Invite to send a game invite!";
            }

            RebuildFriendRows();
        }

        private void RebuildFriendRows()
        {
            if (_friendsBox == null) return;
            foreach (Node ch in _friendsBox.GetChildren()) ch.QueueFree();

            string query = (_searchField?.Text ?? "").Trim().ToLowerInvariant();
            int shown = 0;

            for (int i = 0; i < _allFriends.Count; i++)
            {
                SteamFriendEntry f = _allFriends[i];
                if (!string.IsNullOrEmpty(query) && !f.Name.ToLowerInvariant().Contains(query)) continue;
                _friendsBox.AddChild(CreateFriendRow(f));
                shown++;
            }

            if (shown == 0)
            {
                var empty = new Label
                {
                    Text = _allFriends.Count == 0
                        ? "Open Steam to see your friends list, or copy & share the Lobby ID above."
                        : "No friends match your search.",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    Modulate = TextMocha
                };
                if (_bodyFont != null) empty.AddThemeFontOverride("font", _bodyFont);
                empty.AddThemeFontSizeOverride("font_size", 14);
                _friendsBox.AddChild(empty);
            }
        }

        private PanelContainer CreateFriendRow(SteamFriendEntry friend)
        {
            var rowPanel = new PanelContainer();
            rowPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = CardWhite,
                BorderColor = BorderCaramel,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10,
                ContentMarginLeft = 12,
                ContentMarginRight = 10,
                ContentMarginTop = 7,
                ContentMarginBottom = 7
            });

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 10);
            rowPanel.AddChild(hbox);

            Color dotColor = friend.IsPlayingThisGame
                ? AccentHoney
                : (friend.IsOnline ? AccentGreen : new Color(0.66f, 0.62f, 0.58f));
            var dot = new Label { Text = "●", Modulate = dotColor, VerticalAlignment = VerticalAlignment.Center };
            dot.AddThemeFontSizeOverride("font_size", 16);
            hbox.AddChild(dot);

            var infoCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            infoCol.AddThemeConstantOverride("separation", 0);
            hbox.AddChild(infoCol);

            var nameLbl = new Label { Text = friend.Name, Modulate = TextCocoa };
            if (_goofyFont != null) nameLbl.AddThemeFontOverride("font", _goofyFont);
            nameLbl.AddThemeFontSizeOverride("font_size", 17);
            infoCol.AddChild(nameLbl);

            var stateLbl = new Label { Text = friend.StatusText, Modulate = dotColor.Darkened(0.15f) };
            if (_bodyFont != null) stateLbl.AddThemeFontOverride("font", _bodyFont);
            stateLbl.AddThemeFontSizeOverride("font_size", 11);
            infoCol.AddChild(stateLbl);

            bool alreadyInvited = _invitedIds.Contains(friend.SteamId);
            var invBtn = CreateButton(
                alreadyInvited ? "Invited ✓" : "Invite",
                alreadyInvited ? AccentGreen : AccentHoney,
                Colors.White,
                new Vector2(108f, 36f),
                16);

            ulong fid = friend.SteamId;
            string fname = friend.Name;
            invBtn.Pressed += () =>
            {
                bool ok = NetworkManager.Instance?.Steam?.InviteFriendToCurrentLobby(fid, fname) == true;
                if (ok)
                {
                    _invitedIds.Add(fid);
                    invBtn.Text = "Invited ✓";
                    ApplyButtonStyle(invBtn, AccentGreen);
                    if (_statusLabel != null) _statusLabel.Text = $"Sent Steam invite to {fname}! They can also use Lobby ID above.";
                }
                else if (_statusLabel != null)
                {
                    _statusLabel.Text = $"Could not send invite to {fname} — copy & send them the Lobby ID above.";
                }
            };
            hbox.AddChild(invBtn);

            return rowPanel;
        }

        private static StyleBoxFlat CreateCardStyle()
        {
            return new StyleBoxFlat
            {
                BgColor = BgCream,
                BorderColor = BorderCaramel,
                BorderWidthLeft = 3,
                BorderWidthRight = 3,
                BorderWidthTop = 3,
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                ContentMarginLeft = 22,
                ContentMarginRight = 22,
                ContentMarginTop = 18,
                ContentMarginBottom = 16
            };
        }

        private static StyleBoxFlat CreateInsetStyle()
        {
            return new StyleBoxFlat
            {
                BgColor = new Color(0.985f, 0.955f, 0.90f),
                BorderColor = BorderCaramel,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 8,
                ContentMarginBottom = 8
            };
        }

        private static StyleBoxFlat CreateInputStyle(Color border)
        {
            return new StyleBoxFlat
            {
                BgColor = CardWhite,
                BorderColor = border,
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
        }

        private Button CreateButton(string text, Color bgColor, Color fgColor, Vector2 minSize, int fontSize)
        {
            var btn = new Button { Text = text, CustomMinimumSize = minSize };
            if (_goofyFont != null) btn.AddThemeFontOverride("font", _goofyFont);
            btn.AddThemeFontSizeOverride("font_size", fontSize);
            btn.AddThemeColorOverride("font_color", fgColor);
            btn.AddThemeColorOverride("font_hover_color", fgColor);
            btn.AddThemeColorOverride("font_pressed_color", fgColor);
            ApplyButtonStyle(btn, bgColor);
            return btn;
        }

        private static void ApplyButtonStyle(Button btn, Color bgColor)
        {
            var normal = new StyleBoxFlat
            {
                BgColor = bgColor,
                BorderColor = bgColor.Darkened(0.14f),
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10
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
