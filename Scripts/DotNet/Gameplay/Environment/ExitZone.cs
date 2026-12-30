using Godot;
using Gameplay.Characters;
using Gameplay.Match;
using Gameplay.Multiplayer;
using Gameplay.Teams;

namespace Gameplay.Environment
{
    public partial class ExitZone : Area3D
    {
        public static ExitZone ActiveInstance { get; private set; }

        [Export] public float EscapeHoldDuration = 3.0f;

        public float EscapeProgress { get; private set; } = 0f;
        public bool IsEscaping { get; private set; } = false;
        public float EscapeRatio => EscapeHoldDuration > 0f ? Mathf.Clamp(EscapeProgress / EscapeHoldDuration, 0f, 1f) : 0f;

        private Label3D _worldLabel;
        private CanvasLayer _hudLayer;
        private PanelContainer _hudPanel;
        private Label _hudLabel;
        private ProgressBar _hudBar;
        private StyleBoxFlat _barFill;
        private bool _lastSentEscaping = false;
        private float _syncTimer = 0f;

        public override void _EnterTree()
        {
            ActiveInstance = this;
        }

        public override void _ExitTree()
        {
            if (ActiveInstance == this) ActiveInstance = null;
        }

        public override void _Ready()
        {
            _worldLabel = GetNodeOrNull<Label3D>("Label3D");
            BuildEscapeHud();
            UpdateUi();
        }

        private void BuildEscapeHud()
        {
            var goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;

            _hudLayer = new CanvasLayer { Name = "ExitEscapeHUD", Layer = 9, Visible = false };
            AddChild(_hudLayer);

            var topCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topCenter.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            topCenter.OffsetTop = 108;
            topCenter.OffsetBottom = 186;
            _hudLayer.AddChild(topCenter);

            _hudPanel = new PanelContainer { CustomMinimumSize = new Vector2(360f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
            _hudPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.11f, 0.09f, 0.08f, 0.86f),
                BorderColor = new Color(0.36f, 0.84f, 0.56f, 0.95f),
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 14,
                CornerRadiusBottomRight = 14,
                CornerRadiusTopLeft = 14,
                CornerRadiusTopRight = 14,
                ContentMarginLeft = 18,
                ContentMarginRight = 18,
                ContentMarginTop = 8,
                ContentMarginBottom = 10
            });
            topCenter.AddChild(_hudPanel);

            var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            vbox.AddThemeConstantOverride("separation", 6);
            _hudPanel.AddChild(vbox);

            _hudLabel = new Label
            {
                Text = "ESCAPING WITH CEREAL!  3.0s",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.98f, 0.96f, 0.86f),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            if (goofyFont != null) _hudLabel.AddThemeFontOverride("font", goofyFont);
            _hudLabel.AddThemeFontSizeOverride("font_size", 22);
            vbox.AddChild(_hudLabel);

            _hudBar = new ProgressBar
            {
                CustomMinimumSize = new Vector2(320f, 18f),
                MinValue = 0f,
                MaxValue = 100f,
                Value = 0f,
                ShowPercentage = false,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _hudBar.AddThemeStyleboxOverride("background", new StyleBoxFlat
            {
                BgColor = new Color(0.20f, 0.18f, 0.17f, 0.92f),
                CornerRadiusBottomLeft = 9,
                CornerRadiusBottomRight = 9,
                CornerRadiusTopLeft = 9,
                CornerRadiusTopRight = 9
            });
            _barFill = new StyleBoxFlat
            {
                BgColor = new Color(0.32f, 0.84f, 0.52f),
                CornerRadiusBottomLeft = 9,
                CornerRadiusBottomRight = 9,
                CornerRadiusTopLeft = 9,
                CornerRadiusTopRight = 9
            };
            _hudBar.AddThemeStyleboxOverride("fill", _barFill);
            vbox.AddChild(_hudBar);
        }

        private bool IsOnlineServer =>
            NetworkManager.Instance != null && NetworkManager.Instance.IsOnline && Multiplayer.IsServer();

        public void ResetExit()
        {
            EscapeProgress = 0f;
            IsEscaping = false;
            _lastSentEscaping = false;
            _syncTimer = 0f;
            if (IsOnlineServer)
            {
                Rpc(nameof(RpcSyncEscapeProgress), false, 0f);
            }
            UpdateUi();
        }

        public void SendStateToPeer(long peerId)
        {
            if (!Multiplayer.IsServer()) return;
            RpcId(peerId, nameof(RpcSyncEscapeProgress), IsEscaping, EscapeProgress);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcSyncEscapeProgress(bool escaping, float progress)
        {
            IsEscaping = escaping;
            EscapeProgress = Mathf.Clamp(progress, 0f, EscapeHoldDuration);
            UpdateUi();
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;

            if (Multiplayer.IsServer())
            {
                if (MatchManager.Instance != null && MatchManager.Instance.State != MatchManager.MatchState.Playing)
                {
                    if (IsEscaping || EscapeProgress > 0f)
                    {
                        ResetExit();
                    }
                    return;
                }

                PlayerCharacter carrierInside = null;
                var bodies = GetOverlappingBodies();
                for (int i = 0; i < bodies.Count; i++)
                {
                    if (bodies[i] is PlayerCharacter player && !player.IsDead && player.Team == TeamRole.Kid && player.HasArtifact)
                    {
                        carrierInside = player;
                        break;
                    }
                }

                if (carrierInside != null)
                {
                    IsEscaping = true;
                    EscapeProgress = Mathf.Min(EscapeHoldDuration, EscapeProgress + dt);
                    if (EscapeProgress >= EscapeHoldDuration)
                    {
                        IsEscaping = false;
                        EscapeProgress = 0f;
                        if (IsOnlineServer) Rpc(nameof(RpcSyncEscapeProgress), false, 0f);
                        UpdateUi();
                        MatchManager.Instance?.OnKidEscapedWithArtifact(carrierInside);
                        return;
                    }
                }
                else
                {
                    IsEscaping = false;
                    EscapeProgress = Mathf.Max(0f, EscapeProgress - dt * 2.5f);
                }

                if (IsOnlineServer)
                {
                    _syncTimer += dt;
                    bool stateChanged = IsEscaping != _lastSentEscaping;
                    if (stateChanged || (EscapeProgress > 0f && _syncTimer >= 0.06f) || (stateChanged && EscapeProgress <= 0f))
                    {
                        _lastSentEscaping = IsEscaping;
                        _syncTimer = 0f;
                        Rpc(nameof(RpcSyncEscapeProgress), IsEscaping, EscapeProgress);
                    }
                }
            }
            else if (IsEscaping)
            {
                // Gentle client-side smoothing between server syncs
                EscapeProgress = Mathf.Min(EscapeHoldDuration, EscapeProgress + dt);
            }
            else if (EscapeProgress > 0f)
            {
                EscapeProgress = Mathf.Max(0f, EscapeProgress - dt * 2.5f);
            }

            UpdateUi();
        }

        private void UpdateUi()
        {
            bool show = (IsEscaping || EscapeProgress > 0.01f)
                && (MatchManager.Instance == null || MatchManager.Instance.State == MatchManager.MatchState.Playing);
            float rem = Mathf.Max(0f, EscapeHoldDuration - EscapeProgress);
            float ratio = EscapeRatio;

            if (_hudLayer != null) _hudLayer.Visible = show;
            if (show)
            {
                bool localIsGuard = false;
                var players = GetTree().GetNodesInGroup("Players");
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is PlayerCharacter pc && IsInstanceValid(pc) && pc.IsMultiplayerAuthority())
                    {
                        localIsGuard = pc.Team == TeamRole.Guard;
                        break;
                    }
                }

                if (_hudLabel != null)
                {
                    _hudLabel.Text = localIsGuard
                        ? $"KIDS AT EXIT — STOP THEM!  {rem:F1}s"
                        : $"ESCAPING WITH CEREAL!  {rem:F1}s";
                }
                if (_hudBar != null) _hudBar.Value = ratio * 100f;
                if (_barFill != null)
                {
                    _barFill.BgColor = localIsGuard
                        ? new Color(0.96f, 0.42f, 0.24f).Lerp(new Color(1f, 0.22f, 0.22f), ratio)
                        : new Color(0.32f, 0.84f, 0.52f).Lerp(new Color(1.0f, 0.82f, 0.24f), ratio);
                }
            }

            if (_worldLabel != null)
            {
                if (IsEscaping)
                {
                    _worldLabel.Text = $"[ ESCAPING! {rem:F1}s ]\nHold the EXIT!";
                    _worldLabel.Modulate = new Color(1.0f, 0.88f, 0.30f);
                }
                else
                {
                    _worldLabel.Text = "[ EXIT ]\nKids: Hold here 3s with CerealKiller to escape!";
                    _worldLabel.Modulate = new Color(0.62f, 0.88f, 0.72f);
                }
            }
        }
    }
}
