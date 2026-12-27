using Godot;
using System;
using Gameplay.Characters;

namespace Gameplay.Environment
{
    public partial class SecurityTerminal : Node3D
    {
        [Export] public SecurityCamera TargetCamera;
        
        private Area3D _area;
        private Label3D _label;
        private bool _isPlayerInside = false;
        private bool _isViewingCamera = false;
        private Camera3D _playerCamera;
        private PlayerCharacter _playerScript;

        public override void _Ready()
        {
            _area = GetNodeOrNull<Area3D>("Area3D");
            _label = GetNodeOrNull<Label3D>("Label3D");
            
            if (_area != null)
            {
                _area.BodyEntered += OnBodyEntered;
                _area.BodyExited += OnBodyExited;
            }
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                _isPlayerInside = true;
                if (_label != null)
                {
                    _label.Text = "[ Security Terminal ]\nPress [E] to View Camera Feed";
                    _label.Modulate = new Color(1, 1, 0);
                }
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                _isPlayerInside = false;
                if (_isViewingCamera) ExitFeed();
                if (_label != null)
                {
                    _label.Text = "[ Security Terminal ]";
                    _label.Modulate = new Color(0.2f, 0.8f, 1f);
                }
            }
        }

        public override void _Process(double delta)
        {
            if (_isPlayerInside && Input.IsActionJustPressed("interact"))
            {
                if (!_isViewingCamera) ViewFeed();
                else ExitFeed();
            }

            if (_isViewingCamera && Input.IsActionJustPressed("attack"))
            {
                // Left Click to close the door manually while viewing the camera
                if (TargetCamera != null && TargetCamera.LinkedDoor != null)
                {
                    TargetCamera.LinkedDoor.TriggerClose();
                }
            }
        }

        private void ViewFeed()
        {
            if (TargetCamera == null) return;
            var subCam = TargetCamera.GetSubCamera();
            if (subCam == null) return;

            var player = GetTree().Root.GetNodeOrNull<Node3D>("TestArena/Player");
            _playerCamera = player?.GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
            _playerScript = player as PlayerCharacter;

            if (_playerCamera != null)
            {
                _isViewingCamera = true;
                subCam.Current = true;
                
                TargetCamera.IsManuallyControlled = true;
                
                if (_playerScript != null)
                {
                    _playerScript.IsLocked = true;
                }
                
                if (_label != null)
                {
                    _label.Text = "[ Viewing Feed ]\n[A]/[D] to Pan\n[Left Click] to Close Door\nPress [E] to Exit";
                    _label.Modulate = new Color(1, 0.3f, 0.3f);
                }
            }
        }

        private void ExitFeed()
        {
            _isViewingCamera = false;
            
            if (TargetCamera != null)
            {
                TargetCamera.IsManuallyControlled = false;
            }
            
            if (_playerCamera != null && IsInstanceValid(_playerCamera))
            {
                _playerCamera.Current = true;
            }
            
            if (_playerScript != null && IsInstanceValid(_playerScript))
            {
                _playerScript.IsLocked = false;
            }
            
            if (_label != null)
            {
                _label.Text = "[ Security Terminal ]\nPress [E] to View Camera Feed";
                _label.Modulate = new Color(1, 1, 0);
            }
        }
    }
}
