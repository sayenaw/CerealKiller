using Godot;
using System.Collections.Generic;
using Gameplay.Audio;
using Gameplay.Characters;
using Gameplay.Environment;
using Gameplay.Items;
using Gameplay.Multiplayer;
using Gameplay.Teams;
using Gameplay.Testing;

namespace Gameplay.Match
{
    public partial class MatchManager : Node
    {
        public enum MatchState { Playing, RoundOver }
        public enum LightingPhase { Phase1Dark, Phase2LightsOn }
        public enum RoundWinner { None, Kids, Guards }

        public static MatchManager Instance { get; private set; }
        public static bool IsRoundOver => Instance != null && Instance.State == MatchState.RoundOver;
        public static bool IsDarkPhase => Instance == null || Instance.CurrentPhase == LightingPhase.Phase1Dark;

        private const float Phase2RoomLightScale = 0.55f;

        [Export] public float Phase1Duration = 180f;
        [Export] public float GuardSecureDuration = 10f;
        [Export] public float BaseGuardRespawnTime = 4f;
        [Export] public float GuardRespawnScalePerMinute = 4f;
        [Export] public float MaxGuardRespawnTime = 20f;

        [Export] public WorldEnvironment ArenaEnvironment;
        [Export] public DirectionalLight3D ArenaDirectionalLight;
        [Export] public Node3D Phase2LightsRoot;
        [Export] public Node3D KidSpawnPoint;
        [Export] public Node3D GuardSpawnPoint;
        [Export] public Node3D ArtifactSpawnPoint;
        [Export] public Node3D PlayersContainer;

        public MatchState State { get; private set; } = MatchState.Playing;
        public LightingPhase CurrentPhase { get; private set; } = LightingPhase.Phase1Dark;
        public RoundWinner Winner { get; private set; } = RoundWinner.None;
        public float ElapsedTime { get; private set; } = 0f;
        public bool IsGuardSecuringCereal { get; private set; } = false;
        public float GuardSecureRemaining { get; private set; } = 0f;

        private readonly Dictionary<Node3D, float> _pendingGuardRespawns = new();
        private readonly List<Marker3D> _kidSpawns = new();
        private readonly List<Marker3D> _guardSpawns = new();
        private readonly List<(Light3D light, float baseEnergy)> _phase2Lights = new();
        private Vector3 _defaultArtifactSpawn = new(0f, 1.0f, 1.5f);
        private bool _lightsOverride = false;
        private float _clockSyncTimer = 0f;
        private float _localRespawnBannerTimer = 0f;
        private bool _localPlayerEliminatedBanner = false;
        private FactoryAmbientAudio _ambientAudio;

        // Top UI — Stopwatch ONLY (no bars, no extra details)
        private CanvasLayer _hudLayer;
        private Label _timerLabel;
        private Label _guardSecureBanner;
        private Label _statusBanner;

        // Round Over Panel (cute cream/cocoa palette)
        private PanelContainer _roundOverPanel;
        private Label _winnerTitleLabel;
        private Label _winnerReasonLabel;
        private Label _winnerTimeLabel;
        private Button _restartRoundBtn;
        private Label _waitingHostLabel;

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }

        public override void _Ready()
        {
            if (ArtifactSpawnPoint != null) _defaultArtifactSpawn = ArtifactSpawnPoint.GlobalPosition;
            else if (Artifact.ActiveInstance != null) _defaultArtifactSpawn = Artifact.ActiveInstance.GlobalPosition;

            PlayersContainer ??= GetParent()?.GetNodeOrNull<Node3D>("Players");
            CollectSpawnPoints();
            CollectPhase2Lights();
            PropCollisionGenerator.EnsurePropCollisions(GetParent());

            _ambientAudio = new FactoryAmbientAudio { Name = "FactoryAmbientAudio" };
            AddChild(_ambientAudio);

            BuildMatchHud();
            ApplyLightingInstant();
            UpdateGuardFlashlights(forceResetToDefault: true);

            NetworkManager.Instance?.OnArenaReady(GetParent(), PlayersContainer);
        }

        private void CollectSpawnPoints()
        {
            _kidSpawns.Clear();
            _guardSpawns.Clear();

            var spawnsNode = GetParent()?.GetNodeOrNull("Spawns");
            if (spawnsNode != null)
            {
                foreach (Node child in spawnsNode.GetChildren())
                {
                    if (child is not Marker3D marker) continue;
                    string n = marker.Name.ToString();
                    if (n.StartsWith("KidSpawn")) _kidSpawns.Add(marker);
                    else if (n.StartsWith("GuardSpawn")) _guardSpawns.Add(marker);
                }
            }

            if (_kidSpawns.Count == 0 && KidSpawnPoint is Marker3D km) _kidSpawns.Add(km);
            if (_guardSpawns.Count == 0 && GuardSpawnPoint is Marker3D gm) _guardSpawns.Add(gm);
        }

        private void CollectPhase2Lights()
        {
            _phase2Lights.Clear();
            if (Phase2LightsRoot == null) return;
            CollectLightsRecursive(Phase2LightsRoot);
        }

        private void CollectLightsRecursive(Node node)
        {
            if (node is Light3D light)
            {
                if (light is OmniLight3D omni && omni.ShadowEnabled)
                {
                    omni.OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid;
                    omni.DistanceFadeEnabled = true;
                    omni.DistanceFadeBegin = 22f;
                    omni.DistanceFadeShadow = 16f;
                }
                _phase2Lights.Add((light, light.LightEnergy));
            }
            foreach (Node child in node.GetChildren())
            {
                CollectLightsRecursive(child);
            }
        }

        private void BuildMatchHud()
        {
            var goofyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Chewy-Regular.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Chewy-Regular.ttf")
                : null;
            var bodyFont = ResourceLoader.Exists("res://Assets/Textures/UI/Fredoka.ttf")
                ? ResourceLoader.Load<FontFile>("res://Assets/Textures/UI/Fredoka.ttf")
                : null;

            _hudLayer = new CanvasLayer { Name = "MatchHUD", Layer = 8 };
            AddChild(_hudLayer);

            // Minimal top-center stopwatch ONLY
            var topCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            topCenter.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            topCenter.OffsetTop = 14;
            topCenter.OffsetBottom = 64;
            _hudLayer.AddChild(topCenter);

            var topPill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var pillStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.08f, 0.07f, 0.58f),
                CornerRadiusBottomLeft = 18,
                CornerRadiusBottomRight = 18,
                CornerRadiusTopLeft = 18,
                CornerRadiusTopRight = 18,
                ContentMarginLeft = 20,
                ContentMarginRight = 20,
                ContentMarginTop = 5,
                ContentMarginBottom = 5
            };
            topPill.AddThemeStyleboxOverride("panel", pillStyle);
            topCenter.AddChild(topPill);

            _timerLabel = new Label
            {
                Text = "00:00",
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = new Color(1f, 0.98f, 0.94f)
            };
            if (goofyFont != null) _timerLabel.AddThemeFontOverride("font", goofyFont);
            _timerLabel.AddThemeFontSizeOverride("font_size", 28);
            topPill.AddChild(_timerLabel);

            // Text-only urgent countdown shown ONLY while a Guard is holding a dropped cereal box
            var secureCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            secureCenter.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            secureCenter.OffsetTop = 70;
            secureCenter.OffsetBottom = 112;
            _hudLayer.AddChild(secureCenter);

            _guardSecureBanner = new Label
            {
                Text = "",
                HorizontalAlignment = HorizontalAlignment.Center,
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = new Color(1f, 0.88f, 0.25f)
            };
            if (goofyFont != null) _guardSecureBanner.AddThemeFontOverride("font", goofyFont);
            _guardSecureBanner.AddThemeFontSizeOverride("font_size", 26);
            _guardSecureBanner.AddThemeColorOverride("font_outline_color", new Color(0.10f, 0.14f, 0.24f));
            _guardSecureBanner.AddThemeConstantOverride("outline_size", 6);
            secureCenter.AddChild(_guardSecureBanner);

            // Center respawn/eliminated banner (shown only when local player dies)
            var midCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            midCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _hudLayer.AddChild(midCenter);

            _statusBanner = new Label
            {
                Text = "",
                HorizontalAlignment = HorizontalAlignment.Center,
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            if (goofyFont != null) _statusBanner.AddThemeFontOverride("font", goofyFont);
            _statusBanner.AddThemeFontSizeOverride("font_size", 32);
            midCenter.AddChild(_statusBanner);

            // Round Over Panel (matches cute cream/cocoa theme)
            _roundOverPanel = new PanelContainer { Visible = false };
            var overStyle = new StyleBoxFlat
            {
                BgColor = new Color(1.0f, 0.973f, 0.925f, 0.98f),
                BorderColor = new Color(0.90f, 0.83f, 0.71f),
                BorderWidthLeft = 3,
                BorderWidthRight = 3,
                BorderWidthTop = 3,
                BorderWidthBottom = 3,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                ContentMarginLeft = 40,
                ContentMarginRight = 40,
                ContentMarginTop = 30,
                ContentMarginBottom = 28
            };
            _roundOverPanel.AddThemeStyleboxOverride("panel", overStyle);
            midCenter.AddChild(_roundOverPanel);

            var overVBox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            overVBox.AddThemeConstantOverride("separation", 12);
            _roundOverPanel.AddChild(overVBox);

            _winnerTitleLabel = new Label { Text = "Round Over!", HorizontalAlignment = HorizontalAlignment.Center };
            if (goofyFont != null) _winnerTitleLabel.AddThemeFontOverride("font", goofyFont);
            _winnerTitleLabel.AddThemeFontSizeOverride("font_size", 46);
            overVBox.AddChild(_winnerTitleLabel);

            _winnerReasonLabel = new Label
            {
                Text = "",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.24f, 0.17f, 0.12f)
            };
            if (bodyFont != null) _winnerReasonLabel.AddThemeFontOverride("font", bodyFont);
            _winnerReasonLabel.AddThemeFontSizeOverride("font_size", 17);
            overVBox.AddChild(_winnerReasonLabel);

            _winnerTimeLabel = new Label
            {
                Text = "00:00",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.48f, 0.38f, 0.32f)
            };
            if (bodyFont != null) _winnerTimeLabel.AddThemeFontOverride("font", bodyFont);
            _winnerTimeLabel.AddThemeFontSizeOverride("font_size", 15);
            overVBox.AddChild(_winnerTimeLabel);

            var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            btnRow.AddThemeConstantOverride("separation", 12);
            overVBox.AddChild(btnRow);

            _restartRoundBtn = CreateButton("Play Again", new Color(0.94f, 0.55f, 0.23f), Colors.White, goofyFont);
            _restartRoundBtn.Pressed += RequestRestartRound;
            btnRow.AddChild(_restartRoundBtn);

            var menuBtn = CreateButton("Main Menu", new Color(0.937f, 0.894f, 0.824f), new Color(0.24f, 0.17f, 0.12f), goofyFont);
            menuBtn.Pressed += () =>
            {
                NetworkManager.Instance?.Disconnect();
                Input.MouseMode = Input.MouseModeEnum.Visible;
                GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
            };
            btnRow.AddChild(menuBtn);

            _waitingHostLabel = new Label
            {
                Text = "Waiting for host to restart...",
                HorizontalAlignment = HorizontalAlignment.Center,
                Modulate = new Color(0.48f, 0.38f, 0.32f),
                Visible = false
            };
            if (bodyFont != null) _waitingHostLabel.AddThemeFontOverride("font", bodyFont);
            overVBox.AddChild(_waitingHostLabel);
        }

        private static Button CreateButton(string text, Color bgColor, Color fgColor, FontFile font)
        {
            var btn = new Button
            {
                Text = text,
                CustomMinimumSize = new Vector2(170f, 44f)
            };
            if (font != null) btn.AddThemeFontOverride("font", font);
            btn.AddThemeFontSizeOverride("font_size", 19);
            btn.AddThemeColorOverride("font_color", fgColor);
            btn.AddThemeColorOverride("font_hover_color", fgColor);

            var normal = new StyleBoxFlat
            {
                BgColor = bgColor,
                CornerRadiusBottomLeft = 12,
                CornerRadiusBottomRight = 12,
                CornerRadiusTopLeft = 12,
                CornerRadiusTopRight = 12,
                BorderColor = bgColor.Darkened(0.12f),
                BorderWidthBottom = 3
            };
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = bgColor.Lightened(0.08f);

            btn.AddThemeStyleboxOverride("normal", normal);
            btn.AddThemeStyleboxOverride("hover", hover);
            btn.AddThemeStyleboxOverride("pressed", normal);
            return btn;
        }

        public float GetCurrentGuardRespawnDelay()
        {
            float scaled = BaseGuardRespawnTime + (ElapsedTime / 60f) * GuardRespawnScalePerMinute;
            return Mathf.Clamp(scaled, BaseGuardRespawnTime, MaxGuardRespawnTime);
        }

        public bool IsGuardRespawning(Node3D guard) => _pendingGuardRespawns.ContainsKey(guard);

        public Vector3 GetSpawnPosition(TeamRole role, int slotIndex = 0)
        {
            var list = role == TeamRole.Kid ? _kidSpawns : _guardSpawns;
            if (list.Count > 0)
            {
                int idx = Mathf.Abs(slotIndex) % list.Count;
                return list[idx].GlobalPosition;
            }
            if (role == TeamRole.Kid && KidSpawnPoint != null) return KidSpawnPoint.GlobalPosition;
            if (role == TeamRole.Guard && GuardSpawnPoint != null) return GuardSpawnPoint.GlobalPosition;
            return role == TeamRole.Kid ? new Vector3(0f, 0.5f, 4f) : new Vector3(12f, 0.5f, -13f);
        }

        public void OnLocalPlayerTeamChanged(TeamRole newTeam)
        {
            UpdateGuardFlashlights();
        }

        public void RequestToggleLightingPhase()
        {
            if (NetworkManager.Instance != null && !NetworkManager.Instance.IsHost) return;
            ToggleLightingPhaseForTesting();
        }

        public void ToggleLightingPhaseForTesting()
        {
            if (!Multiplayer.IsServer()) return;
            _lightsOverride = true;
            CurrentPhase = CurrentPhase == LightingPhase.Phase1Dark
                ? LightingPhase.Phase2LightsOn
                : LightingPhase.Phase1Dark;

            UpdateGuardFlashlights();
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcSyncClockAndPhase), ElapsedTime, (int)CurrentPhase);
            }
        }

        public void RequestRestartRound()
        {
            if (NetworkManager.Instance != null && !NetworkManager.Instance.IsHost) return;
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcRestartRound));
            }
            else
            {
                RpcRestartRound();
            }
        }

        public void SendClockSnapshotToPeer(long peerId)
        {
            if (!Multiplayer.IsServer()) return;
            RpcId(peerId, nameof(RpcSyncClockAndPhase), ElapsedTime, (int)CurrentPhase);
            RpcId(peerId, nameof(RpcSyncGuardSecureTimer), IsGuardSecuringCereal, GuardSecureRemaining);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcSyncClockAndPhase(float elapsed, int phaseInt)
        {
            ElapsedTime = elapsed;
            CurrentPhase = (LightingPhase)phaseInt;
            UpdateGuardFlashlights();
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcSyncGuardSecureTimer(bool active, float remaining)
        {
            IsGuardSecuringCereal = active;
            GuardSecureRemaining = Mathf.Max(0f, remaining);
        }

        public void OnArtifactCarrierChanged(PlayerCharacter carrier)
        {
            if (!Multiplayer.IsServer() || State != MatchState.Playing) return;

            bool guardCarrying = carrier != null && IsInstanceValid(carrier) && !carrier.IsDead && carrier.Team == TeamRole.Guard;
            if (guardCarrying)
            {
                if (!IsGuardSecuringCereal)
                {
                    IsGuardSecuringCereal = true;
                    GuardSecureRemaining = GuardSecureDuration;
                    GD.Print($"[MatchManager] Guard {carrier.Name} picked up the cereal! {GuardSecureDuration:F0}s secure countdown started.");
                }
                BroadcastGuardSecureTimer();
            }
            else if (IsGuardSecuringCereal)
            {
                IsGuardSecuringCereal = false;
                GuardSecureRemaining = 0f;
                GD.Print("[MatchManager] Guard cereal secure timer cancelled.");
                BroadcastGuardSecureTimer();
            }
        }

        private void BroadcastGuardSecureTimer()
        {
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcSyncGuardSecureTimer), IsGuardSecuringCereal, GuardSecureRemaining);
            }
        }

        public void OnKidEscapedWithArtifact(PlayerCharacter kid)
        {
            if (!Multiplayer.IsServer() || State != MatchState.Playing) return;
            BroadcastEndRound(RoundWinner.Kids, "Kids escaped with the CerealKiller box!");
        }

        public void OnGuardInterceptedArtifact(PlayerCharacter guard)
        {
            if (!Multiplayer.IsServer() || State != MatchState.Playing) return;
            BroadcastEndRound(RoundWinner.Guards, "Guard intercepted the CerealKiller box mid-air!");
        }

        public void OnCharacterDied(Node3D victim, bool wasCarryingArtifact)
        {
            if (!Multiplayer.IsServer() || State != MatchState.Playing || victim is not ITeamMember member) return;

            if (member.Team == TeamRole.Kid)
            {
                if (victim is PlayerCharacter deadKid && deadKid.IsMultiplayerAuthority())
                {
                    _localPlayerEliminatedBanner = true;
                }
                else if (victim is PlayerCharacter remoteKid && NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                {
                    RpcId(remoteKid.GetMultiplayerAuthority(), nameof(RpcShowLocalEliminated));
                }

                if (CountAliveKids() <= 0)
                {
                    BroadcastEndRound(RoundWinner.Guards, "All Kids were caught!");
                }
                else if (wasCarryingArtifact)
                {
                    GD.Print("[MatchManager] Kid carrier eliminated — cereal dropped! Survive or Guards can secure it for 10s.");
                }
            }
            else
            {
                // Guard respawn cooldown starts ONLY after this guard is killed
                float delay = GetCurrentGuardRespawnDelay();
                _pendingGuardRespawns[victim] = delay;
                GD.Print($"[MatchManager] Guard {victim.Name} killed — cooldown started ({delay:F1}s).");

                if (victim is PlayerCharacter deadGuard)
                {
                    if (deadGuard.IsMultiplayerAuthority())
                    {
                        _localRespawnBannerTimer = delay;
                    }
                    else if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                    {
                        RpcId(deadGuard.GetMultiplayerAuthority(), nameof(RpcShowLocalRespawn), delay);
                    }
                }
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcShowLocalRespawn(float seconds)
        {
            _localRespawnBannerTimer = seconds;
            _localPlayerEliminatedBanner = false;
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcShowLocalEliminated()
        {
            _localPlayerEliminatedBanner = true;
            _localRespawnBannerTimer = 0f;
        }

        private void BroadcastEndRound(RoundWinner winner, string reason)
        {
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcEndRound), (int)winner, reason, ElapsedTime);
            }
            else
            {
                RpcEndRound((int)winner, reason, ElapsedTime);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcEndRound(int winnerInt, string reason, float finalTime)
        {
            State = MatchState.RoundOver;
            Winner = (RoundWinner)winnerInt;
            ElapsedTime = finalTime;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            var localPlayer = GetLocalPlayer();
            if (localPlayer != null) localPlayer.IsLocked = true;

            if (_winnerTitleLabel != null)
            {
                _winnerTitleLabel.Text = Winner == RoundWinner.Kids ? "Kids Win!" : "Guards Win!";
                _winnerTitleLabel.Modulate = Winner == RoundWinner.Kids
                    ? new Color(0.94f, 0.55f, 0.23f)
                    : new Color(0.36f, 0.60f, 0.82f);
            }
            if (_winnerReasonLabel != null) _winnerReasonLabel.Text = reason;
            if (_winnerTimeLabel != null) _winnerTimeLabel.Text = FormatTime(ElapsedTime);

            bool isHost = NetworkManager.Instance == null || NetworkManager.Instance.IsHost;
            if (_restartRoundBtn != null) _restartRoundBtn.Visible = isHost;
            if (_waitingHostLabel != null) _waitingHostLabel.Visible = !isHost;

            if (_roundOverPanel != null) _roundOverPanel.Visible = true;
            if (_statusBanner != null) _statusBanner.Visible = false;

            Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcRestartRound()
        {
            State = MatchState.Playing;
            Winner = RoundWinner.None;
            ElapsedTime = 0f;
            CurrentPhase = LightingPhase.Phase1Dark;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _lightsOverride = false;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            if (_roundOverPanel != null) _roundOverPanel.Visible = false;
            if (_statusBanner != null) _statusBanner.Visible = false;

            if (Multiplayer.IsServer())
            {
                if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
                {
                    Artifact.ActiveInstance.ResetToSpawn(_defaultArtifactSpawn);
                }

                ResetDoorsRecursive(GetTree().Root);

                var dummies = GetTree().GetNodesInGroup("Dummies");
                for (int i = 0; i < dummies.Count; i++)
                {
                    if (dummies[i] is DummyPlayer dummy && IsInstanceValid(dummy) && dummy.ProcessMode != ProcessModeEnum.Disabled)
                    {
                        dummy.ResetForNewRound();
                    }
                }

                var players = GetTree().GetNodesInGroup("Players");
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is PlayerCharacter pc && IsInstanceValid(pc))
                    {
                        pc.BroadcastRespawn(GetSpawnPosition(pc.Team));
                    }
                }
            }

            ApplyLightingInstant();
            UpdateGuardFlashlights();
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        private static void ResetDoorsRecursive(Node node)
        {
            if (node is HackableDoor door)
            {
                door.ResetDoor();
            }

            foreach (Node child in node.GetChildren())
            {
                ResetDoorsRecursive(child);
            }
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (State == MatchState.Playing)
            {
                ElapsedTime += dt;

                if (Multiplayer.IsServer())
                {
                    if (!_lightsOverride && CurrentPhase == LightingPhase.Phase1Dark && ElapsedTime >= Phase1Duration)
                    {
                        CurrentPhase = LightingPhase.Phase2LightsOn;
                        UpdateGuardFlashlights();
                        if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                        {
                            Rpc(nameof(RpcSyncClockAndPhase), ElapsedTime, (int)CurrentPhase);
                        }
                    }

                    if (IsGuardSecuringCereal)
                    {
                        var carrier = Artifact.ActiveInstance?.Carrier;
                        if (carrier == null || !IsInstanceValid(carrier) || carrier.IsDead || carrier.Team != TeamRole.Guard)
                        {
                            IsGuardSecuringCereal = false;
                            GuardSecureRemaining = 0f;
                            BroadcastGuardSecureTimer();
                        }
                        else
                        {
                            GuardSecureRemaining -= dt;
                            if (GuardSecureRemaining <= 0f)
                            {
                                IsGuardSecuringCereal = false;
                                GuardSecureRemaining = 0f;
                                BroadcastGuardSecureTimer();
                                BroadcastEndRound(RoundWinner.Guards, "Guards secured the CerealKiller box for 10 seconds!");
                            }
                        }
                    }

                    TickGuardRespawns(dt);

                    if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                    {
                        _clockSyncTimer += dt;
                        if (_clockSyncTimer >= 0.5f)
                        {
                            _clockSyncTimer = 0f;
                            Rpc(nameof(RpcSyncClockAndPhase), ElapsedTime, (int)CurrentPhase);
                            if (IsGuardSecuringCereal) BroadcastGuardSecureTimer();
                        }
                    }
                }
                else if (IsGuardSecuringCereal)
                {
                    GuardSecureRemaining = Mathf.Max(0f, GuardSecureRemaining - dt);
                }
            }

            if (_localRespawnBannerTimer > 0f)
            {
                _localRespawnBannerTimer = Mathf.Max(0f, _localRespawnBannerTimer - dt);
            }

            UpdateLightingSmooth(dt);
            UpdateStopwatchAndBanner();
        }

        private void TickGuardRespawns(float dt)
        {
            if (_pendingGuardRespawns.Count == 0) return;

            var keys = new List<Node3D>(_pendingGuardRespawns.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                Node3D guard = keys[i];
                if (!IsInstanceValid(guard))
                {
                    _pendingGuardRespawns.Remove(guard);
                    continue;
                }

                float remaining = _pendingGuardRespawns[guard] - dt;
                if (remaining <= 0f)
                {
                    _pendingGuardRespawns.Remove(guard);
                    if (guard is PlayerCharacter pc) pc.BroadcastRespawn(GetSpawnPosition(TeamRole.Guard));
                    else if (guard is DummyPlayer dm) dm.RespawnAt(GetSpawnPosition(TeamRole.Guard));
                }
                else
                {
                    _pendingGuardRespawns[guard] = remaining;
                }
            }
        }

        private void UpdateGuardFlashlights(bool forceResetToDefault = false)
        {
            if (!forceResetToDefault) return;
            bool dark = CurrentPhase == LightingPhase.Phase1Dark;
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc))
                {
                    pc.SetFlashlightActive(dark && pc.Team == TeamRole.Guard && !pc.IsDead);
                }
            }
        }

        private (float dirEnergy, float ambEnergy, Color ambColor) GetTargetLighting()
        {
            if (CurrentPhase == LightingPhase.Phase2LightsOn)
            {
                return (0.13f, 0.14f, new Color(0.86f, 0.68f, 0.44f));
            }

            PlayerCharacter local = GetLocalPlayer();
            bool kidNightVision = local != null && local.Team == TeamRole.Kid;
            if (kidNightVision)
            {
                return (0.08f, 0.22f, new Color(0.28f, 0.38f, 0.48f));
            }

            return (0.02f, 0.04f, new Color(0.14f, 0.18f, 0.28f));
        }

        private void ApplyLightingInstant()
        {
            var (dirEnergy, ambEnergy, ambColor) = GetTargetLighting();
            if (ArenaDirectionalLight != null) ArenaDirectionalLight.LightEnergy = dirEnergy;
            if (ArenaEnvironment?.Environment != null)
            {
                ArenaEnvironment.Environment.AmbientLightEnergy = ambEnergy;
                ArenaEnvironment.Environment.AmbientLightColor = ambColor;
            }
            float p2Target = CurrentPhase == LightingPhase.Phase2LightsOn ? Phase2RoomLightScale : 0f;
            for (int i = 0; i < _phase2Lights.Count; i++)
            {
                var (light, baseEnergy) = _phase2Lights[i];
                if (IsInstanceValid(light)) light.LightEnergy = baseEnergy * p2Target;
            }
        }

        private void UpdateLightingSmooth(float dt)
        {
            var (dirEnergy, ambEnergy, ambColor) = GetTargetLighting();
            float t = Mathf.Clamp(dt * 3.0f, 0f, 1f);

            if (ArenaDirectionalLight != null)
            {
                ArenaDirectionalLight.LightEnergy = Mathf.Lerp(ArenaDirectionalLight.LightEnergy, dirEnergy, t);
            }
            if (ArenaEnvironment?.Environment != null)
            {
                ArenaEnvironment.Environment.AmbientLightEnergy = Mathf.Lerp(ArenaEnvironment.Environment.AmbientLightEnergy, ambEnergy, t);
                ArenaEnvironment.Environment.AmbientLightColor = ArenaEnvironment.Environment.AmbientLightColor.Lerp(ambColor, t);
            }
            float p2Target = CurrentPhase == LightingPhase.Phase2LightsOn ? Phase2RoomLightScale : 0f;
            for (int i = 0; i < _phase2Lights.Count; i++)
            {
                var (light, baseEnergy) = _phase2Lights[i];
                if (IsInstanceValid(light))
                {
                    light.LightEnergy = Mathf.Lerp(light.LightEnergy, baseEnergy * p2Target, t);
                }
            }

            _ambientAudio?.SetPhase(CurrentPhase == LightingPhase.Phase2LightsOn, dt);
        }

        private void UpdateStopwatchAndBanner()
        {
            if (_timerLabel != null)
            {
                _timerLabel.Text = FormatTime(ElapsedTime);
            }

            if (_guardSecureBanner != null)
            {
                bool showSecure = IsGuardSecuringCereal && State == MatchState.Playing;
                _guardSecureBanner.Visible = showSecure;
                if (showSecure)
                {
                    int secLeft = Mathf.CeilToInt(Mathf.Max(0f, GuardSecureRemaining));
                    bool urgent = secLeft <= 3;
                    _guardSecureBanner.Text = $"GUARD HAS CEREAL!  {secLeft}s";
                    _guardSecureBanner.Modulate = urgent
                        ? new Color(1f, 0.36f, 0.25f)
                        : new Color(1f, 0.88f, 0.25f);
                }
            }

            if (_statusBanner != null && State == MatchState.Playing)
            {
                PlayerCharacter local = GetLocalPlayer();
                if (local != null && local.IsDead)
                {
                    if (_localRespawnBannerTimer > 0f)
                    {
                        _statusBanner.Text = $"Respawning in {Mathf.CeilToInt(_localRespawnBannerTimer)}s...";
                        _statusBanner.Modulate = new Color(0.36f, 0.68f, 0.96f);
                        _statusBanner.Visible = true;
                    }
                    else if (_localPlayerEliminatedBanner || local.Team == TeamRole.Kid)
                    {
                        _statusBanner.Text = "Eliminated!";
                        _statusBanner.Modulate = new Color(0.94f, 0.55f, 0.23f);
                        _statusBanner.Visible = true;
                    }
                }
                else
                {
                    _statusBanner.Visible = false;
                }
            }
        }

        private int CountAliveKids()
        {
            int count = 0;
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc) && !pc.IsDead && pc.Team == TeamRole.Kid)
                {
                    count++;
                }
            }

            var dummies = GetTree().GetNodesInGroup("Dummies");
            for (int i = 0; i < dummies.Count; i++)
            {
                if (dummies[i] is DummyPlayer dm && IsInstanceValid(dm) && dm.ProcessMode != ProcessModeEnum.Disabled && !dm.IsShowcaseOnly && !dm.IsDead && dm.Team == TeamRole.Kid)
                {
                    count++;
                }
            }

            return count;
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

        private static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(Mathf.Max(seconds, 0f));
            return $"{total / 60:00}:{total % 60:00}";
        }
    }
}
