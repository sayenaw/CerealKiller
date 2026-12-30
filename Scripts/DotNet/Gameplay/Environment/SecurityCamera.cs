using Godot;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Multiplayer;
using Gameplay.Teams;

namespace Gameplay.Environment
{
    public partial class SecurityCamera : Node3D
    {
        [Export] public float IdleRotationSpeed = 12f;
        [Export] public float ManualRotationSpeed = 42f;
        [Export] public float PauseAtEndsDuration = 2.6f;
        [Export] public float MaxRotation = 45f;
        [Export] public float VisionConeAngle = 42f;
        [Export] public float VisionRange = 18f;
        [Export] public float DoorControlRange = 28f;
        [Export] public float CameraFov = 105f;
        [Export] public bool AutoCloseOnDetect = false;
        [Export] public HackableDoor LinkedDoor;
        [Export] public string CameraName = "CAM-01";

        public bool IsManuallyControlled = false;
        public long ActiveControllerPeerId { get; private set; } = 0;
        public bool IsAnyPeerViewing => IsManuallyControlled || ActiveControllerPeerId != 0;
        public float CurrentYawDegrees => _currentRotation;
        public bool IsAlerted { get; private set; } = false;

        private readonly HashSet<long> _serverViewers = new();
        private float _netTargetRotation = 0f;
        private float _lastSentYaw = float.NaN;
        private float _netSyncTimer = 0f;
        private float _viewerPruneTimer = 0f;
        private bool _hasNetState = false;

        private Node3D _cameraHead;
        private SpotLight3D _visionCone;
        private Camera3D _subCamera;
        private StandardMaterial3D _ledMat;
        private OmniLight3D _ledLight;
        private float _currentRotation = 0f;
        private float _endPauseTimer = 0f;
        private float _ledTime = 0f;
        private int _direction = 1;

        public override void _Ready()
        {
            AddToGroup("SecurityCameras");
            _cameraHead = GetNodeOrNull<Node3D>("Head");
            _visionCone = GetNodeOrNull<SpotLight3D>("Head/VisionCone");
            _subCamera = GetNodeOrNull<Camera3D>("Head/Camera3D");
            var ledMesh = GetNodeOrNull<MeshInstance3D>("Head/StatusLedMesh");
            if (ledMesh != null)
            {
                var baseMat = ledMesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
                _ledMat = (StandardMaterial3D)baseMat.Duplicate();
                ledMesh.MaterialOverride = _ledMat;
            }
            _ledLight = GetNodeOrNull<OmniLight3D>("Head/StatusLedLight");

            if (_visionCone != null)
            {
                _visionCone.SpotAngle = VisionConeAngle;
                _visionCone.SpotRange = VisionRange;
                _visionCone.LightEnergy = 4.5f;
                _visionCone.SpotAttenuation = 0.75f;
                _visionCone.LightColor = new Color(0.88f, 0.96f, 1.0f);
                _visionCone.ShadowEnabled = true;
                _visionCone.ShadowBias = 0.05f;
            }
            if (_subCamera != null)
            {
                _subCamera.Fov = CameraFov;
                _subCamera.Current = false;
                _subCamera.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
            }

            CallDeferred(nameof(EnsureUniqueCameraName));
        }

        private void EnsureUniqueCameraName()
        {
            if (!IsInsideTree()) return;
            var cams = GetTree().GetNodesInGroup("SecurityCameras");
            int duplicateIndex = 0;
            bool hasDuplicate = false;
            var seenNames = new HashSet<string>();

            // Deterministic ordering by node path so duplicated cameras always get clean unique labels
            var ordered = new List<SecurityCamera>();
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i] is SecurityCamera sc && IsInstanceValid(sc)) ordered.Add(sc);
            }
            ordered.Sort((a, b) => string.CompareOrdinal(a.GetPath().ToString(), b.GetPath().ToString()));

            for (int i = 0; i < ordered.Count; i++)
            {
                SecurityCamera sc = ordered[i];
                if (sc == this) duplicateIndex = i;
                if (!seenNames.Add(sc.CameraName))
                {
                    hasDuplicate = true;
                }
            }

            if (hasDuplicate)
            {
                // Keep first camera's label if unique, otherwise number cleanly CAM-01, CAM-02, ...
                var used = new HashSet<string>();
                for (int i = 0; i < ordered.Count; i++)
                {
                    if (ordered[i] == this && used.Contains(CameraName))
                    {
                        CameraName = $"CAM-{duplicateIndex + 1:00}";
                        break;
                    }
                    used.Add(ordered[i].CameraName);
                }
            }
        }

        public Camera3D GetSubCamera() => _subCamera;

        public void ResetPanAngle()
        {
            _currentRotation = 0f;
            _endPauseTimer = 0f;
            if (_cameraHead != null)
            {
                Vector3 r = _cameraHead.RotationDegrees;
                r.Y = 0f;
                _cameraHead.RotationDegrees = r;
            }
        }

        public HackableDoor GetVisibleDoor()
        {
            if (_subCamera == null || !IsInsideTree()) return null;

            var doors = GetTree().GetNodesInGroup("HackableDoors");
            if (doors.Count == 0) return null;

            var spaceState = GetWorld3D().DirectSpaceState;
            Vector3 eyePos = _subCamera.GlobalPosition;
            HackableDoor closest = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < doors.Count; i++)
            {
                if (doors[i] is not HackableDoor door || !IsInstanceValid(door)) continue;

                Vector3 center = door.GlobalPosition + Vector3.Up * 1.5f;
                float distSq = eyePos.DistanceSquaredTo(center);
                if (distSq > DoorControlRange * DoorControlRange || distSq >= bestDistSq) continue;

                Vector3 right = door.GlobalTransform.Basis.X.Normalized();
                Vector3[] samples =
                {
                    center,
                    door.GlobalPosition + Vector3.Up * 2.3f,
                    center - right * 0.85f,
                    center + right * 0.85f
                };

                bool visible = false;
                for (int s = 0; s < samples.Length; s++)
                {
                    Vector3 pt = samples[s];
                    if (!_subCamera.IsPositionInFrustum(pt)) continue;

                    var query = PhysicsRayQueryParameters3D.Create(eyePos, pt);
                    query.CollideWithBodies = true;
                    query.CollideWithAreas = false;
                    var result = spaceState.IntersectRay(query);
                    if (result.Count == 0)
                    {
                        visible = true;
                        break;
                    }

                    if (result["collider"].AsGodotObject() is Node hitNode && IsDescendantOf(hitNode, door))
                    {
                        visible = true;
                        break;
                    }
                }

                if (visible)
                {
                    bestDistSq = distSq;
                    closest = door;
                }
            }

            return closest;
        }

        private static bool IsDescendantOf(Node candidate, Node ancestor)
        {
            Node cur = candidate;
            while (cur != null)
            {
                if (cur == ancestor) return true;
                cur = cur.GetParent();
            }
            return false;
        }

        public void SetLocalViewerActive(bool active)
        {
            IsManuallyControlled = active;
            _endPauseTimer = 0f;
            _lastSentYaw = _currentRotation;

            bool online = NetworkManager.Instance != null && NetworkManager.Instance.IsOnline;
            if (online)
            {
                RpcId(1, nameof(RpcSetCameraViewer), active, _currentRotation);
            }
            else
            {
                ActiveControllerPeerId = active ? 1L : 0L;
            }
        }

        public void ResetViewers()
        {
            _serverViewers.Clear();
            IsManuallyControlled = false;
            ActiveControllerPeerId = 0;
            _endPauseTimer = 0f;
            if (Multiplayer.IsServer() && NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
            }
        }

        public void SendStateToPeer(long peerId)
        {
            if (!Multiplayer.IsServer()) return;
            RpcId(peerId, nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
        }

        private long GetRemainingViewerOrZero()
        {
            foreach (long id in _serverViewers)
            {
                return id;
            }
            return 0L;
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcSetCameraViewer(bool viewing, float angleDeg)
        {
            if (!Multiplayer.IsServer()) return;
            long sender = Multiplayer.GetRemoteSenderId();
            if (sender == 0) sender = 1;

            if (viewing)
            {
                _serverViewers.Add(sender);
                ActiveControllerPeerId = sender;
                _currentRotation = Mathf.Clamp(angleDeg, -MaxRotation, MaxRotation);
                _endPauseTimer = 0f;
            }
            else
            {
                _serverViewers.Remove(sender);
                ActiveControllerPeerId = GetRemainingViewerOrZero();
            }

            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
        public void RpcUpdateManualYaw(float angleDeg)
        {
            if (!Multiplayer.IsServer()) return;
            long sender = Multiplayer.GetRemoteSenderId();
            if (sender != ActiveControllerPeerId) return;

            _currentRotation = Mathf.Clamp(angleDeg, -MaxRotation, MaxRotation);
            _endPauseTimer = 0f;
            if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
            {
                Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcSyncCameraState(long controllerPeerId, float angleDeg, int direction, float pauseTimer)
        {
            ActiveControllerPeerId = controllerPeerId;
            _netTargetRotation = Mathf.Clamp(angleDeg, -MaxRotation, MaxRotation);
            _direction = direction == -1 ? -1 : 1;
            _endPauseTimer = pauseTimer;
            _hasNetState = true;
        }

        public override void _Input(InputEvent @event)
        {
            if (!IsManuallyControlled || Gameplay.UI.PauseMenu.IsOpen || Gameplay.Match.MatchManager.IsInputFrozen) return;
            if (@event is InputEventMouseMotion mm && Input.IsMouseButtonPressed(MouseButton.Right))
            {
                _currentRotation = Mathf.Clamp(_currentRotation - mm.Relative.X * 0.22f, -MaxRotation, MaxRotation);
                _endPauseTimer = 0f;
            }
        }

        public override void _Process(double delta)
        {
            if (_cameraHead == null) return;
            float dt = (float)delta;
            bool isOnline = NetworkManager.Instance != null && NetworkManager.Instance.IsOnline;
            bool isServer = !isOnline || Multiplayer.IsServer();

            // Periodically prune disconnected viewers on server so a camera is never stuck frozen
            if (isOnline && isServer && _serverViewers.Count > 0)
            {
                _viewerPruneTimer += dt;
                if (_viewerPruneTimer >= 1.0f)
                {
                    _viewerPruneTimer = 0f;
                    var connected = new HashSet<int>(Multiplayer.GetPeers());
                    bool removed = false;
                    var stale = new List<long>();
                    foreach (long pid in _serverViewers)
                    {
                        if (pid != 1 && !connected.Contains((int)pid)) stale.Add(pid);
                    }
                    for (int i = 0; i < stale.Count; i++)
                    {
                        _serverViewers.Remove(stale[i]);
                        removed = true;
                    }
                    if (removed)
                    {
                        ActiveControllerPeerId = GetRemainingViewerOrZero();
                        Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
                    }
                }
            }

            if (IsManuallyControlled)
            {
                _endPauseTimer = 0f;
                if (!Gameplay.UI.PauseMenu.IsOpen && !Gameplay.Match.MatchManager.IsInputFrozen)
                {
                    float moveInput = Input.GetAxis("move_left", "move_right");
                    _currentRotation -= moveInput * ManualRotationSpeed * dt;
                    _currentRotation = Mathf.Clamp(_currentRotation, -MaxRotation, MaxRotation);
                }

                if (isOnline)
                {
                    _netSyncTimer += dt;
                    if (_netSyncTimer >= 0.05f && (float.IsNaN(_lastSentYaw) || Mathf.Abs(_currentRotation - _lastSentYaw) > 0.25f))
                    {
                        _netSyncTimer = 0f;
                        _lastSentYaw = _currentRotation;
                        if (isServer)
                        {
                            Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
                        }
                        else
                        {
                            RpcId(1, nameof(RpcUpdateManualYaw), _currentRotation);
                        }
                    }
                }
            }
            else if (ActiveControllerPeerId != 0)
            {
                // Another player is viewing this camera: hold their aim direction, do NOT auto-scan!
                if (_hasNetState)
                {
                    _currentRotation = Mathf.Lerp(_currentRotation, _netTargetRotation, 1f - Mathf.Exp(-14f * dt));
                }
            }
            else if (isServer)
            {
                if (_endPauseTimer > 0f)
                {
                    _endPauseTimer -= dt;
                }
                else
                {
                    float edgeFactor = Mathf.Clamp((MaxRotation - Mathf.Abs(_currentRotation)) / 10f, 0.35f, 1.0f);
                    float rotStep = IdleRotationSpeed * edgeFactor * dt * _direction;
                    _currentRotation += rotStep;

                    if (Mathf.Abs(_currentRotation) >= MaxRotation)
                    {
                        _currentRotation = Mathf.Clamp(_currentRotation, -MaxRotation, MaxRotation);
                        _direction *= -1;
                        _endPauseTimer = PauseAtEndsDuration;
                    }
                }

                if (isOnline)
                {
                    _netSyncTimer += dt;
                    if (_netSyncTimer >= 0.12f)
                    {
                        _netSyncTimer = 0f;
                        Rpc(nameof(RpcSyncCameraState), ActiveControllerPeerId, _currentRotation, _direction, _endPauseTimer);
                    }
                }
            }
            else
            {
                // Non-server client watching idle camera: smoothly track server scan
                if (_hasNetState)
                {
                    _currentRotation = Mathf.Lerp(_currentRotation, _netTargetRotation, 1f - Mathf.Exp(-10f * dt));
                }
            }

            Vector3 rot = _cameraHead.RotationDegrees;
            rot.Y = _currentRotation;
            _cameraHead.RotationDegrees = rot;

            DetectPlayers();
            UpdateStatusLed(dt);
        }

        private void UpdateStatusLed(float dt)
        {
            _ledTime += dt;
            float pulse = IsAlerted
                ? 0.5f + 0.5f * Mathf.Sin(_ledTime * 14.0f)
                : 0.65f + 0.35f * Mathf.Sin(_ledTime * 2.5f);
            float em = IsAlerted ? (2.0f + 2.2f * pulse) : (1.2f + 1.6f * pulse);
            if (_ledMat != null)
            {
                _ledMat.AlbedoColor = new Color(1.0f, 0.08f, 0.08f, 1.0f);
                _ledMat.EmissionEnergyMultiplier = em;
            }
            if (_ledLight != null)
            {
                _ledLight.LightEnergy = (IsAlerted ? 0.36f : 0.20f) * pulse;
            }
        }

        private void DetectPlayers()
        {
            if (!IsInsideTree()) return;
            var players = GetTree().GetNodesInGroup("Players");
            bool detectedAny = false;
            var spaceState = GetWorld3D().DirectSpaceState;

            Vector3 eyePos = _subCamera != null ? _subCamera.GlobalPosition : _cameraHead.GlobalPosition;
            Vector3 forward = -(_subCamera != null ? _subCamera.GlobalTransform.Basis.Z : _cameraHead.GlobalTransform.Basis.Z).Normalized();

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is not PlayerCharacter player || !IsInstanceValid(player)) continue;
                // Ignore Guards, dead players, and hidden Kids (cameras never turn red for Guards!)
                if (player.Team != TeamRole.Kid || player.IsDead || player.IsHidden) continue;

                float chestH = player.IsCrouchPressed ? 0.38f : 0.75f;
                float headH = player.IsCrouchPressed ? 0.72f : 1.25f;
                Vector3[] samples =
                {
                    player.GlobalPosition + Vector3.Up * chestH,
                    player.GlobalPosition + Vector3.Up * headH
                };

                bool spottedThisPlayer = false;
                for (int s = 0; s < samples.Length; s++)
                {
                    Vector3 targetPos = samples[s];
                    float distance = eyePos.DistanceTo(targetPos);
                    if (distance > VisionRange) continue;

                    Vector3 dirToPlayer = (targetPos - eyePos).Normalized();
                    float dot = Mathf.Clamp(forward.Dot(dirToPlayer), -1f, 1f);
                    float angleToPlayer = Mathf.RadToDeg(Mathf.Acos(dot));
                    if (angleToPlayer > VisionConeAngle) continue;

                    // True line-of-sight raycast (cannot see through walls or solid props)
                    var query = PhysicsRayQueryParameters3D.Create(eyePos, targetPos);
                    query.CollideWithBodies = true;
                    query.CollideWithAreas = false;
                    var result = spaceState.IntersectRay(query);
                    if (result.Count > 0 && result["collider"].AsGodotObject() == player)
                    {
                        spottedThisPlayer = true;
                        break;
                    }
                }

                if (spottedThisPlayer)
                {
                    detectedAny = true;
                    if (AutoCloseOnDetect)
                    {
                        GetVisibleDoor()?.TriggerClose();
                    }
                    break;
                }
            }

            SetAlertState(detectedAny);
        }

        private void SetAlertState(bool isAlerted)
        {
            IsAlerted = isAlerted;
            if (_visionCone == null) return;
            _visionCone.LightColor = isAlerted
                ? new Color(1.0f, 0.25f, 0.2f)
                : new Color(0.88f, 0.96f, 1.0f);
        }
    }
}
