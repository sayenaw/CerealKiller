using Godot;
using System;
using Gameplay.Combat;
using Gameplay.Abilities.Functional;

namespace Gameplay.Characters
{
    public partial class PlayerCharacter : CharacterBody3D
    {
        [Export] public bool IsLocked = false;
        
        [Export] public bool IsCrouchPressed = false;
        [Export] public bool IsSprintPressed = false;

        public float MaxStamina = 100f;
        public float CurrentStamina = 100f;
        public float StaminaRegenRate = 15f;
        public float SprintStaminaDrain = 20f;
        
        public Vector2 MoveInput = Vector2.Zero;
        
        public float MouseSensitivity = 0.002f;
        private Node3D _cameraPivot;
        private Camera3D _camera;
        private CollisionShape3D _collisionShape;
        private CapsuleShape3D _capsuleShape;
        private MeshInstance3D _mesh;
        private StandardMaterial3D _mat;
        
        private float _baseFov = 75f;
        private float _sprintFov = 90f;
        
        private MeleeCombat _melee;
        private ThrowingSystem _throwing;
        private HealthSystem _healthSystem;

        private ProgressBar _healthBar;
        private Label _healthLabel;
        private ProgressBar _staminaBar;
        private Label _staminaLabel;
        private CanvasLayer _hudLayer;
        
        public override void _EnterTree()
        {
            // Give authority based on the node name when spawned with a numeric peer ID;
            // default to peer 1 (local authority) in single-player test arenas.
            if (int.TryParse(Name, out int peerId))
            {
                SetMultiplayerAuthority(peerId);
            }
        }

        public override void _Ready()
        {
            _cameraPivot = GetNode<Node3D>("CameraPivot");
            _camera = GetNode<Camera3D>("CameraPivot/Camera3D");
            _hudLayer = GetNodeOrNull<CanvasLayer>("HUD");
            
            // Only the owner processes inputs, shows HUD, and uses the camera
            if (IsMultiplayerAuthority())
            {
                if (_camera != null)
                {
                    _camera.Fov = _baseFov;
                    _camera.Current = true;
                }
                if (_hudLayer != null) _hudLayer.Visible = true;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            else
            {
                if (_camera != null) _camera.Current = false;
                if (_hudLayer != null) _hudLayer.Visible = false;
            }
            
            _melee = GetNodeOrNull<MeleeCombat>("MeleeCombat");
            _throwing = GetNodeOrNull<ThrowingSystem>("ThrowingSystem");
            _healthSystem = GetNodeOrNull<HealthSystem>("HealthSystem");

            _healthBar = GetNodeOrNull<ProgressBar>("HUD/Margin/VBox/HealthBar");
            _healthLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/HealthLabel");
            _staminaBar = GetNodeOrNull<ProgressBar>("HUD/Margin/VBox/StaminaBar");
            _staminaLabel = GetNodeOrNull<Label>("HUD/Margin/VBox/StaminaLabel");

            if (_healthSystem != null)
            {
                _healthSystem.HealthChanged += OnHealthChanged;
                OnHealthChanged(_healthSystem.CurrentHealth, _healthSystem.MaxHealth);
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
                var originalMat = _mesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
                _mat = (StandardMaterial3D)originalMat.Duplicate();
                _mesh.MaterialOverride = _mat;
            }

            if (_healthBar != null)
            {
                var style = new StyleBoxFlat();
                style.BgColor = new Color(0.85f, 0.2f, 0.2f);
                _healthBar.AddThemeStyleboxOverride("fill", style);
            }

            if (_staminaBar != null)
            {
                var style = new StyleBoxFlat();
                style.BgColor = new Color(0.2f, 0.85f, 0.3f);
                _staminaBar.AddThemeStyleboxOverride("fill", style);
            }
        }

        private void OnHealthChanged(float current, float max)
        {
            if (!IsMultiplayerAuthority()) return;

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
        
        public override void _Input(InputEvent @event)
        {
            if (!IsMultiplayerAuthority() || IsLocked) return;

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
            if (@event is InputEventKey keyEvent && keyEvent.Pressed && keyEvent.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            
            if (@event is InputEventMouseButton mouseBtn)
            {
                if (Input.MouseMode == Input.MouseModeEnum.Visible && mouseBtn.Pressed && mouseBtn.ButtonIndex == MouseButton.Left)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
            }
        }
        
        public override void _PhysicsProcess(double delta)
        {
            // Allow crouch visuals for everyone
            float targetHeight = IsCrouchPressed ? 1.0f : 2.0f;
            if (_capsuleShape != null)
            {
                _capsuleShape.Height = Mathf.MoveToward(_capsuleShape.Height, targetHeight, 8f * (float)delta);
                Vector3 pos = _collisionShape.Position;
                pos.Y = _capsuleShape.Height / 2.0f;
                _collisionShape.Position = pos;
                
                if (_cameraPivot != null)
                {
                    Vector3 camPos = _cameraPivot.Position;
                    camPos.Y = _capsuleShape.Height * 0.8f;
                    _cameraPivot.Position = camPos;
                }
            }

            // Handle visual combat indicators for everyone based on synced variables
            bool isStunned = _melee != null && _melee.IsStunned;
            if (_melee != null && _mat != null)
            {
                if (_melee.IsStunned) _mat.AlbedoColor = new Color(1f, 1f, 0f);
                else if (_melee.IsParrying) _mat.AlbedoColor = new Color(0f, 0f, 1f);
                else if (_melee.IsWindingUp) _mat.AlbedoColor = new Color(1f, 0f, 0f);
                else _mat.AlbedoColor = new Color(1f, 1f, 1f);
            }

            // Physics calculation should only happen on the authority
            if (!IsMultiplayerAuthority()) return;

            if (IsLocked)
            {
                if (!IsOnFloor()) Velocity += GetGravity() * (float)delta;
                else Velocity = new Vector3(0, Velocity.Y, 0);
                MoveAndSlide();
                return;
            }

            if (Input.MouseMode != Input.MouseModeEnum.Captured) return;
            
            bool isOnFloor = IsOnFloor();
            
            MoveInput = Input.GetVector("move_left", "move_right", "move_forward", "move_backward");
            IsSprintPressed = Input.IsActionPressed("sprint");
            IsCrouchPressed = Input.IsActionPressed("crouch");
            
            Vector3 direction = (Transform.Basis * new Vector3(MoveInput.X, 0, MoveInput.Y)).Normalized();
            
            float speed = 4.0f;
            if (isStunned) speed = 0f;
            else if (IsCrouchPressed) speed = 2.0f;
            else if (IsSprintPressed && CurrentStamina > 0 && isOnFloor) speed = 8.0f;
            
            Vector3 newVelocity = Velocity;
            
            if (direction != Vector3.Zero && !isStunned)
            {
                newVelocity.X = direction.X * speed;
                newVelocity.Z = direction.Z * speed;
                
                if (IsSprintPressed && !IsCrouchPressed && isOnFloor)
                {
                    CurrentStamina -= SprintStaminaDrain * (float)delta;
                }
            }
            else
            {
                float friction = isOnFloor ? speed : speed * 0.1f;
                newVelocity.X = Mathf.MoveToward(Velocity.X, 0, friction);
                newVelocity.Z = Mathf.MoveToward(Velocity.Z, 0, friction);
            }
            
            if (!IsSprintPressed || direction == Vector3.Zero || !isOnFloor)
            {
                CurrentStamina += StaminaRegenRate * (float)delta;
            }
            
            if (!isOnFloor)
            {
                newVelocity.Y -= 9.8f * (float)delta;
            }
            else if (Input.IsActionJustPressed("jump") && !IsCrouchPressed && !isStunned && CurrentStamina >= 10f)
            {
                newVelocity.Y = 5.0f;
                CurrentStamina -= 10f;
            }
            
            Velocity = newVelocity;
            CurrentStamina = Mathf.Clamp(CurrentStamina, 0, MaxStamina);
            
            if (_camera != null)
            {
                float targetFov = (speed == 8.0f && direction != Vector3.Zero) ? _sprintFov : _baseFov;
                _camera.Fov = Mathf.Lerp(_camera.Fov, targetFov, 10f * (float)delta);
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
            
            bool isOnline = Multiplayer.HasMultiplayerPeer() && !(Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer);

            // Send combat RPCs (or invoke directly in offline single-player test arena)
            if (_melee != null && !isStunned)
            {
                if (Input.IsActionJustPressed("attack"))
                {
                    if (isOnline) _melee.RpcId(1, nameof(_melee.RpcStartAttack));
                    else _melee.RpcStartAttack();
                }
                if (Input.IsActionJustPressed("parry"))
                {
                    if (isOnline) _melee.RpcId(1, nameof(_melee.RpcParry));
                    else _melee.RpcParry();
                }
            }
            
            if (_throwing != null)
            {
                if (isStunned) _throwing.CancelCharging();
                else
                {
                    if (Input.IsActionJustPressed("throw")) _throwing.StartCharging();
                    if (Input.IsActionJustReleased("throw")) 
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
                        _throwing.CancelCharging(); // Reset local
                    }
                }
            }
        }
    }
}
