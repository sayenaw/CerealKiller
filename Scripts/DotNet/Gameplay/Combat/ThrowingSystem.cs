using Godot;
using System;

namespace Gameplay.Abilities.Functional
{
    public partial class ThrowingSystem : Node3D
    {
        [Export] public float MaxThrowPower = 22f;
        [Export] public float MinThrowPower = 7f;
        [Export] public float ChargeTime = 1.2f;
        
        [Export] public Node3D ThrowOrigin;
        
        private float _currentCharge = 0f;
        private bool _isCharging = false;
        private PackedScene _cerealPrefab;
        private MeshInstance3D _lineMeshInstance;
        private ImmediateMesh _immediateMesh;

        public override void _Ready()
        {
            _cerealPrefab = ResourceLoader.Load<PackedScene>("res://Scenes/CerealArtifact.tscn");
            
            if (ThrowOrigin == null) ThrowOrigin = GetNodeOrNull<Node3D>("../CameraPivot/ThrowOrigin");
            if (ThrowOrigin == null) ThrowOrigin = GetNodeOrNull<Node3D>("../CameraPivot");

            _lineMeshInstance = new MeshInstance3D();
            _lineMeshInstance.TopLevel = true;
            GetTree().Root.CallDeferred("add_child", _lineMeshInstance);

            _immediateMesh = new ImmediateMesh();
            _lineMeshInstance.Mesh = _immediateMesh;

            var material = new StandardMaterial3D();
            material.AlbedoColor = new Color(0.2f, 0.85f, 1f, 0.8f);
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.NoDepthTest = true;
            _lineMeshInstance.MaterialOverride = material;
        }

        public override void _Process(double delta)
        {
            if (!_isCharging)
            {
                _immediateMesh.ClearSurfaces();
                return;
            }

            _currentCharge = Mathf.Clamp(_currentCharge + (float)delta, 0f, ChargeTime);
            UpdateLine();
        }

        public void StartCharging()
        {
            _isCharging = true;
            _currentCharge = 0f;
        }

        public void CancelCharging()
        {
            _isCharging = false;
            _currentCharge = 0f;
            _immediateMesh.ClearSurfaces();
        }
        
        public float GetCurrentChargeRatio()
        {
            return Mathf.Clamp(_currentCharge / ChargeTime, 0f, 1f);
        }
        
        public void ExecuteThrow()
        {
            // Legacy local call, will be used by test scripts
            if (!_isCharging) return;
            _isCharging = false;
            _immediateMesh.ClearSurfaces();

            float ratio = GetCurrentChargeRatio();
            float power = Mathf.Lerp(MinThrowPower, MaxThrowPower, ratio);
            float pitchAngle = Mathf.Lerp(5f, 35f, ratio);

            Node3D originNode = ThrowOrigin ?? this;
            Vector3 spawnPos = originNode.GlobalPosition;
            Vector3 forward = -originNode.GlobalTransform.Basis.Z.Normalized();
            Vector3 right = originNode.GlobalTransform.Basis.X.Normalized();
            Vector3 throwDir = forward.Rotated(right, Mathf.DegToRad(pitchAngle)).Normalized();

            SpawnCerealServer(spawnPos, throwDir, power);
            _currentCharge = 0f;
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcExecuteThrow(float chargeRatio, Vector3 cameraZ, Vector3 cameraX, Vector3 spawnPos)
        {
            // Only server handles actual spawning
            if (!Multiplayer.IsServer()) return;

            float power = Mathf.Lerp(MinThrowPower, MaxThrowPower, chargeRatio);
            float pitchAngle = Mathf.Lerp(5f, 35f, chargeRatio);
            
            Vector3 forward = -cameraZ.Normalized();
            Vector3 right = cameraX.Normalized();
            Vector3 throwDir = forward.Rotated(right, Mathf.DegToRad(pitchAngle)).Normalized();

            SpawnCerealServer(spawnPos, throwDir, power);
        }

        private void SpawnCerealServer(Vector3 spawnPos, Vector3 throwDir, float power)
        {
            if (!Multiplayer.IsServer() && Multiplayer.HasMultiplayerPeer() && Multiplayer.GetPeers().Length > 0) return;
            
            if (_cerealPrefab == null)
            {
                _cerealPrefab = ResourceLoader.Load<PackedScene>("res://Scenes/CerealArtifact.tscn");
            }

            if (_cerealPrefab != null)
            {
                var cereal = _cerealPrefab.Instantiate<RigidBody3D>();
                GetTree().Root.AddChild(cereal);
                cereal.GlobalPosition = spawnPos + throwDir * 0.4f;
                cereal.LinearVelocity = throwDir * power;
                cereal.AngularVelocity = new Vector3(
                    (float)GD.RandRange(-4.0, 4.0), (float)GD.RandRange(-2.0, 2.0), (float)GD.RandRange(-4.0, 4.0)
                );
            }
        }

        private void UpdateLine()
        {
            Node3D originNode = ThrowOrigin ?? this;
            float ratio = Mathf.Clamp(_currentCharge / ChargeTime, 0f, 1f);
            float power = Mathf.Lerp(MinThrowPower, MaxThrowPower, ratio);
            float pitchAngle = Mathf.Lerp(5f, 35f, ratio);

            Vector3 startPos = originNode.GlobalPosition;
            Vector3 forward = -originNode.GlobalTransform.Basis.Z.Normalized();
            Vector3 right = originNode.GlobalTransform.Basis.X.Normalized();
            Vector3 launchDir = forward.Rotated(right, Mathf.DegToRad(pitchAngle)).Normalized();
            Vector3 velocity = launchDir * power;
            Vector3 gravity = new Vector3(0, -9.8f, 0);

            _immediateMesh.ClearSurfaces();
            _immediateMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);

            int segments = 40;
            float timeStep = 0.05f;

            for (int i = 0; i <= segments; i++)
            {
                float t = i * timeStep;
                Vector3 currentPos = startPos + velocity * t + 0.5f * gravity * (t * t);
                _immediateMesh.SurfaceAddVertex(currentPos);
            }

            _immediateMesh.SurfaceEnd();
        }

        public override void _ExitTree()
        {
            if (_lineMeshInstance != null && IsInstanceValid(_lineMeshInstance))
            {
                _lineMeshInstance.QueueFree();
            }
        }
    }
}
