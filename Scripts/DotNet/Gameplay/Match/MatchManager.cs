using Godot;
using System.Collections.Generic;
using Gameplay.Audio;
using Gameplay.Characters;
using Gameplay.Environment;
using Gameplay.Items;
using Gameplay.Multiplayer;
using Gameplay.Teams;
using Gameplay.Testing;
using Gameplay.UI;

namespace Gameplay.Match
{
    public partial class MatchManager : Node
    {
        public enum MatchState { OpeningCutscene, PreRoundCountdown, Playing, RoundOver, MatchOver }
        public enum LightingPhase { Phase1Dark, Phase2LightsOn }
        public enum RoundWinner { None, Kids, Guards }

        public const float DefaultOpeningCutsceneDuration = IntroCutscene.TotalDuration;
        public const float DefaultPreRoundDuration = 5.0f;
        public const float DefaultRoundIntermissionDuration = 10.0f;
        public const float DefaultMultiplayerGuardRespawn = 30.0f;
        public const int RoundsToWinMatch = 3;

        public static float TestOpeningCutsceneDurationOverride = -1f;
        public static float TestPreRoundDurationOverride = -1f;
        public static float TestIntermissionDurationOverride = -1f;
        public static float TestGuardRespawnOverride = -1f;

        public static MatchManager Instance { get; private set; }
        public static bool IsOpeningCutscene => Instance != null && Instance.State == MatchState.OpeningCutscene;
        public static bool IsRoundOver => Instance != null && (Instance.State == MatchState.RoundOver || Instance.State == MatchState.MatchOver);
        public static bool IsInputFrozen => Instance != null && Instance.State != MatchState.Playing;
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
        public float LocalRespawnRemaining => _localRespawnBannerTimer;
        public float PreRoundRemaining => _countdownRemaining;
        public float IntermissionRemaining => _intermissionRemaining;

        private readonly Dictionary<Node3D, float> _pendingGuardRespawns = new();
        private readonly List<Marker3D> _kidSpawns = new();
        private readonly List<Marker3D> _guardSpawns = new();
        private readonly List<(Light3D light, float baseEnergy)> _phase2Lights = new();
        private readonly HashSet<long> _spawnedLobbyPeers = new();
        private Vector3 _defaultArtifactSpawn = new(0f, 1.0f, 1.5f);
        private bool _lightsOverride = false;
        private float _clockSyncTimer = 0f;
        private float _localRespawnBannerTimer = 0f;
        private bool _localPlayerEliminatedBanner = false;
        private FactoryAmbientAudio _ambientAudio;

        // BO5 Lobby Series state
        private MatchOverlayUI _seriesOverlay;
        private SpectatorCameraController _spectatorCam;
        private bool _waitingForLobbySpawns = false;
        private float _spawnWaitTimer = 0f;
        private bool _openingCutscenePlayed = false;
        private float _cutsceneRemaining = 0f;
        private float _cutsceneElapsed = 0f;
        private float _cutsceneSyncTimer = 0f;
        private CanvasLayer _cutsceneLayer;
        private IntroCutscene _cutsceneController;
        private float _countdownRemaining = 0f;
        private float _intermissionRemaining = 0f;
        private bool _swappedThisRound = false;
        private bool _willSwapNextRound = false;
        private int _seriesDisplayRound = 1;
        private int _seriesDisplayScoreA = 0;
        private int _seriesDisplayScoreB = 0;
        private bool _seriesDisplaySquadAIsKids = true;
        private int _seriesWinningSquad = 0;
        private string _seriesReason = "";

        // Top UI — Stopwatch ONLY (no bars, no extra details)
        private CanvasLayer _hudLayer;
        private Label _timerLabel;
        private Label _guardSecureBanner;
        private Label _statusBanner;

        // Legacy Solo / Dev Round Over Panel (cute cream/cocoa palette)
        private PanelContainer _roundOverPanel;
        private Label _winnerTitleLabel;
        private Label _winnerReasonLabel;
        private Label _winnerTimeLabel;
        private Button _restartRoundBtn;
        private Label _waitingHostLabel;

        private float ActiveOpeningCutsceneDuration => TestOpeningCutsceneDurationOverride > 0f ? TestOpeningCutsceneDurationOverride : DefaultOpeningCutsceneDuration;
        private float ActivePreRoundDuration => TestPreRoundDurationOverride > 0f ? TestPreRoundDurationOverride : DefaultPreRoundDuration;
        private float ActiveIntermissionDuration => TestIntermissionDurationOverride > 0f ? TestIntermissionDurationOverride : DefaultRoundIntermissionDuration;

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            TeardownOpeningCutsceneOverlay();
            if (Instance == this) Instance = null;
        }

        public override void _Ready()
        {
            if (ArtifactSpawnPoint != null) _defaultArtifactSpawn = ArtifactSpawnPoint.GlobalPosition;
            else if (Artifact.ActiveInstance != null) _defaultArtifactSpawn = Artifact.ActiveInstance.GlobalPosition;

            PlayersContainer ??= GetParent()?.GetNodeOrNull<Node3D>("Players");
            CollectSpawnPoints();
            CollectPhase2Lights();
            OptimizeSceneLights();
            PropCollisionGenerator.EnsurePropCollisions(GetParent());

            _ambientAudio = new FactoryAmbientAudio { Name = "FactoryAmbientAudio" };
            AddChild(_ambientAudio);

            _spectatorCam = new SpectatorCameraController { Name = "SpectatorCamera" };
            AddChild(_spectatorCam);

            _seriesOverlay = new MatchOverlayUI { Name = "MatchSeriesOverlay" };
            AddChild(_seriesOverlay);

            BuildMatchHud();
            ApplyLightingInstant();
            UpdateGuardFlashlights(forceResetToDefault: true);

            if (GameSessionConfig.IsLobbyMatch)
            {
                var nm = NetworkManager.Instance;
                _seriesDisplayRound = nm?.SeriesRoundNumber ?? 1;
                _seriesDisplayScoreA = nm?.SeriesSquadAScore ?? 0;
                _seriesDisplayScoreB = nm?.SeriesSquadBScore ?? 0;
                _seriesDisplaySquadAIsKids = nm?.SeriesSquadAIsKids ?? true;
                _swappedThisRound = false;
                _willSwapNextRound = false;
                _waitingForLobbySpawns = true;
                _spawnWaitTimer = 0f;

                if (!_openingCutscenePlayed && _seriesDisplayRound == 1)
                {
                    State = MatchState.OpeningCutscene;
                    _cutsceneElapsed = 0f;
                    _cutsceneRemaining = ActiveOpeningCutsceneDuration;
                    _seriesOverlay?.HideAll();
                    MountOpeningCutsceneOverlay();
                    _cutsceneController?.ApplyCutsceneAtTime(0f);
                }
                else
                {
                    State = MatchState.PreRoundCountdown;
                    _countdownRemaining = ActivePreRoundDuration;
                    UpdateSeriesCountdownOverlay();
                }
            }

            NetworkManager.Instance?.OnArenaReady(GetParent(), PlayersContainer);
        }

        public void OnLobbyPlayerSpawned(long peerId)
        {
            _spawnedLobbyPeers.Add(peerId);
            if (!Multiplayer.IsServer() || !_waitingForLobbySpawns || !GameSessionConfig.IsLobbyMatch) return;

            int expected = NetworkManager.Instance?.LobbyRoster.Count ?? 1;
            if (_spawnedLobbyPeers.Count >= expected)
            {
                if (State == MatchState.OpeningCutscene)
                {
                    BeginServerOpeningCutscene();
                }
                else
                {
                    BeginServerPreRoundCountdown(swappedThisRound: false);
                }
            }
        }

        private void SetAllPlayersLocked(bool locked)
        {
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc))
                {
                    pc.IsLocked = locked || pc.IsDead;
                }
            }
        }

        private void RespawnAllPlayersAtAssignedSpawns()
        {
            if (!Multiplayer.IsServer()) return;
            var players = GetTree().GetNodesInGroup("Players");
            var list = new List<PlayerCharacter>();
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is PlayerCharacter pc && IsInstanceValid(pc))
                {
                    list.Add(pc);
                }
            }
            list.Sort((a, b) => a.GetMultiplayerAuthority().CompareTo(b.GetMultiplayerAuthority()));

            for (int i = 0; i < list.Count; i++)
            {
                var pc = list[i];
                Vector3 spawnPos = GetDeterministicSpawnForPeer(pc.GetMultiplayerAuthority(), pc.Team);
                pc.BroadcastRespawn(spawnPos);
            }
        }

        private void BeginServerOpeningCutscene()
        {
            _waitingForLobbySpawns = false;
            RespawnAllPlayersAtAssignedSpawns();
            float dur = ActiveOpeningCutsceneDuration;
            var nm = NetworkManager.Instance;
            if (nm != null && nm.IsOnline)
            {
                Rpc(nameof(RpcStartOpeningCutscene), dur);
            }
            else
            {
                RpcStartOpeningCutscene(dur);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcStartOpeningCutscene(float duration)
        {
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
            _spectatorCam?.StopSpectating(restorePlayerCamera: false);

            _openingCutscenePlayed = true;
            State = MatchState.OpeningCutscene;
            _waitingForLobbySpawns = false;
            _cutsceneElapsed = 0f;
            _cutsceneRemaining = Mathf.Max(0.1f, duration);
            _cutsceneSyncTimer = 0f;

            _seriesOverlay?.HideAll();
            if (_roundOverPanel != null) _roundOverPanel.Visible = false;
            if (_statusBanner != null) _statusBanner.Visible = false;

            SetAllPlayersLocked(true);
            var local = GetLocalPlayer();
            if (local != null)
            {
                local.SetHudVisible(false);
            }

            Input.MouseMode = Input.MouseModeEnum.Visible;
            MountOpeningCutsceneOverlay();
            _cutsceneController?.ApplyCutsceneAtTime(0f);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcSyncOpeningCutsceneProgress(float elapsed, float remaining)
        {
            if (State != MatchState.OpeningCutscene) return;
            _waitingForLobbySpawns = false;
            _cutsceneElapsed = Mathf.Max(0f, elapsed);
            _cutsceneRemaining = Mathf.Max(0f, remaining);
            _cutsceneController?.ApplyCutsceneAtTime(_cutsceneElapsed);
        }

        public void RequestSkipOpeningCutscene()
        {
            if (State != MatchState.OpeningCutscene) return;
            if (NetworkManager.Instance != null && !NetworkManager.Instance.IsHost) return;
            if (!Multiplayer.IsServer()) return;
            BeginServerPreRoundCountdown(swappedThisRound: false);
        }

        private void MountOpeningCutsceneOverlay()
        {
            if (_cutsceneLayer != null && IsInstanceValid(_cutsceneLayer)) return;
            bool isHost = NetworkManager.Instance == null || NetworkManager.Instance.IsHost;
            _cutsceneLayer = IntroCutscene.CreateEmbeddedOverlay(this, isHost, RequestSkipOpeningCutscene, out _cutsceneController);
        }

        private void TeardownOpeningCutsceneOverlay()
        {
            if (_cutsceneController != null && IsInstanceValid(_cutsceneController))
            {
                _cutsceneController.StopAndCleanup();
            }
            _cutsceneController = null;
            if (_cutsceneLayer != null && IsInstanceValid(_cutsceneLayer))
            {
                _cutsceneLayer.QueueFree();
            }
            _cutsceneLayer = null;
        }

        public void OnLobbyPeerDisconnected(long peerId)
        {
            _spawnedLobbyPeers.Remove(peerId);
            if (!Multiplayer.IsServer() || !GameSessionConfig.IsLobbyMatch) return;
            if (State == MatchState.Playing && CountAliveKids() <= 0)
            {
                BroadcastEndRound(RoundWinner.Guards, "All Kids left or were caught!");
            }
        }

        private void BeginServerPreRoundCountdown(bool swappedThisRound)
        {
            _waitingForLobbySpawns = false;
            RespawnAllPlayersAtAssignedSpawns();
            var nm = NetworkManager.Instance;
            int r = nm?.SeriesRoundNumber ?? 1;
            int sA = nm?.SeriesSquadAScore ?? 0;
            int sB = nm?.SeriesSquadBScore ?? 0;
            bool aKids = nm?.SeriesSquadAIsKids ?? true;
            float dur = ActivePreRoundDuration;

            if (nm != null && nm.IsOnline)
            {
                Rpc(nameof(RpcStartPreRoundCountdown), r, sA, sB, aKids, swappedThisRound, dur);
            }
            else
            {
                RpcStartPreRoundCountdown(r, sA, sB, aKids, swappedThisRound, dur);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcStartPreRoundCountdown(int roundNum, int scoreA, int scoreB, bool squadAIsKids, bool swappedThisRound, float duration)
        {
            TeardownOpeningCutsceneOverlay();
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
            _spectatorCam?.StopSpectating(restorePlayerCamera: false);

            State = MatchState.PreRoundCountdown;
            Winner = RoundWinner.None;
            ElapsedTime = 0f;
            CurrentPhase = LightingPhase.Phase1Dark;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _lightsOverride = false;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            _seriesDisplayRound = roundNum;
            _seriesDisplayScoreA = scoreA;
            _seriesDisplayScoreB = scoreB;
            _seriesDisplaySquadAIsKids = squadAIsKids;
            _swappedThisRound = swappedThisRound;
            _willSwapNextRound = false;
            _countdownRemaining = Mathf.Max(0.1f, duration);

            if (_roundOverPanel != null) _roundOverPanel.Visible = false;
            if (_statusBanner != null) _statusBanner.Visible = false;

            SetAllPlayersLocked(true);
            var local = GetLocalPlayer();
            if (local != null)
            {
                var pCam = local.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
                if (pCam != null) pCam.Current = true;
                local.SetHudVisible(true);
            }

            ApplyLightingInstant();
            UpdateGuardFlashlights(forceResetToDefault: true);
            UpdateSeriesCountdownOverlay();
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcBeginRoundPlay()
        {
            State = MatchState.Playing;
            _countdownRemaining = 0f;
            _seriesOverlay?.HideAll();

            SetAllPlayersLocked(false);
            var local = GetLocalPlayer();
            if (local != null && !local.IsDead && !PauseMenu.IsOpen)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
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

            _kidSpawns.Sort((a, b) => string.CompareOrdinal(a.Name.ToString(), b.Name.ToString()));
            _guardSpawns.Sort((a, b) => string.CompareOrdinal(a.Name.ToString(), b.Name.ToString()));

            if (_kidSpawns.Count == 0 && KidSpawnPoint is Marker3D km) _kidSpawns.Add(km);
            if (_guardSpawns.Count == 0 && GuardSpawnPoint is Marker3D gm) _guardSpawns.Add(gm);
        }

        private void CollectPhase2Lights()
        {
            _phase2Lights.Clear();
            if (Phase2LightsRoot == null) return;
            CollectLightsRecursive(Phase2LightsRoot);
        }

        private void OptimizeSceneLights()
        {
            if (ArenaDirectionalLight != null)
            {
                ArenaDirectionalLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                ArenaDirectionalLight.DirectionalShadowMaxDistance = 42f;
            }

            Node root = GetParent();
            if (root != null) OptimizeLightsRecursive(root);
        }

        private static void OptimizeLightsRecursive(Node node)
        {
            if (node is OmniLight3D omni)
            {
                if (omni.ShadowEnabled)
                {
                    omni.OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid;
                    omni.DistanceFadeEnabled = true;
                    omni.DistanceFadeBegin = 18f;
                    omni.DistanceFadeShadow = 14f;
                    omni.DistanceFadeLength = 5f;
                }
            }
            else if (node is SpotLight3D spot && spot.Name == "VisionCone")
            {
                spot.DistanceFadeEnabled = true;
                spot.DistanceFadeBegin = 26f;
                spot.DistanceFadeShadow = 20f;
                spot.DistanceFadeLength = 6f;
            }

            foreach (Node ch in node.GetChildren())
            {
                OptimizeLightsRecursive(ch);
            }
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

            // Minimal top-center stopwatch ONLY (zero ProgressBars!)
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

            // Center respawn/eliminated banner (fallback when not inside CRT/Spectator overlay)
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

            // Legacy Solo / Dev Round Over Panel (matches cute cream/cocoa theme)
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
                GetTree().ChangeSceneToFile(NetworkManager.StartMenuScenePath);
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
            if (GameSessionConfig.IsLobbyMatch)
            {
                return TestGuardRespawnOverride > 0f ? TestGuardRespawnOverride : DefaultMultiplayerGuardRespawn;
            }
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
                Vector3 pos = list[idx].GlobalPosition;
                if (role == TeamRole.Kid && pos.Y < 0.56f) pos.Y = 0.56f;
                if (slotIndex >= list.Count)
                {
                    int ring = slotIndex / list.Count;
                    pos += new Vector3(((ring % 2 == 1) ? 1f : -1f) * 1.15f * ((ring + 1) / 2), 0f, 0.55f * ring);
                }
                return pos;
            }
            if (role == TeamRole.Kid && KidSpawnPoint != null) return KidSpawnPoint.GlobalPosition;
            if (role == TeamRole.Guard && GuardSpawnPoint != null) return GuardSpawnPoint.GlobalPosition;
            return role == TeamRole.Kid ? new Vector3(-2.5f, 0.56f, 22.1f) : new Vector3(-2.65f, 9.17f, -14.0f);
        }

        public Vector3 GetDeterministicSpawnForPeer(long peerId, TeamRole role)
        {
            if (GameSessionConfig.IsLobbyMatch && NetworkManager.Instance != null)
            {
                var teamPeers = new List<long>();
                var roster = NetworkManager.Instance.LobbyRoster;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i].AssignedTeam == role) teamPeers.Add(roster[i].PeerId);
                }
                teamPeers.Sort();
                int slot = teamPeers.IndexOf(peerId);
                return GetSpawnPosition(role, slot >= 0 ? slot : 0);
            }

            int count = 0;
            if (PlayersContainer != null)
            {
                foreach (Node child in PlayersContainer.GetChildren())
                {
                    if (child is PlayerCharacter other && other.Team == role && other.GetMultiplayerAuthority() != peerId)
                    {
                        count++;
                    }
                }
            }
            return GetSpawnPosition(role, count);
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
            if (GameSessionConfig.IsLobbyMatch && State == MatchState.OpeningCutscene && !_waitingForLobbySpawns)
            {
                RpcId(peerId, nameof(RpcSyncOpeningCutsceneProgress), _cutsceneElapsed, _cutsceneRemaining);
            }
            else if (GameSessionConfig.IsLobbyMatch && State == MatchState.PreRoundCountdown && !_waitingForLobbySpawns)
            {
                RpcId(peerId, nameof(RpcStartPreRoundCountdown), _seriesDisplayRound, _seriesDisplayScoreA, _seriesDisplayScoreB, _seriesDisplaySquadAIsKids, _swappedThisRound, _countdownRemaining);
            }
            else if (GameSessionConfig.IsLobbyMatch && State == MatchState.Playing)
            {
                RpcId(peerId, nameof(RpcBeginRoundPlay));
            }

            var cams = GetTree().GetNodesInGroup("SecurityCameras");
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i] is SecurityCamera sc && IsInstanceValid(sc))
                {
                    sc.SendStateToPeer(peerId);
                }
            }
            ExitZone.ActiveInstance?.SendStateToPeer(peerId);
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
                int aliveKids = CountAliveKids();
                if (aliveKids <= 0)
                {
                    BroadcastEndRound(RoundWinner.Guards, "All Kids were caught!");
                    return;
                }

                if (victim is PlayerCharacter deadKid)
                {
                    if (deadKid.IsMultiplayerAuthority())
                    {
                        HandleLocalKidEliminated(deadKid);
                    }
                    else if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                    {
                        RpcId(deadKid.GetMultiplayerAuthority(), nameof(RpcShowLocalEliminated));
                    }
                }

                if (wasCarryingArtifact)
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
                        HandleLocalGuardRespawnMonitor(deadGuard, delay);
                    }
                    else if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                    {
                        RpcId(deadGuard.GetMultiplayerAuthority(), nameof(RpcShowLocalRespawn), delay);
                    }
                }
            }
        }

        private void HandleLocalKidEliminated(PlayerCharacter deadKid)
        {
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = true;
            if (State == MatchState.Playing && _spectatorCam != null && _spectatorCam.StartSpectating(deadKid))
            {
                _localPlayerEliminatedBanner = false;
            }
        }

        private void HandleLocalGuardRespawnMonitor(PlayerCharacter deadGuard, float seconds)
        {
            _localRespawnBannerTimer = seconds;
            _localPlayerEliminatedBanner = false;
            if (State == MatchState.Playing)
            {
                SecurityTerminal.TryEnterDeadGuardMonitor(deadGuard, seconds);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcShowLocalRespawn(float seconds)
        {
            var local = GetLocalPlayer();
            if (local != null) HandleLocalGuardRespawnMonitor(local, seconds);
            else _localRespawnBannerTimer = seconds;
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcShowLocalEliminated()
        {
            var local = GetLocalPlayer();
            if (local != null) HandleLocalKidEliminated(local);
            else _localPlayerEliminatedBanner = true;
        }

        public void ForceEndRoundForTesting(RoundWinner winner, string reason)
        {
            if (!Multiplayer.IsServer() || State != MatchState.Playing) return;
            BroadcastEndRound(winner, reason);
        }

        private void BroadcastEndRound(RoundWinner winner, string reason)
        {
            var nm = NetworkManager.Instance;
            if (GameSessionConfig.IsLobbyMatch && nm != null)
            {
                bool squadAWon = (winner == RoundWinner.Kids) == nm.SeriesSquadAIsKids;
                if (squadAWon) nm.SeriesSquadAScore++;
                else nm.SeriesSquadBScore++;

                if (nm.SeriesSquadAScore >= RoundsToWinMatch || nm.SeriesSquadBScore >= RoundsToWinMatch)
                {
                    int winSquad = nm.SeriesSquadAScore >= RoundsToWinMatch ? 0 : 1;
                    if (nm.IsOnline)
                    {
                        Rpc(nameof(RpcEndMatchSeries), winSquad, (int)winner, reason, ElapsedTime, nm.SeriesSquadAScore, nm.SeriesSquadBScore, nm.SeriesSquadAIsKids);
                    }
                    else
                    {
                        RpcEndMatchSeries(winSquad, (int)winner, reason, ElapsedTime, nm.SeriesSquadAScore, nm.SeriesSquadBScore, nm.SeriesSquadAIsKids);
                    }
                }
                else
                {
                    bool willSwapNext = (nm.SeriesRoundNumber % 2 == 0);
                    float intermission = ActiveIntermissionDuration;
                    if (nm.IsOnline)
                    {
                        Rpc(nameof(RpcEndRoundSeries), (int)winner, reason, ElapsedTime, nm.SeriesRoundNumber, nm.SeriesSquadAScore, nm.SeriesSquadBScore, nm.SeriesSquadAIsKids, willSwapNext, intermission);
                    }
                    else
                    {
                        RpcEndRoundSeries((int)winner, reason, ElapsedTime, nm.SeriesRoundNumber, nm.SeriesSquadAScore, nm.SeriesSquadBScore, nm.SeriesSquadAIsKids, willSwapNext, intermission);
                    }
                }
                return;
            }

            if (nm != null && nm.IsOnline)
            {
                Rpc(nameof(RpcEndRound), (int)winner, reason, ElapsedTime);
            }
            else
            {
                RpcEndRound((int)winner, reason, ElapsedTime);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcEndRoundSeries(
            int winnerInt,
            string reason,
            float finalTime,
            int roundNum,
            int scoreA,
            int scoreB,
            bool squadAIsKids,
            bool willSwapNext,
            float intermissionSec)
        {
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
            _spectatorCam?.StopSpectating(restorePlayerCamera: false);

            State = MatchState.RoundOver;
            Winner = (RoundWinner)winnerInt;
            ElapsedTime = finalTime;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            _seriesDisplayRound = roundNum;
            _seriesDisplayScoreA = scoreA;
            _seriesDisplayScoreB = scoreB;
            _seriesDisplaySquadAIsKids = squadAIsKids;
            _willSwapNextRound = willSwapNext;
            _seriesReason = reason;
            _intermissionRemaining = Mathf.Max(0.1f, intermissionSec);

            SetAllPlayersLocked(true);

            if (_roundOverPanel != null) _roundOverPanel.Visible = false;
            if (_statusBanner != null) _statusBanner.Visible = false;

            UpdateSeriesRoundOverOverlay();
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcEndMatchSeries(
            int winningSquadId,
            int finalRoundWinnerInt,
            string reason,
            float finalTime,
            int scoreA,
            int scoreB,
            bool squadAIsKids)
        {
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
            _spectatorCam?.StopSpectating(restorePlayerCamera: false);

            State = MatchState.MatchOver;
            Winner = (RoundWinner)finalRoundWinnerInt;
            ElapsedTime = finalTime;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            _seriesWinningSquad = winningSquadId;
            _seriesDisplayScoreA = scoreA;
            _seriesDisplayScoreB = scoreB;
            _seriesDisplaySquadAIsKids = squadAIsKids;
            _seriesReason = reason;

            SetAllPlayersLocked(true);

            if (_roundOverPanel != null) _roundOverPanel.Visible = false;
            if (_statusBanner != null) _statusBanner.Visible = false;

            var nm = NetworkManager.Instance;
            bool isHost = nm == null || nm.IsHost;
            string namesA = nm?.GetSquadNames(0) ?? "Squad A";
            string namesB = nm?.GetSquadNames(1) ?? "Squad B";

            _seriesOverlay?.ShowMatchOver(
                _seriesWinningSquad,
                Winner,
                _seriesReason,
                ElapsedTime,
                _seriesDisplayScoreA,
                _seriesDisplayScoreB,
                _seriesDisplaySquadAIsKids,
                namesA,
                namesB,
                isHost,
                onReturnToLobby: () => NetworkManager.Instance?.RequestReturnToLobby(),
                onLeave: () =>
                {
                    NetworkManager.Instance?.Disconnect();
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                    GetTree().ChangeSceneToFile(NetworkManager.StartMenuScenePath);
                });

            Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        private void AdvanceToNextSeriesRoundOnServer()
        {
            var nm = NetworkManager.Instance;
            if (nm == null || !Multiplayer.IsServer()) return;

            nm.SeriesRoundNumber++;
            bool swappedThisRound = ((nm.SeriesRoundNumber - 1) % 2 == 0);
            if (swappedThisRound)
            {
                nm.SwapSeriesSidesAndBroadcast();
            }

            if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
            {
                Artifact.ActiveInstance.ResetToSpawn(_defaultArtifactSpawn);
            }
            ResetDoorsRecursive(GetTree().Root);
            ResetCamerasForNewRound();
            ExitZone.ActiveInstance?.ResetExit();

            int kidSlot = 0;
            int guardSlot = 0;
            var players = GetTree().GetNodesInGroup("Players");
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is not PlayerCharacter pc || !IsInstanceValid(pc)) continue;
                long pid = pc.GetMultiplayerAuthority();
                LobbyPlayerInfo info = nm.GetLobbyPlayer(pid);
                TeamRole team = info?.AssignedTeam ?? pc.Team;
                int variant = info != null
                    ? (team == TeamRole.Kid ? info.ResolvedKidVariant : info.ResolvedGuardVariant)
                    : pc.CharacterVariant;
                string dName = info?.DisplayName ?? pc.DisplayName;
                int slot = team == TeamRole.Kid ? kidSlot++ : guardSlot++;
                Vector3 spawnPos = GetSpawnPosition(team, slot);

                if (nm.IsOnline)
                {
                    pc.Rpc(nameof(PlayerCharacter.RpcApplyTeamAndProfile), (int)team, variant, dName);
                }
                else
                {
                    pc.ApplyTeamAndProfile(team, variant, dName, teleportToSpawn: false);
                }
                pc.BroadcastRespawn(spawnPos);
            }

            BeginServerPreRoundCountdown(swappedThisRound);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcEndRound(int winnerInt, string reason, float finalTime)
        {
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: false);
            _spectatorCam?.StopSpectating(restorePlayerCamera: false);

            State = MatchState.RoundOver;
            Winner = (RoundWinner)winnerInt;
            ElapsedTime = finalTime;
            IsGuardSecuringCereal = false;
            GuardSecureRemaining = 0f;
            _pendingGuardRespawns.Clear();
            _localRespawnBannerTimer = 0f;
            _localPlayerEliminatedBanner = false;

            SetAllPlayersLocked(true);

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
            TeardownOpeningCutsceneOverlay();
            SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: true);
            _spectatorCam?.StopSpectating(restorePlayerCamera: true);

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
            _seriesOverlay?.HideAll();

            if (Multiplayer.IsServer())
            {
                if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
                {
                    Artifact.ActiveInstance.ResetToSpawn(_defaultArtifactSpawn);
                }

                ResetDoorsRecursive(GetTree().Root);
                ResetCamerasForNewRound();
                ExitZone.ActiveInstance?.ResetExit();

                var dummies = GetTree().GetNodesInGroup("Dummies");
                for (int i = 0; i < dummies.Count; i++)
                {
                    if (dummies[i] is DummyPlayer dummy && IsInstanceValid(dummy) && dummy.ProcessMode != ProcessModeEnum.Disabled)
                    {
                        dummy.ResetForNewRound();
                    }
                }

                int kidSlot = 0;
                int guardSlot = 0;
                var players = GetTree().GetNodesInGroup("Players");
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is PlayerCharacter pc && IsInstanceValid(pc))
                    {
                        int slot = pc.Team == TeamRole.Kid ? kidSlot++ : guardSlot++;
                        pc.BroadcastRespawn(GetSpawnPosition(pc.Team, slot));
                    }
                }
            }

            ApplyLightingInstant();
            UpdateGuardFlashlights();
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        private void ResetCamerasForNewRound()
        {
            var cams = GetTree().GetNodesInGroup("SecurityCameras");
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i] is SecurityCamera sc && IsInstanceValid(sc))
                {
                    sc.ResetViewers();
                }
            }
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

        private void UpdateSeriesCountdownOverlay()
        {
            if (_seriesOverlay == null) return;
            PlayerCharacter local = GetLocalPlayer();
            TeamRole localTeam = local != null ? local.Team : TeamRole.Kid;
            var nm = NetworkManager.Instance;
            if (local == null && nm != null)
            {
                var info = nm.GetLobbyPlayer(nm.LocalPeerId);
                if (info != null) localTeam = info.AssignedTeam;
            }
            string namesA = nm?.GetSquadNames(0) ?? "Squad A";
            string namesB = nm?.GetSquadNames(1) ?? "Squad B";
            _seriesOverlay.ShowPreRoundCountdown(
                localTeam,
                _seriesDisplayRound,
                _seriesDisplayScoreA,
                _seriesDisplayScoreB,
                _seriesDisplaySquadAIsKids,
                namesA,
                namesB,
                _swappedThisRound,
                _countdownRemaining);
        }

        private void UpdateSeriesRoundOverOverlay()
        {
            if (_seriesOverlay == null) return;
            var nm = NetworkManager.Instance;
            string namesA = nm?.GetSquadNames(0) ?? "Squad A";
            string namesB = nm?.GetSquadNames(1) ?? "Squad B";
            _seriesOverlay.ShowRoundOverSeries(
                Winner,
                _seriesReason,
                ElapsedTime,
                _seriesDisplayRound,
                _seriesDisplayScoreA,
                _seriesDisplayScoreB,
                _seriesDisplaySquadAIsKids,
                namesA,
                namesB,
                _willSwapNextRound,
                _intermissionRemaining);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (State == MatchState.OpeningCutscene && GameSessionConfig.IsLobbyMatch)
            {
                if (_waitingForLobbySpawns)
                {
                    _cutsceneController?.ApplyCutsceneAtTime(0f);
                    if (Multiplayer.IsServer())
                    {
                        _spawnWaitTimer += dt;
                        int expected = NetworkManager.Instance?.LobbyRoster.Count ?? 1;
                        if (_spawnedLobbyPeers.Count >= expected || _spawnWaitTimer >= 8.0f)
                        {
                            if (_spawnWaitTimer >= 8.0f) NetworkManager.Instance?.ForceSpawnReadyLobbyPlayers();
                            BeginServerOpeningCutscene();
                        }
                    }
                }
                else
                {
                    _cutsceneElapsed += dt;
                    _cutsceneRemaining = Mathf.Max(0f, _cutsceneRemaining - dt);
                    _cutsceneController?.ApplyCutsceneAtTime(_cutsceneElapsed);

                    if (Multiplayer.IsServer())
                    {
                        if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                        {
                            _cutsceneSyncTimer += dt;
                            if (_cutsceneSyncTimer >= 1.0f)
                            {
                                _cutsceneSyncTimer = 0f;
                                Rpc(nameof(RpcSyncOpeningCutsceneProgress), _cutsceneElapsed, _cutsceneRemaining);
                            }
                        }

                        if (_cutsceneRemaining <= 0f)
                        {
                            BeginServerPreRoundCountdown(swappedThisRound: false);
                        }
                    }
                }
            }
            else if (State == MatchState.PreRoundCountdown && GameSessionConfig.IsLobbyMatch)
            {
                if (_waitingForLobbySpawns)
                {
                    if (Multiplayer.IsServer())
                    {
                        _spawnWaitTimer += dt;
                        int expected = NetworkManager.Instance?.LobbyRoster.Count ?? 1;
                        if (_spawnedLobbyPeers.Count >= expected || _spawnWaitTimer >= 8.0f)
                        {
                            if (_spawnWaitTimer >= 8.0f) NetworkManager.Instance?.ForceSpawnReadyLobbyPlayers();
                            BeginServerPreRoundCountdown(swappedThisRound: false);
                        }
                    }
                    UpdateSeriesCountdownOverlay();
                }
                else
                {
                    _countdownRemaining = Mathf.Max(0f, _countdownRemaining - dt);
                    UpdateSeriesCountdownOverlay();

                    if (Multiplayer.IsServer() && _countdownRemaining <= 0f)
                    {
                        if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                        {
                            Rpc(nameof(RpcBeginRoundPlay));
                        }
                        else
                        {
                            RpcBeginRoundPlay();
                        }
                    }
                }
            }
            else if (State == MatchState.RoundOver && GameSessionConfig.IsLobbyMatch)
            {
                _intermissionRemaining = Mathf.Max(0f, _intermissionRemaining - dt);
                UpdateSeriesRoundOverOverlay();

                if (Multiplayer.IsServer() && _intermissionRemaining <= 0f)
                {
                    AdvanceToNextSeriesRoundOnServer();
                }
            }
            else if (State == MatchState.Playing)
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
                    if (guard is PlayerCharacter pc) pc.BroadcastRespawn(GetSpawnPosition(TeamRole.Guard, i));
                    else if (guard is DummyPlayer dm) dm.RespawnAt(GetSpawnPosition(TeamRole.Guard, i));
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
                bool overlayHandling = SecurityTerminal.IsAnyDeadGuardMonitorActive
                    || (_spectatorCam != null && _spectatorCam.IsSpectating);
                PlayerCharacter local = GetLocalPlayer();
                if (!overlayHandling && local != null && local.IsDead)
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
