using Godot;
using System;

namespace Gameplay.Environment
{
    public partial class Transporter : Node3D
    {
        [Export] public Transporter TargetTransporter;
        [Export] public float TransportDelay = 1.0f;
        [Export] public Node3D ReceivePoint;
        [Export] public string StationName = "Transporter";
        
        private Area3D _triggerArea;
        private Label3D _statusLabel;
        private bool _isPlayerInside = false;
        private Node3D _playerNode;
        private PackedScene _cerealPrefab;
        private MeshInstance3D _mesh;
        private StandardMaterial3D _mat;

        public override void _Ready()
        {
            _triggerArea = GetNode<Area3D>("Area3D");
            _triggerArea.BodyEntered += OnBodyEntered;
            _triggerArea.BodyExited += OnBodyExited;

            _statusLabel = GetNodeOrNull<Label3D>("Label3D");
            _mesh = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
            if (_mesh != null && _mesh.MaterialOverride is StandardMaterial3D mat)
            {
                _mat = (StandardMaterial3D)mat.Duplicate();
                _mesh.MaterialOverride = _mat;
            }

            _cerealPrefab = ResourceLoader.Load<PackedScene>("res://Scenes/CerealArtifact.tscn");
            UpdateStatusLabel();
        }

        private void UpdateStatusLabel()
        {
            if (_statusLabel != null)
            {
                _statusLabel.Text = $"[{StationName}]\nThrow Cereal in\nor Press [E] to Send";
            }
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                _isPlayerInside = true;
                _playerNode = body;
                if (_statusLabel != null)
                {
                    _statusLabel.Text = $"[{StationName}]\n>> PRESS [E] TO TRANSPORT <<";
                    _statusLabel.Modulate = new Color(1, 1, 0); // Yellow prompt
                }
                return;
            }

            // Any thrown physical item (Cereal, RigidBody)
            if (body is RigidBody3D rb && TargetTransporter != null)
            {
                GD.Print($"[Transporter] Body entered: {body.Name} (Type: {body.GetType().Name}). Starting transport!");
                TransportObject(rb);
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                _isPlayerInside = false;
                _playerNode = null;
                UpdateStatusLabel();
                if (_statusLabel != null)
                {
                    _statusLabel.Modulate = new Color(0.2f, 0.8f, 1f); // Reset cyan
                }
            }
        }

        public override void _Process(double delta)
        {
            if (_isPlayerInside && Input.IsActionJustPressed("interact"))
            {
                GD.Print($"[{StationName}] Player pressed [E] to interact!");
                InteractTransport();
            }
        }

        private void InteractTransport()
        {
            if (TargetTransporter == null) return;

            // Find any nearby Cereal box or spawn one to send
            RigidBody3D targetBox = null;
            var bodies = _triggerArea.GetOverlappingBodies();
            foreach (var b in bodies)
            {
                if (b is RigidBody3D rb && b != _playerNode)
                {
                    targetBox = rb;
                    break;
                }
            }

            if (targetBox != null)
            {
                TransportObject(targetBox);
            }
            else if (_cerealPrefab != null)
            {
                // Instantiate a fresh box and send it across
                var freshBox = _cerealPrefab.Instantiate<RigidBody3D>();
                GetTree().Root.AddChild(freshBox);
                freshBox.GlobalPosition = GlobalPosition + Vector3.Up * 1.0f;
                GD.Print($"[{StationName}] Sending new Cereal Artifact to destination!");
                TransportObject(freshBox);
            }
        }

        public async void TransportObject(RigidBody3D body)
        {
            if (!IsInstanceValid(body) || TargetTransporter == null) return;

            // Flash mesh green
            if (_mat != null) _mat.AlbedoColor = new Color(0.2f, 1f, 0.4f, 0.8f);

            body.Freeze = true;
            body.Visible = false;
            body.GlobalPosition = GlobalPosition + Vector3.Up * 50f; // Move away during transit

            await ToSignal(GetTree().CreateTimer(TransportDelay), "timeout");

            if (_mat != null) _mat.AlbedoColor = new Color(0.2f, 0.2f, 0.8f, 0.5f); // Restore blue

            if (IsInstanceValid(body) && TargetTransporter != null && TargetTransporter.ReceivePoint != null)
            {
                body.GlobalPosition = TargetTransporter.ReceivePoint.GlobalPosition;
                body.Freeze = false;
                body.Visible = true;
                
                // Shoot out of the target transporter
                Vector3 launchDir = TargetTransporter.ReceivePoint.GlobalTransform.Basis.Z.Normalized();
                body.LinearVelocity = launchDir * 6f + Vector3.Up * 2f;
                GD.Print($"[Transporter] Object {body.Name} arrived at {TargetTransporter.StationName}!");
            }
        }
    }
}