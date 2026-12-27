using Godot;
using System;

namespace Gameplay.Environment
{
    public partial class HackableDoor : Node3D
    {
        [Export] public float CloseDuration = 15.0f;
        [Export] public float MoveDistance = 3.0f;
        [Export] public float DoorSpeed = 4.0f;
        
        private Node3D _doorMesh;
        private Label3D _statusLabel;
        
        private Vector3 _closedPos;
        private Vector3 _openPos;
        
        public bool IsClosed = false;
        private float _closeTimer = 0f;

        public override void _Ready()
        {
            _doorMesh = GetNodeOrNull<Node3D>("DoorMesh");
            _statusLabel = GetNodeOrNull<Label3D>("Label3D");
            
            if (_doorMesh != null)
            {
                // We assume the door is placed in the 'closed' blocking position in the editor.
                _closedPos = _doorMesh.Position;
                _openPos = _closedPos + new Vector3(0, MoveDistance, 0); // Slide up to open
                
                // Door is OPEN by default
                _doorMesh.Position = _openPos;
            }
        }

        public override void _Process(double delta)
        {
            if (IsClosed)
            {
                _closeTimer -= (float)delta;
                
                if (_statusLabel != null)
                {
                    _statusLabel.Text = $"[ LOCKED: {Mathf.CeilToInt(_closeTimer)}s ]";
                    _statusLabel.Modulate = new Color(1, 0, 0); // Red
                }
                
                if (_closeTimer <= 0)
                {
                    IsClosed = false;
                }
            }
            else
            {
                if (_statusLabel != null)
                {
                    _statusLabel.Text = "[ OPEN ]";
                    _statusLabel.Modulate = new Color(0, 1, 0); // Green
                }
            }
            
            if (_doorMesh != null)
            {
                Vector3 targetPos = IsClosed ? _closedPos : _openPos;
                _doorMesh.Position = _doorMesh.Position.Lerp(targetPos, DoorSpeed * (float)delta);
            }
        }
        
        public void TriggerClose()
        {
            if (!IsClosed)
            {
                GD.Print("[HackableDoor] Door triggered to CLOSE!");
                IsClosed = true;
            }
            // Always refresh the timer if triggered again
            _closeTimer = CloseDuration;
        }
    }
}
