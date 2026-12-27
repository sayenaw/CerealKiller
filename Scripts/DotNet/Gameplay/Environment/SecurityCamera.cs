using Godot;
using System;

namespace Gameplay.Environment
{
    public partial class SecurityCamera : Node3D
    {
        [Export] public float RotationSpeed = 30f;
        [Export] public float MaxRotation = 45f;
        [Export] public float VisionConeAngle = 35f;
        [Export] public float VisionRange = 20f;
        [Export] public HackableDoor LinkedDoor;
        
        public bool IsManuallyControlled = false;
        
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
            }
            if (_subCamera != null)
            {
                _subCamera.Current = false;
                // Disable physics interpolation to silence benign warnings when moving in _Process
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

            DetectPlayer();
        }

        private void DetectPlayer()
        {
            var player = GetTree().Root.GetNodeOrNull<Node3D>("TestArena/Player");
            if (player == null) return;

            float distance = GlobalPosition.DistanceTo(player.GlobalPosition);
            if (distance > VisionRange) 
            {
                SetAlertState(false);
                return;
            }

            Vector3 dirToPlayer = (player.GlobalPosition - _cameraHead.GlobalPosition).Normalized();
            Vector3 forward = -_cameraHead.GlobalTransform.Basis.Z.Normalized();

            float dot = forward.Dot(dirToPlayer);
            float angleToPlayer = Mathf.RadToDeg(Mathf.Acos(dot));

            if (angleToPlayer <= VisionConeAngle)
            {
                var spaceState = GetWorld3D().DirectSpaceState;
                var query = PhysicsRayQueryParameters3D.Create(_cameraHead.GlobalPosition, player.GlobalPosition);
                
                var result = spaceState.IntersectRay(query);
                if (result.Count > 0)
                {
                    var collider = (Node3D)result["collider"];
                    if (collider.Name.ToString().Contains("Player"))
                    {
                        SetAlertState(true);
                        if (LinkedDoor != null) LinkedDoor.TriggerClose();
                        return;
                    }
                }
            }
            
            SetAlertState(false);
        }

        private void SetAlertState(bool isAlerted)
        {
            if (_visionCone == null) return;
            _visionCone.LightColor = isAlerted ? new Color(1f, 0f, 0f) : new Color(0.8f, 0.9f, 1f);
        }
    }
}
