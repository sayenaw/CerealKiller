using Godot;
using Gameplay.Audio;
using Gameplay.Combat;
using Gameplay.Environment;
using Gameplay.Items;
using Gameplay.Match;
using Gameplay.Multiplayer;
using Gameplay.Settings;
using Gameplay.Teams;
using Gameplay.UI;

namespace Gameplay.Characters
{
    public partial class PlayerCharacter : CharacterBody3D, ITeamMember
    {
        [Export] public TeamRole Team { get; private set; } = TeamRole.Kid;
        [Export] public int CharacterVariant { get; set; } = 0;
        [Export] public string DisplayName { get; set; } = "";
        [Export] public bool IsLocked = false;
        [Export] public bool IsCrouchPressed = false;
        [Export] public bool IsSprintPressed = false;
        [Export] public bool IsPointing { get; set; } = false;
        [Export] public bool FlashlightOn { get; set; } = false;
        [Export] public Vector3 NetPosition { get; set; } = Vector3.Zero;
        [Export] public float NetYaw { get; set; } = 0f;
        [Export] public float NetCameraPitch { get; set; } = 0f;
        [Export] public float SyncedHorizSpeed { get; set; } = 0f;
        [Export] public bool SyncedIsOnFloor { get; set; } = true;
        [Export] public bool HasSyncedTransform { get; set; } = false;
        [Export] public int SyncedSpawnEpoch { get; set; } = 0;
        [Export] public Node3D HoldPoint;
        [Export] public float HideFadeDuration = 0.65f;
        [Export] public float GravityMultiplier = 2.0f;
        [Export] public float AirControlRate = 6.5f;

        public float MaxStamina = 85f;
        public float CurrentStamina = 85f;
        public float StaminaRegenRate = 17f;
        public float SprintStaminaDrain = 20f;

        public Vector2 MoveInput = Vector2.Zero;
        public float MouseSensitivity = 0.002f;

        public Artifact CarriedArtifact { get; private set; }
        public bool HasArtifact => CarriedArtifact != null && IsInstanceValid(CarriedArtifact);
        public bool IsHidden { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsStunned => _melee != null && _melee.IsStunned;
        public Vector3 AssignedSpawnPosition { get; set; } = Vector3.Zero;
        public Vector3 LastDamageImpulse { get; set; } = Vector3.Zero;
        public bool HasActiveRagdoll => _activeRagdoll != null && IsInstanceValid(_activeRagdoll);

        private CharacterRagdoll _activeRagdoll;

        private bool _hasAuthoritativeSpawn = false;
        private float _spawnFallbackTimer = 0f;
        private int _serverSpawnEpoch = 0;
        private int _expectedSpawnEpoch = 0;
        private float _remoteSmoothSpeed = 0f;

        private float _walkSpeed = 4.4f;
        private float _sprintSpeed = 8.2f;
        private float _crouchSpeed = 2.4f;
        private float _jumpVelocity = 7.3f;
        private float _airSpeedCap = 4.4f;
        private float _standHeight = 1.45f;
        private float _crouchHeight = 0.85f;
        private Color _baseTeamColor = new(0.96f, 0.50f, 0.14f);

        private Node3D _cameraPivot;
        private Camera3D _camera;
        private SpotLight3D _guardFlashlight;
        private CollisionShape3D _collisionShape;
        private CapsuleShape3D _capsuleShape;
        private MeshInstance3D _mesh;
        private CapsuleMesh _capsuleMesh;
        private StandardMaterial3D _mat;
        private HumanoidVisualController _humanoidVisual;
        private FirstPersonCombatAnimator _fpAnimator;
        private FootstepAudioController _footsteps;
        private AudioStreamPlayer3D _flashlightAudio;
        private AudioStream _flashlightClickClip;
        private Node3D _heldCerealVisual;
        private bool _hudVisible = true;
        private Vector3 _lastVisualPos;
        private Label3D _overheadLabel;

        private float _baseFov = 75f;
        private float _sprintFov = 87f;
        private float _visibilityProgress = 1f;
        private float _camBobPhase = 0f;
        private float _camOffsetY = 0f;
        private float _camPitchKick = 0f;
        private bool _wasOnFloor = true;
        private float _prevAirVelY = 0f;
        private int _lastAppliedVariant = -1;
        private bool _preserveVariantInApplyTeam = false;

        private MeleeCombat _melee;
        private ThrowingSystem _throwing;
        private HealthSystem _healthSystem;

        private Label _teamLabel;
        private ProgressBar _healthBar;
        private Label _healthLabel;
        private ProgressBar _staminaBar;
        private Label _staminaLabel;
        private Label _combatStatusLabel;
        private Label _cerealStatusLabel;
        private CanvasLayer _hudLayer;

        public override void _EnterTree()
        {
            if (int.TryParse(Name, out int peerId))
            {
                SetMultiplayerAuthority(peerId);
            }
        }

        public override void _Ready()
        {
            AddToGroup("Players");
            ProcessPriority = 60;

            // Allow smooth walking up steep invisible Stair ground ramps (~51°) without sliding back down
            FloorMaxAngle = Mathf.DegToRad(62f);
            FloorStopOnSlope = true;
            FloorConstantSpeed = true;
            FloorBlockOnWall = true;
            FloorSnapLength = 0.45f;

            _cameraPivot = GetNode<Node3D>("CameraPivot");
            _camera = GetNode<Camera3D>("CameraPivot/Camera3D");
            _guardFlashlight = GetNodeOrNull<SpotLight3D>("CameraPivot/GuardFlashlight");
            HoldPoint ??= GetNodeOrNull<Node3D>("CameraPivot/HoldPoint");
            _heldCerealVisual = HoldPoint?.GetNodeOrNull<Node3D>("HeldCerealVisual");
            _hudLayer = GetNodeOrNull<CanvasLayer>("HUD");
            _overheadLabel = GetNodeOrNull<Label3D>("OverheadLabel");

            _humanoidVisual = GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            _lastVisualPos = GlobalPosition;

            if (IsMultiplayerAuthority())
            {
                if (_camera != null)
                {
                    _camera.Fov = _baseFov;
                    _camera.SetCullMaskValue(2, false);
                    _camera.Current = true;
                }
                _humanoidVisual?.ConfigureLocalFirstPerson(true);
                DisableShadowCastingRecursive(_heldCerealVisual);
                if (_hudLayer != null) _hudLayer.Visible = true;
                if (_overheadLabel != null) _overheadLabel.Visible = false;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            else
            {
                if (_camera != null) _camera.Current = false;
                _humanoidVisual?.ConfigureLocalFirstPerson(false);
                if (_hudLayer != null) _hudLayer.Visible = false;
                if (_overheadLabel != null) _overheadLabel.Visible = true;
            }

            _melee = GetNodeOrNull<MeleeCombat>("MeleeCombat");
            _throwing = GetNodeOrNull<ThrowingSystem>("ThrowingSystem");
            _healthSystem = GetNodeOrNull<HealthSystem>("HealthSystem");
            _footsteps = GetNodeOrNull<FootstepAudioController>("FootstepAudio");
            _fpAnimator = GetNodeOrNull<FirstPersonCombatAnimator>("CameraPivot/FirstPersonHands");
            _fpAnimator?.Bind(this, _melee);
            SetupFlashlightAudio();

            GameSettings.EnsureLoaded();
            ApplyUserSettings();
            GameSettings.SettingsChanged += ApplyUserSettings;

            _teamLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/TeamLabel");
            _healthBar = GetNodeOrNull<ProgressBar>("HUD/Margin/VBox/HealthBar");
            _healthLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/HealthLabel");
            _staminaBar = GetNodeOrNull<ProgressBar>("HUD/Margin/VBox/StaminaBar");
            _staminaLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/StaminaLabel");
            _combatStatusLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/CombatStatusLabel");
            _cerealStatusLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/CerealStatusLabel");

            if (_healthSystem != null)
            {
                _healthSystem.HealthChanged += OnHealthChanged;
                _healthSystem.Died += OnDied;
            }

            _collisionShape = GetNode<CollisionShape3D>("CollisionShape3D");
            if (_collisionShape != null && _collisionShape.Shape is CapsuleShape3D shape)
            {
                _capsuleShape = (CapsuleShape3D)shape.Duplicate();
                _collisionShape.Shape = _capsuleShape;
            }

            _mesh = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
            if (_mesh != null)
            {
                if (_mesh.Mesh is CapsuleMesh capMesh)
                {
                    _capsuleMesh = (CapsuleMesh)capMesh.Duplicate();
                    _mesh.Mesh = _capsuleMesh;
                }

                var originalMat = _mesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
                _mat = (StandardMaterial3D)originalMat.Duplicate();
                _mesh.MaterialOverride = _mat;
            }

            if (_healthBar != null)
            {
                var style = new StyleBoxFlat { BgColor = new Color(0.85f, 0.2f, 0.2f) };
                _healthBar.AddThemeStyleboxOverride("fill", style);
            }

            if (_staminaBar != null)
            {
                var style = new StyleBoxFlat { BgColor = new Color(0.2f, 0.85f, 0.3f) };
                _staminaBar.AddThemeStyleboxOverride("fill", style);
            }

            bool prevSuppress = _melee != null && _melee.SuppressSpawnBroadcast;
            if (_melee != null) _melee.SuppressSpawnBroadcast = true;
            if (GameSessionConfig.IsLobbyMatch)
            {
                _preserveVariantInApplyTeam = true;
                ApplyTeam(Team, teleportToSpawn: false);
                _preserveVariantInApplyTeam = false;
            }
            else
            {
                ApplyTeam(IsMultiplayerAuthority() ? GameSessionConfig.StartingTeam : Team, teleportToSpawn: false);
            }
            if (_melee != null) _melee.SuppressSpawnBroadcast = prevSuppress;
            UpdateCerealStatusLabel();
            UpdateOverheadLabel();

            if (!IsOnlinePeer || (Multiplayer.IsServer() && IsMultiplayerAuthority()))
            {
                _hasAuthoritativeSpawn = true;
                HasSyncedTransform = true;
                NetPosition = GlobalPosition;
                NetYaw = GlobalRotation.Y;
                NetCameraPitch = _cameraPivot != null ? _cameraPivot.Rotation.X : 0f;
                SyncedHorizSpeed = 0f;
                SyncedIsOnFloor = true;
                SyncedSpawnEpoch = _expectedSpawnEpoch;
                if (AssignedSpawnPosition == Vector3.Zero) AssignedSpawnPosition = GlobalPosition;
            }
            else
            {
                _hasAuthoritativeSpawn = false;
            }

            if (IsOnlinePeer && !Multiplayer.IsServer() && int.TryParse(Name, out int myPid))
            {
                NetworkManager.Instance?.CallDeferred(nameof(NetworkManager.RequestPlayerSnapshot), myPid);
            }
        }

        public override void _ExitTree()
        {
            ClearActiveRagdoll();
            GameSettings.SettingsChanged -= ApplyUserSettings;
        }

        private void ClearActiveRagdoll()
        {
            if (_activeRagdoll != null && IsInstanceValid(_activeRagdoll))
            {
                _activeRagdoll.QueueFree();
            }
            _activeRagdoll = null;
        }

        private void ApplyUserSettings()
        {
            _baseFov = GameSettings.Fov;
            _sprintFov = _baseFov + 12f;
            MouseSensitivity = GameSettings.MouseSensitivity;
        }

        public override void _Notification(int what)
        {
            // Release mouse smoothly when alt-tabbing between local test instances
            if (what == NotificationApplicationFocusOut && IsMultiplayerAuthority())
            {
                if (Input.MouseMode == Input.MouseModeEnum.Captured)
                {
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                }
            }
        }

        private bool IsOnlinePeer => NetworkManager.Instance != null && NetworkManager.Instance.IsOnline;

        private bool IsServerSender()
        {
            int sender = Multiplayer.GetRemoteSenderId();
            return sender == 0 || sender == 1;
        }

        public void RequestTeamSwitch(TeamRole role)
        {
            if (IsOnlinePeer)
            {
                RpcId(1, nameof(RpcRequestTeamSwitch), (int)role);
            }
            else
            {
                ApplyTeam(role, teleportToSpawn: false);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcRequestTeamSwitch(int roleInt)
        {
            if (!Multiplayer.IsServer()) return;
            TeamRole validated = roleInt == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid;
            if (IsOnlinePeer)
            {
                Rpc(nameof(RpcApplyTeam), (int)validated);
            }
            else
            {
                ApplyTeam(validated, teleportToSpawn: false);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcApplyTeam(int roleInt)
        {
            if (!IsServerSender()) return;
            ApplyTeam(roleInt == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid, teleportToSpawn: false);
        }

        public void ApplyTeamAndProfile(TeamRole newTeam, int variantOverride, string displayName, bool teleportToSpawn = false)
        {
            if (!string.IsNullOrEmpty(displayName))
            {
                DisplayName = displayName;
            }
            if (variantOverride >= 0)
            {
                CharacterVariant = variantOverride;
                _preserveVariantInApplyTeam = true;
            }
            ApplyTeam(newTeam, teleportToSpawn);
            _preserveVariantInApplyTeam = false;
            _lastAppliedVariant = CharacterVariant;
            UpdateOverheadLabel();
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcApplyTeamAndProfile(int roleInt, int variantInt, string displayName)
        {
            if (!IsServerSender()) return;
            TeamRole role = roleInt == (int)TeamRole.Guard ? TeamRole.Guard : TeamRole.Kid;
            ApplyTeamAndProfile(role, variantInt, displayName, teleportToSpawn: false);
        }

        public void BroadcastHealth(float current, float max)
        {
            if (_melee != null && _melee.SuppressSpawnBroadcast) return;
            if (IsOnlinePeer && Multiplayer.IsServer())
            {
                Rpc(nameof(RpcSyncHealth), current, max);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcSyncHealth(float current, float max)
        {
            if (!IsServerSender()) return;
            UpdateHealthUi(current, max);
        }

        public void BroadcastHidden(bool hidden)
        {
            if (IsOnlinePeer && Multiplayer.IsServer())
            {
                Rpc(nameof(RpcSyncHidden), hidden);
            }
            else
            {
                SetHidden(hidden);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcSyncHidden(bool hidden)
        {
            if (!IsServerSender()) return;
            SetHidden(hidden);
        }

        public void BroadcastRespawn(Vector3 pos)
        {
            if (Multiplayer.IsServer())
            {
                _serverSpawnEpoch++;
                AssignedSpawnPosition = pos;
            }

            if (IsOnlinePeer && Multiplayer.IsServer())
            {
                Rpc(nameof(RpcRespawnAt), pos, _serverSpawnEpoch);
            }
            else
            {
                RespawnAt(pos, _serverSpawnEpoch);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcRespawnAt(Vector3 pos, int epoch)
        {
            if (!IsServerSender()) return;
            RespawnAt(pos, epoch);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcSyncDeath(Vector3 deathImpulse)
        {
            if (!IsServerSender()) return;
            ApplyDeathVisuals(deathImpulse);
        }

        public void SendFullStateToPeer(long peerId)
        {
            if (!Multiplayer.IsServer()) return;
            RpcId(peerId, nameof(RpcApplyTeamAndProfile), (int)Team, CharacterVariant, DisplayName ?? "");
            if (_healthSystem != null)
            {
                RpcId(peerId, nameof(RpcSyncHealth), _healthSystem.CurrentHealth, _healthSystem.MaxHealth);
            }
            RpcId(peerId, nameof(RpcSyncHidden), IsHidden);
            RpcId(peerId, nameof(RpcSetFlashlight), FlashlightOn);
            if (IsDead)
            {
                RpcId(peerId, nameof(RpcSyncDeath), Vector3.Zero);
            }
            if (_serverSpawnEpoch > 0 && (MatchManager.IsInputFrozen || (peerId == GetMultiplayerAuthority() && SyncedSpawnEpoch < _serverSpawnEpoch)))
            {
                RpcId(peerId, nameof(RpcRespawnAt), AssignedSpawnPosition, _serverSpawnEpoch);
            }
        }

        private void SetupFlashlightAudio()
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                string path = "res://Assets/Audio/SFX/flashlight_toggle" + ext;
                if (ResourceLoader.Exists(path))
                {
                    _flashlightClickClip = ResourceLoader.Load<AudioStream>(path);
                    break;
                }
            }

            _flashlightAudio = new AudioStreamPlayer3D
            {
                Name = "FlashlightClickAudio",
                Stream = _flashlightClickClip,
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 9f,
                UnitSize = 1.8f,
                VolumeDb = -8f
            };
            if (_cameraPivot != null) _cameraPivot.AddChild(_flashlightAudio);
            else AddChild(_flashlightAudio);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcSetFlashlight(bool on)
        {
            bool changed = on != FlashlightOn;
            FlashlightOn = on;
            if (_guardFlashlight != null)
            {
                _guardFlashlight.Visible = on && Team == TeamRole.Guard && !IsDead;
            }
            if (changed && Team == TeamRole.Guard && !IsDead && _flashlightAudio != null && _flashlightClickClip != null
                && !string.Equals(DisplayServer.GetName(), "headless", System.StringComparison.OrdinalIgnoreCase))
            {
                _flashlightAudio.PitchScale = on ? 1.06f : 0.92f;
                _flashlightAudio.Play();
            }
        }

        public void ApplyTeam(TeamRole newTeam, bool teleportToSpawn = false)
        {
            ClearActiveRagdoll();
            if (_humanoidVisual != null) _humanoidVisual.Visible = true;

            if (Multiplayer.IsServer() && HasArtifact)
            {
                CarriedArtifact.Drop(GlobalPosition + Vector3.Up * 0.8f, this);
            }

            if (newTeam != TeamRole.Kid)
            {
                IsHidden = false;
                IsCrouchPressed = false;
            }

            Team = newTeam;
            if (IsMultiplayerAuthority() && !_preserveVariantInApplyTeam)
            {
                GameSessionConfig.StartingTeam = newTeam;
                CharacterVariant = newTeam == TeamRole.Kid
                    ? GameSessionConfig.PreferredKidVariant
                    : GameSessionConfig.PreferredGuardVariant;
            }
            _lastAppliedVariant = CharacterVariant;

            TeamPreset cfg = TeamConfig.Get(newTeam);
            _baseTeamColor = cfg.BaseColor;
            _standHeight = cfg.StandHeight;
            _crouchHeight = cfg.CrouchHeight;
            _walkSpeed = cfg.WalkSpeed;
            _sprintSpeed = cfg.SprintSpeed;
            _crouchSpeed = cfg.CrouchSpeed;
            _jumpVelocity = cfg.JumpVelocity;
            MaxStamina = cfg.MaxStamina;
            CurrentStamina = MaxStamina;
            StaminaRegenRate = cfg.StaminaRegenRate;
            SprintStaminaDrain = cfg.SprintStaminaDrain;

            if (_capsuleShape != null)
            {
                _capsuleShape.Radius = cfg.Radius;
                _capsuleShape.Height = _standHeight;
                if (_collisionShape != null)
                {
                    Vector3 pos = _collisionShape.Position;
                    pos.Y = _standHeight / 2.0f;
                    _collisionShape.Position = pos;
                }
            }

            if (_capsuleMesh != null && _mesh != null)
            {
                _capsuleMesh.Radius = cfg.Radius;
                _capsuleMesh.Height = _standHeight;
                Vector3 meshPos = _mesh.Position;
                meshPos.Y = _standHeight / 2.0f;
                _mesh.Position = meshPos;
            }

            _humanoidVisual?.ApplyTeamVisual(newTeam, _standHeight, CharacterVariant);
            if (IsMultiplayerAuthority())
            {
                _humanoidVisual?.ConfigureLocalFirstPersonBody(true);
                if (_fpAnimator != null)
                {
                    _fpAnimator.Visible = _hudVisible && !IsDead;
                }
            }
            _fpAnimator?.ApplyCharacterModel(newTeam, CharacterVariant, _standHeight, cfg.BaseColor);
            _airSpeedCap = _walkSpeed;

            if (_cameraPivot != null)
            {
                Vector3 camPos = _cameraPivot.Position;
                float eyeRatio = newTeam == TeamRole.Kid ? 0.72f : 0.80f;
                camPos.Y = _standHeight * eyeRatio;
                _cameraPivot.Position = camPos;
            }

            if (_overheadLabel != null)
            {
                Vector3 lp = _overheadLabel.Position;
                lp.Y = _standHeight + 0.45f;
                _overheadLabel.Position = lp;
            }

            _healthSystem?.ConfigureMaxHealth(cfg.MaxHealth, resetToFull: true);

            if (_melee != null)
            {
                _melee.LightDamage = cfg.LightDamage;
                _melee.HeavyDamage = cfg.HeavyDamage;
                _melee.ResetState();
            }

            if (_teamLabel != null && IsMultiplayerAuthority())
            {
                _teamLabel.Text = $"TEAM: {cfg.DisplayName}";
                _teamLabel.Modulate = cfg.BaseColor;
            }

            if (teleportToSpawn && MatchManager.Instance != null)
            {
                GlobalPosition = MatchManager.Instance.GetSpawnPosition(newTeam);
                Velocity = Vector3.Zero;
            }

            UpdateFlashlightVisibility();
            UpdateCerealStatusLabel();
            UpdateOverheadLabel();

            if (IsMultiplayerAuthority())
            {
                MatchManager.Instance?.OnLocalPlayerTeamChanged(newTeam);
            }
        }

        public void SetFlashlightActive(bool active)
        {
            FlashlightOn = active && Team == TeamRole.Guard && !IsDead;
            if (_guardFlashlight != null)
            {
                _guardFlashlight.Visible = FlashlightOn;
            }
        }

        private void UpdateFlashlightVisibility()
        {
            SetFlashlightActive(MatchManager.IsDarkPhase && Team == TeamRole.Guard && !IsDead);
        }

        public void RespawnAt(Vector3 pos) => RespawnAt(pos, _expectedSpawnEpoch);

        public void RespawnAt(Vector3 pos, int epoch)
        {
            _expectedSpawnEpoch = Mathf.Max(_expectedSpawnEpoch, epoch);
            AssignedSpawnPosition = pos;
            _hasAuthoritativeSpawn = true;
            _spawnFallbackTimer = 0f;
            _remoteSmoothSpeed = 0f;

            ClearActiveRagdoll();
            IsDead = false;
            IsLocked = MatchManager.IsInputFrozen;
            IsHidden = false;
            LastDamageImpulse = Vector3.Zero;
            _visibilityProgress = 1f;
            Velocity = Vector3.Zero;
            GlobalPosition = pos;
            NetPosition = pos;
            SyncedHorizSpeed = 0f;
            SyncedIsOnFloor = true;
            if (IsMultiplayerAuthority())
            {
                SyncedSpawnEpoch = _expectedSpawnEpoch;
                HasSyncedTransform = true;
            }
            ResetPhysicsInterpolation();

            _healthSystem?.ResetHealth();
            CurrentStamina = MaxStamina;
            _airSpeedCap = _walkSpeed;
            _melee?.ResetState();
            _throwing?.CancelCharging();

            _collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
            if (_mesh != null)
            {
                _mesh.Visible = true;
                _mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            }
            if (_humanoidVisual != null) _humanoidVisual.Visible = true;
            _humanoidVisual?.ResetToAlive();
            _humanoidVisual?.SetAppearance(_baseTeamColor, 1f, true);
            if (IsMultiplayerAuthority())
            {
                SecurityTerminal.ExitAllLocalFeeds(restorePlayerControl: true);
                SpectatorCameraController.Instance?.StopSpectating(restorePlayerCamera: true);
                if (_camera != null) _camera.Current = true;
                if (_fpAnimator != null) _fpAnimator.Visible = _hudVisible;
                SetHudVisible(true);
                if (!MatchManager.IsInputFrozen && !PauseMenu.IsOpen)
                {
                    IsLocked = false;
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
            }
            _lastVisualPos = pos;

            UpdateFlashlightVisibility();
            UpdateCerealStatusLabel();
            UpdateOverheadLabel();
            RefreshHeldCerealVisual();
        }

        public void SetHudVisible(bool visible)
        {
            _hudVisible = visible;
            if (IsMultiplayerAuthority())
            {
                if (_hudLayer != null) _hudLayer.Visible = visible;
                if (_fpAnimator != null) _fpAnimator.Visible = visible && !IsDead;
                RefreshHeldCerealVisual();
            }
        }

        public void SetHidden(bool hidden)
        {
            IsHidden = hidden;
        }

        public void SetCarriedArtifact(Artifact artifact)
        {
            CarriedArtifact = artifact;
            UpdateCerealStatusLabel();
            RefreshHeldCerealVisual();
        }

        private void RefreshHeldCerealVisual(float remoteVisAlpha = 1f)
        {
            if (_heldCerealVisual == null || !IsInstanceValid(_heldCerealVisual)) return;
            bool show = HasArtifact && !IsDead && (IsMultiplayerAuthority() ? _hudVisible : remoteVisAlpha > 0.15f);
            _heldCerealVisual.Visible = show;
        }

        private static void DisableShadowCastingRecursive(Node node)
        {
            if (node == null) return;
            if (node is MeshInstance3D mesh)
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            foreach (Node child in node.GetChildren())
            {
                DisableShadowCastingRecursive(child);
            }
        }

        private void UpdateOverheadLabel(float alpha = 1f)
        {
            if (_overheadLabel == null || IsMultiplayerAuthority()) return;
            TeamPreset cfg = TeamConfig.Get(Team);
            float cur = _healthSystem != null ? _healthSystem.CurrentHealth : cfg.MaxHealth;
            float max = _healthSystem != null ? _healthSystem.MaxHealth : cfg.MaxHealth;
            string prefix = !string.IsNullOrEmpty(DisplayName) ? $"{DisplayName} " : "";
            _overheadLabel.Text = $"{prefix}[{cfg.DisplayName}] {Mathf.RoundToInt(cur)}/{Mathf.RoundToInt(max)}";
            _overheadLabel.Modulate = new Color(cfg.BaseColor.R, cfg.BaseColor.G, cfg.BaseColor.B, alpha);
            _overheadLabel.OutlineModulate = new Color(0f, 0f, 0f, alpha);
            _overheadLabel.Visible = !IsDead && alpha > 0.01f;
        }

        private void UpdateCerealStatusLabel()
        {
            if (_cerealStatusLabel == null || !IsMultiplayerAuthority()) return;

            if (Team == TeamRole.Guard)
            {
                if (HasArtifact)
                {
                    _cerealStatusLabel.Text = "Cereal: SECURING! Hold for 10s to win! (Watch out for Heavy hits & Parries!)";
                    _cerealStatusLabel.Modulate = new Color(1f, 0.85f, 0.2f);
                }
                else
                {
                    _cerealStatusLabel.Text = "Cereal: GUARD (Grab or intercept the box & hold for 10s to win!)";
                    _cerealStatusLabel.Modulate = new Color(0.45f, 0.78f, 1f);
                }
            }
            else if (HasArtifact)
            {
                _cerealStatusLabel.Text = "Cereal: CARRYING [Hold RMB to Throw / Bring to EXIT — Watch out for Heavy hits & Parries!]";
                _cerealStatusLabel.Modulate = new Color(1f, 0.6f, 0.15f);
            }
            else
            {
                _cerealStatusLabel.Text = "Cereal: None (Walk into box to pick up)";
                _cerealStatusLabel.Modulate = new Color(0.75f, 0.75f, 0.8f);
            }
        }

        private void UpdateCombatStatusLabel()
        {
            if (_combatStatusLabel == null || _melee == null || !IsMultiplayerAuthority()) return;

            if (_melee.IsStunned)
            {
                _combatStatusLabel.Text = $"Combat: STUNNED ({_melee.StunRemaining:F1}s)";
                _combatStatusLabel.Modulate = new Color(1f, 1f, 0.2f);
            }
            else if (_melee.IsParrying)
            {
                _combatStatusLabel.Text = "Combat: PARRYING!";
                _combatStatusLabel.Modulate = new Color(0.2f, 0.85f, 1f);
            }
            else if (_melee.IsWindingUp)
            {
                _combatStatusLabel.Text = "Combat: HEAVY WIND-UP!";
                _combatStatusLabel.Modulate = new Color(1f, 0.25f, 0.25f);
            }
            else if (_melee.IsLightAttacking)
            {
                _combatStatusLabel.Text = "Combat: LIGHT ATTACK";
                _combatStatusLabel.Modulate = new Color(1f, 0.6f, 0.15f);
            }
            else if (_melee.ParryCooldownRemaining > 0.05f)
            {
                _combatStatusLabel.Text = $"Combat: Parry Cooldown ({_melee.ParryCooldownRemaining:F1}s)";
                _combatStatusLabel.Modulate = new Color(1f, 0.75f, 0.2f);
            }
            else
            {
                _combatStatusLabel.Text = "Combat: Ready (Tap LMB=Light | Hold LMB=Heavy | F=Parry)";
                _combatStatusLabel.Modulate = new Color(0.85f, 0.85f, 0.9f);
            }
        }

        private void OnHealthChanged(float current, float max)
        {
            UpdateHealthUi(current, max);
        }

        private void UpdateHealthUi(float current, float max)
        {
            if (IsMultiplayerAuthority())
            {
                if (_healthBar != null)
                {
                    _healthBar.MaxValue = max;
                    _healthBar.Value = current;
                }
                if (_healthLabel != null)
                {
                    _healthLabel.Text = $"Health: {Mathf.RoundToInt(current)}/{Mathf.RoundToInt(max)}";
                }
            }
            UpdateOverheadLabel();
        }

        private void OnDied()
        {
            if (!Multiplayer.IsServer()) return;

            bool wasCarrying = HasArtifact;
            if (wasCarrying)
            {
                CarriedArtifact.Drop(GlobalPosition + Vector3.Up * 0.9f, this);
            }

            Vector3 impulse = LastDamageImpulse.LengthSquared() > 0.1f
                ? LastDamageImpulse
                : (GlobalTransform.Basis.Z * 2.4f + Vector3.Up * 1.6f);
            LastDamageImpulse = Vector3.Zero;

            if (IsOnlinePeer)
            {
                Rpc(nameof(RpcSyncDeath), impulse);
            }
            else
            {
                ApplyDeathVisuals(impulse);
            }

            MatchManager.Instance?.OnCharacterDied(this, wasCarrying);
        }

        private void ApplyDeathVisuals(Vector3 deathImpulse)
        {
            bool alreadyDead = IsDead;
            IsDead = true;
            IsLocked = true;
            IsHidden = false;
            _throwing?.CancelCharging();
            _collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
            if (_mesh != null) _mesh.Visible = false;
            if (_humanoidVisual != null) _humanoidVisual.Visible = false;
            if (_fpAnimator != null) _fpAnimator.Visible = false;
            if (_overheadLabel != null) _overheadLabel.Visible = false;
            if (_guardFlashlight != null) _guardFlashlight.Visible = false;
            RefreshHeldCerealVisual();

            if (!alreadyDead && IsInsideTree())
            {
                ClearActiveRagdoll();
                _activeRagdoll = CharacterRagdoll.SpawnForPlayer(this, deathImpulse);
            }
        }

        public override void _Input(InputEvent @event)
        {
            if (!IsMultiplayerAuthority() || IsLocked || IsDead || PauseMenu.IsOpen || MatchManager.IsInputFrozen) return;

            if (@event is InputEventMouseMotion mouseMotion && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                RotateY(-mouseMotion.Relative.X * MouseSensitivity);
                if (_cameraPivot != null)
                {
                    _cameraPivot.RotateX(-mouseMotion.Relative.Y * MouseSensitivity);

                    Vector3 cameraRotation = _cameraPivot.Rotation;
                    cameraRotation.X = Mathf.Clamp(cameraRotation.X, Mathf.DegToRad(-80), Mathf.DegToRad(80));
                    _cameraPivot.Rotation = cameraRotation;
                }
            }

            if (@event is InputEventMouseButton mouseBtn)
            {
                if (Input.MouseMode == Input.MouseModeEnum.Visible && mouseBtn.Pressed && mouseBtn.ButtonIndex == MouseButton.Left)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
            }
        }

        public void UpdateStamina(bool isOnFloor, bool jumpedThisFrame, bool isSprintingOnGround, float dt)
        {
            if (isOnFloor && !jumpedThisFrame && !isSprintingOnGround)
            {
                CurrentStamina += StaminaRegenRate * dt;
            }
            CurrentStamina = Mathf.Clamp(CurrentStamina, 0f, MaxStamina);
        }

        private void PublishSyncedNetworkState()
        {
            if (!_hasAuthoritativeSpawn) return;
            NetPosition = GlobalPosition;
            NetYaw = GlobalRotation.Y;
            NetCameraPitch = _cameraPivot != null ? _cameraPivot.Rotation.X : 0f;
            SyncedHorizSpeed = IsDead ? 0f : new Vector2(Velocity.X, Velocity.Z).Length();
            SyncedIsOnFloor = IsDead || IsOnFloor();
            SyncedSpawnEpoch = _expectedSpawnEpoch;
            HasSyncedTransform = true;
        }

        public override void _Process(double delta)
        {
            if (!IsDead && !IsMultiplayerAuthority() && HasArtifact && _heldCerealVisual != null && _heldCerealVisual.Visible
                && _humanoidVisual != null && _humanoidVisual.TryGetHeldCerealGlobalTransform(out Transform3D hx))
            {
                float s = Team == TeamRole.Kid ? 0.94f : 1.12f;
                _heldCerealVisual.GlobalTransform = new Transform3D(hx.Basis.Scaled(Vector3.One * s), hx.Origin);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;

            if (!IsMultiplayerAuthority())
            {
                if (HasSyncedTransform && SyncedSpawnEpoch >= _expectedSpawnEpoch)
                {
                    float dist = GlobalPosition.DistanceTo(NetPosition);
                    if (dist > 4.5f)
                    {
                        GlobalPosition = NetPosition;
                        Vector3 r = Rotation;
                        r.Y = NetYaw;
                        Rotation = r;
                        if (_cameraPivot != null)
                        {
                            Vector3 cr = _cameraPivot.Rotation;
                            cr.X = Mathf.Clamp(NetCameraPitch, -1.45f, 1.45f);
                            _cameraPivot.Rotation = cr;
                        }
                        ResetPhysicsInterpolation();
                    }
                    else
                    {
                        float posAlpha = 1f - Mathf.Exp(-18f * dt);
                        float rotAlpha = 1f - Mathf.Exp(-20f * dt);
                        GlobalPosition = GlobalPosition.Lerp(NetPosition, posAlpha);
                        Vector3 r = Rotation;
                        r.Y = Mathf.LerpAngle(r.Y, NetYaw, rotAlpha);
                        Rotation = r;
                        if (_cameraPivot != null)
                        {
                            Vector3 cr = _cameraPivot.Rotation;
                            cr.X = Mathf.LerpAngle(cr.X, Mathf.Clamp(NetCameraPitch, -1.45f, 1.45f), rotAlpha);
                            _cameraPivot.Rotation = cr;
                        }
                    }

                    float targetSpeed = IsDead ? 0f : SyncedHorizSpeed;
                    _remoteSmoothSpeed = Mathf.Lerp(_remoteSmoothSpeed, targetSpeed, 1f - Mathf.Exp(-16f * dt));
                    if (_remoteSmoothSpeed < 0.08f && targetSpeed < 0.08f) _remoteSmoothSpeed = 0f;
                }
                else
                {
                    _remoteSmoothSpeed = 0f;
                }
            }

            if (_lastAppliedVariant != CharacterVariant)
            {
                _lastAppliedVariant = CharacterVariant;
                _humanoidVisual?.ApplyTeamVisual(Team, _standHeight, CharacterVariant);
                if (IsMultiplayerAuthority())
                {
                    _humanoidVisual?.ConfigureLocalFirstPersonBody(true);
                    _fpAnimator?.ApplyCharacterModel(Team, CharacterVariant, _standHeight, _baseTeamColor);
                }
            }

            // Crouch visuals for everyone (Kids ONLY — Guards cannot crouch)
            if (Team != TeamRole.Kid) IsCrouchPressed = false;
            float targetHeight = (Team == TeamRole.Kid && IsCrouchPressed) ? _crouchHeight : _standHeight;
            if (_capsuleShape != null)
            {
                _capsuleShape.Height = Mathf.MoveToward(_capsuleShape.Height, targetHeight, 8f * dt);

                if (_collisionShape != null)
                {
                    Vector3 pos = _collisionShape.Position;
                    pos.Y = _capsuleShape.Height / 2.0f;
                    _collisionShape.Position = pos;
                }

                if (_capsuleMesh != null && _mesh != null)
                {
                    _capsuleMesh.Height = _capsuleShape.Height;
                    Vector3 meshPos = _mesh.Position;
                    meshPos.Y = _capsuleShape.Height / 2.0f;
                    _mesh.Position = meshPos;
                }

                if (_cameraPivot != null)
                {
                    Vector3 camPos = _cameraPivot.Position;
                    float eyeRatio = Team == TeamRole.Kid ? 0.72f : 0.80f;
                    camPos.Y = _capsuleShape.Height * eyeRatio;
                    _cameraPivot.Position = camPos;
                }
            }

            // Visual combat indicators and smooth hide-spot fade based on synced state
            bool isStunned = _melee != null && _melee.IsStunned;
            float targetVis = (!IsMultiplayerAuthority() && IsHidden) ? 0f : 1f;
            float fadeRate = 1f / Mathf.Max(HideFadeDuration, 0.05f);
            _visibilityProgress = Mathf.MoveToward(_visibilityProgress, targetVis, dt * fadeRate);
            float visAlpha = _visibilityProgress * _visibilityProgress * (3f - 2f * _visibilityProgress);

            if (!IsDead && _melee != null)
            {
                Color combatColor = _baseTeamColor;
                if (_melee.IsStunned) combatColor = new Color(1f, 1f, 0f);
                else if (_melee.IsParrying) combatColor = new Color(0f, 0.3f, 1f);
                else if (_melee.IsWindingUp) combatColor = new Color(1f, 0f, 0f);
                else if (_melee.IsLightAttacking) combatColor = new Color(1f, 0.65f, 0.1f);

                if (_mat != null)
                {
                    _mat.Transparency = visAlpha < 0.995f
                        ? BaseMaterial3D.TransparencyEnum.Alpha
                        : BaseMaterial3D.TransparencyEnum.Disabled;
                    _mat.AlbedoColor = new Color(combatColor.R, combatColor.G, combatColor.B, visAlpha);
                }

                float animHorizSpeed = IsMultiplayerAuthority()
                    ? new Vector2(Velocity.X, Velocity.Z).Length()
                    : _remoteSmoothSpeed;
                bool animOnFloor = IsMultiplayerAuthority()
                    ? IsOnFloor()
                    : (HasSyncedTransform && SyncedSpawnEpoch >= _expectedSpawnEpoch ? SyncedIsOnFloor : true);
                _lastVisualPos = GlobalPosition;

                _humanoidVisual?.SetAppearance(combatColor, IsMultiplayerAuthority() ? 1f : visAlpha, visible: true);
                _humanoidVisual?.SetActionState(IsPointing, HasArtifact, _cameraPivot != null ? _cameraPivot.Rotation.X : 0f, _melee);
                _humanoidVisual?.UpdateTorsoTurnInPlace(GlobalRotation.Y, animHorizSpeed, dt);
                _humanoidVisual?.UpdateAnimation(
                    animHorizSpeed,
                    animOnFloor,
                    IsCrouchPressed,
                    IsSprintPressed,
                    _melee,
                    isDead: false,
                    dtOverride: dt);
            }

            if (!IsDead && !IsMultiplayerAuthority())
            {
                if (_mesh != null)
                {
                    _mesh.Visible = visAlpha > 0.01f;
                    _mesh.CastShadow = visAlpha > 0.35f
                        ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off;
                }
                UpdateOverheadLabel(visAlpha);
                RefreshHeldCerealVisual(visAlpha);
            }

            if (!IsMultiplayerAuthority()) return;

            if (IsOnlinePeer && !Multiplayer.IsServer() && !_hasAuthoritativeSpawn)
            {
                _spawnFallbackTimer += dt;
                if (_spawnFallbackTimer < 3.5f) return;
                _hasAuthoritativeSpawn = true;
                HasSyncedTransform = true;
                NetPosition = GlobalPosition;
            }

            UpdateCombatStatusLabel();
            UpdateCerealStatusLabel();

            if (IsDead)
            {
                PublishSyncedNetworkState();
                return;
            }

            if (IsLocked || PauseMenu.IsOpen || MatchManager.IsInputFrozen)
            {
                if (!IsOnFloor()) Velocity += GetGravity() * GravityMultiplier * dt;
                else Velocity = new Vector3(0, Velocity.Y, 0);
                MoveAndSlide();
                PublishSyncedNetworkState();
                return;
            }

            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Velocity = new Vector3(0, Velocity.Y, 0);
                PublishSyncedNetworkState();
                return;
            }

            bool isOnFloor = IsOnFloor();

            MoveInput = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
            IsSprintPressed = Input.IsActionPressed("sprint");
            IsCrouchPressed = Team == TeamRole.Kid && Input.IsActionPressed("crouch");

            Vector3 direction = (Transform.Basis * new Vector3(MoveInput.X, 0, MoveInput.Y)).Normalized();

            Vector3 newVelocity = Velocity;
            float speed = _walkSpeed;
            bool jumpedThisFrame = false;

            if (isOnFloor)
            {
                if (isStunned) speed = 0f;
                else if (IsCrouchPressed) speed = _crouchSpeed;
                else if (IsSprintPressed && CurrentStamina > 0f) speed = _sprintSpeed;

                if (direction != Vector3.Zero && !isStunned)
                {
                    newVelocity.X = direction.X * speed;
                    newVelocity.Z = direction.Z * speed;

                    if (IsSprintPressed && !IsCrouchPressed)
                    {
                        CurrentStamina -= SprintStaminaDrain * dt;
                    }
                }
                else
                {
                    newVelocity.X = Mathf.MoveToward(Velocity.X, 0f, speed);
                    newVelocity.Z = Mathf.MoveToward(Velocity.Z, 0f, speed);
                    if (!jumpedThisFrame) newVelocity.Y = 0f;
                }

                _airSpeedCap = Mathf.Max(_walkSpeed, new Vector2(newVelocity.X, newVelocity.Z).Length());

                if (Input.IsActionJustPressed("jump") && !IsCrouchPressed && !isStunned && CurrentStamina >= 10f)
                {
                    newVelocity.Y = _jumpVelocity;
                    CurrentStamina -= 10f;
                    jumpedThisFrame = true;
                    _airSpeedCap = Mathf.Max(_walkSpeed, new Vector2(newVelocity.X, newVelocity.Z).Length());
                    _camOffsetY += 0.035f * GameSettings.CameraShakeScale;
                    _camPitchKick += 0.018f * GameSettings.CameraShakeScale;
                    _footsteps?.NotifyJump();
                }
            }
            else
            {
                // Heavier gravity for a snappy, non-floaty jump arc
                newVelocity.Y += GetGravity().Y * GravityMultiplier * dt;

                // Preserve horizontal run-jump momentum while allowing responsive air steering
                float airTargetSpeed = isStunned ? 0f : Mathf.Max(_walkSpeed, _airSpeedCap);
                Vector2 horizVel = new(newVelocity.X, newVelocity.Z);

                if (direction != Vector3.Zero && !isStunned)
                {
                    Vector2 targetHoriz = new Vector2(direction.X, direction.Z) * airTargetSpeed;
                    horizVel = horizVel.MoveToward(targetHoriz, airTargetSpeed * AirControlRate * dt);
                }
                else
                {
                    horizVel = horizVel.MoveToward(Vector2.Zero, _walkSpeed * 0.45f * dt);
                }

                newVelocity.X = horizVel.X;
                newVelocity.Z = horizVel.Y;
            }

            bool isSprintingOnGround = isOnFloor && IsSprintPressed && direction != Vector3.Zero && !IsCrouchPressed;
            UpdateStamina(isOnFloor, jumpedThisFrame, isSprintingOnGround, dt);

            Velocity = newVelocity;

            if (_camera != null)
            {
                float curHorizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
                bool fastFov = (isOnFloor && IsSprintPressed && direction != Vector3.Zero && CurrentStamina > 0f && !IsCrouchPressed)
                    || (!isOnFloor && curHorizSpeed > _walkSpeed + 0.6f);
                float targetFov = fastFov ? _sprintFov : _baseFov;
                _camera.Fov = Mathf.Lerp(_camera.Fov, targetFov, 10f * dt);
            }

            if (_staminaBar != null)
            {
                _staminaBar.MaxValue = MaxStamina;
                _staminaBar.Value = CurrentStamina;
            }
            if (_staminaLabel != null)
            {
                _staminaLabel.Text = $"Stamina: {Mathf.RoundToInt(CurrentStamina)}/{Mathf.RoundToInt(MaxStamina)}";
            }

            MoveAndSlide();

            bool landedThisFrame = !_wasOnFloor && IsOnFloor();
            if (landedThisFrame)
            {
                float impact = Mathf.Abs(_prevAirVelY);
                if (impact > 2.2f)
                {
                    float kick = Mathf.Clamp(impact / 14f, 0.25f, 1.0f) * GameSettings.CameraShakeScale;
                    _camOffsetY -= Mathf.Lerp(0.04f, 0.11f, kick);
                    _camPitchKick -= 0.025f * kick;
                    _footsteps?.NotifyLand(impact);
                }
            }
            _wasOnFloor = IsOnFloor();
            if (!IsOnFloor()) _prevAirVelY = Velocity.Y;
            else _prevAirVelY = 0f;

            UpdateCameraMotion(dt, IsOnFloor(), IsSprintPressed && !IsCrouchPressed && CurrentStamina > 0f, IsCrouchPressed, new Vector2(Velocity.X, Velocity.Z).Length());

            bool isOnline = IsOnlinePeer;

            // Guard flashlight toggle with [T]
            if (Team == TeamRole.Guard && Input.IsActionJustPressed("toggle_flashlight"))
            {
                bool nextOn = !FlashlightOn;
                if (isOnline) Rpc(nameof(RpcSetFlashlight), nextOn);
                else RpcSetFlashlight(nextOn);
            }

            // Right-click pointing when empty-handed
            bool canPoint = !HasArtifact && !isStunned && !IsDead && (_melee == null || (!_melee.IsWindingUp && !_melee.IsParrying));
            IsPointing = canPoint && Input.IsActionPressed("throw");

            if (_melee != null)
            {
                if (!isStunned)
                {
                    if (Input.IsActionJustPressed("attack"))
                    {
                        if (isOnline) _melee.RpcId(1, nameof(_melee.RpcBeginAttackInput));
                        else _melee.RpcBeginAttackInput();
                    }
                    if (Input.IsActionJustPressed("parry"))
                    {
                        if (isOnline) _melee.RpcId(1, nameof(_melee.RpcParry));
                        else _melee.RpcParry();
                    }
                }

                if (Input.IsActionJustReleased("attack"))
                {
                    if (isOnline) _melee.RpcId(1, nameof(_melee.RpcReleaseAttackInput));
                    else _melee.RpcReleaseAttackInput();
                }
            }

            if (_throwing != null)
            {
                if (isStunned || !HasArtifact)
                {
                    _throwing.CancelCharging();
                }
                else
                {
                    if (Input.IsActionJustPressed("throw"))
                    {
                        _throwing.StartCharging();
                    }
                    if (Input.IsActionJustReleased("throw") && _throwing.IsCharging && HasArtifact)
                    {
                        float charge = _throwing.GetCurrentChargeRatio();
                        if (isOnline)
                        {
                            _throwing.RpcId(1, nameof(_throwing.RpcExecuteThrow), charge, _cameraPivot.GlobalTransform.Basis.Z, _cameraPivot.GlobalTransform.Basis.X, _throwing.ThrowOrigin.GlobalPosition);
                        }
                        else
                        {
                            _throwing.RpcExecuteThrow(charge, _cameraPivot.GlobalTransform.Basis.Z, _cameraPivot.GlobalTransform.Basis.X, _throwing.ThrowOrigin.GlobalPosition);
                        }
                        _throwing.CancelCharging();
                    }
                }
            }

            PublishSyncedNetworkState();
        }

        private void UpdateCameraMotion(float dt, bool onFloor, bool isSprinting, bool isCrouching, float horizSpeed)
        {
            if (_camera == null) return;

            float shakeScale = GameSettings.CameraShakeScale;
            float targetBobX = 0f;
            float targetBobY = 0f;

            if (onFloor && horizSpeed > 0.25f && shakeScale > 0.01f)
            {
                float freq = isCrouching ? 5.0f : (isSprinting && horizSpeed > 4.5f ? 11.0f : 7.2f);
                float ampY = (isCrouching ? 0.008f : (isSprinting && horizSpeed > 4.5f ? 0.035f : 0.015f)) * shakeScale;
                float ampX = (isCrouching ? 0.004f : (isSprinting && horizSpeed > 4.5f ? 0.016f : 0.007f)) * shakeScale;
                _camBobPhase += dt * freq;
                targetBobY = Mathf.Sin(_camBobPhase) * ampY;
                targetBobX = Mathf.Cos(_camBobPhase * 0.5f) * ampX;
            }
            else
            {
                _camBobPhase = 0f;
            }

            _camOffsetY = Mathf.Lerp(_camOffsetY, 0f, Mathf.Clamp(dt * 12f, 0f, 1f));
            _camPitchKick = Mathf.Lerp(_camPitchKick, 0f, Mathf.Clamp(dt * 10f, 0f, 1f));

            Vector3 targetPos = new(targetBobX, targetBobY + _camOffsetY, 0f);
            _camera.Position = _camera.Position.Lerp(targetPos, Mathf.Clamp(dt * 16f, 0f, 1f));
            bool stunned = _melee != null && _melee.IsStunned;
            float targetRoll = stunned ? Mathf.Sin(Time.GetTicksMsec() * 0.007f) * 0.045f : 0f;
            float curRoll = Mathf.Lerp(_camera.Rotation.Z, targetRoll, Mathf.Clamp(dt * 10f, 0f, 1f));
            _camera.Rotation = new Vector3(_camPitchKick, 0f, curRoll);
        }
    }
}
