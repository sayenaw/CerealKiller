using Godot;
using Gameplay.Characters;

namespace Gameplay.Environment
{
    public partial class SecurityCamera : Node3D
    {
        [Export] public float RotationSpeed = 30f;
        [Export] public float MaxRotation = 45f;
        [Export] public float VisionConeAngle = 42f;
        [Export] public float VisionRange = 24f;
        [Export] public float CameraFov = 105f;
        [Export] public bool AutoCloseOnDetect = false;
        [Export] public HackableDoor LinkedDoor;
        [Export] public string CameraName = "CAM-01";

        public bool IsManuallyControlled = false;
        public bool IsAlerted { get; private set; } = false;

        private Node3D _cameraHead;
        private SpotLight3D _visionCone;
        private Camera3D _subCamera;
        private float _currentRotation = 0f;
        private int _direction = 1;

        public override void _Ready()
        {
            _cameraHead = GetNodeOrNull<Node3D>("Head");
            _visionCone = GetNodeOrNull<SpotLight3D>("Head/VisionCone");
            _subCamera = GetNodeOrNull<Camera3D>("Head/Camera3D");

            if (_visionCone != null)
            {
                _visionCone.SpotAngle = VisionConeAngle;
                _visionCone.SpotRange = VisionRange;
                _visionCone.LightEnergy = 16.0f;
                _visionCone.SpotAttenuation = 0.45f;
                _visionCone.ShadowEnabled = true;
            }
            if (_subCamera != null)
            {
                _subCamera.Fov = CameraFov;
                _subCamera.Current = false;
                _subCamera.PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off;
            }
        }

        public Camera3D GetSubCamera() => _subCamera;

        public override void _Process(double delta)
        {
            if (_cameraHead == null) return;

            if (IsManuallyControlled)
            {
                float moveInput = Input.GetAxis("move_left", "move_right");
                _currentRotation -= moveInput * RotationSpeed * (float)delta;
                _currentRotation = Mathf.Clamp(_currentRotation, -MaxRotation, MaxRotation);
            }
            else
            {
                float rotStep = RotationSpeed * (float)delta * _direction;
                _currentRotation += rotStep;

                if (Mathf.Abs(_currentRotation) >= MaxRotation)
                {
                    _direction *= -1;
                    _currentRotation = Mathf.Clamp(_currentRotation, -MaxRotation, MaxRotation);
                }
            }

            Vector3 rot = _cameraHead.RotationDegrees;
            rot.Y = _currentRotation;
            _cameraHead.RotationDegrees = rot;

            DetectPlayers();
        }

        private void DetectPlayers()
        {
            var players = GetTree().GetNodesInGroup("Players");
            bool detectedAny = false;
            var spaceState = GetWorld3D().DirectSpaceState;

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is not PlayerCharacter player || !IsInstanceValid(player)) continue;
                if (player.IsHidden) continue;

                Vector3 targetPos = player.GlobalPosition + Vector3.Up * 1.0f;
                float distance = _cameraHead.GlobalPosition.DistanceTo(targetPos);
                if (distance > VisionRange) continue;

                Vector3 dirToPlayer = (targetPos - _cameraHead.GlobalPosition).Normalized();
                Vector3 forward = -_cameraHead.GlobalTransform.Basis.Z.Normalized();

                float dot = Mathf.Clamp(forward.Dot(dirToPlayer), -1f, 1f);
                float angleToPlayer = Mathf.RadToDeg(Mathf.Acos(dot));

                if (angleToPlayer <= VisionConeAngle)
                {
                    var query = PhysicsRayQueryParameters3D.Create(_cameraHead.GlobalPosition, targetPos);
                    var result = spaceState.IntersectRay(query);
                    if (result.Count > 0)
                    {
                        var collider = (Node3D)result["collider"];
                        if (collider == player)
                        {
                            detectedAny = true;
                            if (AutoCloseOnDetect && LinkedDoor != null)
                            {
                                LinkedDoor.TriggerClose();
                            }
                            break;
                        }
                    }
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
                : new Color(0.85f, 0.96f, 1.0f);
        }
    }
}
