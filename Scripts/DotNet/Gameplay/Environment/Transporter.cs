using Godot;
using Gameplay.Characters;
using Gameplay.Items;
using Gameplay.Multiplayer;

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
        private PlayerCharacter _playerInside;
        private MeshInstance3D _mesh;
        private StandardMaterial3D _mat;
        private float _feedbackTimer = 0f;

        public override void _Ready()
        {
            _triggerArea = GetNodeOrNull<Area3D>("Area3D");
            if (_triggerArea != null)
            {
                _triggerArea.BodyEntered += OnBodyEntered;
                _triggerArea.BodyExited += OnBodyExited;
            }

            _statusLabel = GetNodeOrNull<Label3D>("Label3D");
            _mesh = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
            if (_mesh != null && _mesh.MaterialOverride is StandardMaterial3D mat)
            {
                _mat = (StandardMaterial3D)mat.Duplicate();
                _mesh.MaterialOverride = _mat;
            }

            UpdateStatusLabel();
        }

        private void UpdateStatusLabel()
        {
            if (_statusLabel == null) return;

            if (_playerInside != null && IsInstanceValid(_playerInside))
            {
                if (_playerInside.HasArtifact)
                {
                    _statusLabel.Text = $"[{StationName}]\n>> PRESS [E] TO SEND CEREAL <<";
                    _statusLabel.Modulate = new Color(1, 1, 0);
                }
                else
                {
                    _statusLabel.Text = $"[{StationName}]\nBring Cereal Box here";
                    _statusLabel.Modulate = new Color(0.75f, 0.85f, 1f);
                }
            }
            else
            {
                _statusLabel.Text = $"[{StationName}]\nThrow Cereal in\nor Press [E] to Send";
                _statusLabel.Modulate = new Color(0.2f, 0.8f, 1f);
            }
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body is PlayerCharacter player && player.IsMultiplayerAuthority())
            {
                _playerInside = player;
                UpdateStatusLabel();
                return;
            }

            if (Multiplayer.IsServer() && body is Artifact artifact && !artifact.IsCarried && !artifact.IsInTransit && TargetTransporter != null)
            {
                GD.Print($"[Transporter] Cereal box entered {StationName}. Starting transport!");
                TransportArtifact(artifact);
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (body is PlayerCharacter player && player == _playerInside)
            {
                _playerInside = null;
                UpdateStatusLabel();
            }
        }

        public override void _Process(double delta)
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= (float)delta;
                if (_feedbackTimer <= 0f)
                {
                    UpdateStatusLabel();
                }
            }

            if (_playerInside != null && IsInstanceValid(_playerInside) && _playerInside.IsMultiplayerAuthority())
            {
                if (Input.IsActionJustPressed("interact"))
                {
                    if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline && !Multiplayer.IsServer())
                    {
                        int pid = int.TryParse(_playerInside.Name, out int parsed) ? parsed : 0;
                        RpcId(1, nameof(RpcRequestInteractTransport), pid);
                    }
                    else
                    {
                        InteractTransport(_playerInside);
                    }
                }
                else if (_feedbackTimer <= 0f)
                {
                    UpdateStatusLabel();
                }
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcRequestInteractTransport(int senderPeerId)
        {
            if (!Multiplayer.IsServer()) return;
            var playersNode = GetTree().Root.GetNodeOrNull<Node3D>("TestArena/Players");
            var player = playersNode?.GetNodeOrNull<PlayerCharacter>(senderPeerId.ToString());
            InteractTransport(player);
        }

        private void InteractTransport(PlayerCharacter actor)
        {
            if (TargetTransporter == null) return;

            if (actor != null && actor.HasArtifact)
            {
                TransportArtifact(actor.CarriedArtifact);
                return;
            }

            if (_triggerArea != null)
            {
                var bodies = _triggerArea.GetOverlappingBodies();
                for (int i = 0; i < bodies.Count; i++)
                {
                    if (bodies[i] is Artifact artifact && !artifact.IsCarried && !artifact.IsInTransit)
                    {
                        TransportArtifact(artifact);
                        return;
                    }
                }
            }

            if (_statusLabel != null)
            {
                _statusLabel.Text = $"[{StationName}]\nNo Cereal Box to send!";
                _statusLabel.Modulate = new Color(1f, 0.45f, 0.2f);
                _feedbackTimer = 1.6f;
            }
        }

        public async void TransportArtifact(Artifact artifact)
        {
            if (!Multiplayer.IsServer() || !IsInstanceValid(artifact) || artifact.IsInTransit || TargetTransporter == null) return;

            if (_mat != null) _mat.AlbedoColor = new Color(0.2f, 1f, 0.4f, 0.8f);

            artifact.EnterTransit(GlobalPosition + Vector3.Up * 50f);

            await ToSignal(GetTree().CreateTimer(TransportDelay), SceneTreeTimer.SignalName.Timeout);

            if (!IsInstanceValid(this)) return;

            if (_mat != null) _mat.AlbedoColor = new Color(0.2f, 0.2f, 0.8f, 0.5f);

            if (IsInstanceValid(artifact) && IsInstanceValid(TargetTransporter) && TargetTransporter.ReceivePoint != null)
            {
                Vector3 launchDir = TargetTransporter.ReceivePoint.GlobalTransform.Basis.Z.Normalized();
                artifact.ExitTransit(TargetTransporter.ReceivePoint.GlobalPosition, launchDir * 6f + Vector3.Up * 2f);
                GD.Print($"[Transporter] Cereal box arrived at {TargetTransporter.StationName}!");
            }
        }
    }
}
