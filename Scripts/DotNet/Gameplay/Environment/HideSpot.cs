using Godot;
using System;

namespace Gameplay.Environment
{
    public partial class HideSpot : Area3D
    {
        private MeshInstance3D _hideBoxMesh;
        private StandardMaterial3D _hideMat;
        private Label3D _label;
        
        public override void _Ready()
        {
            BodyEntered += OnBodyEntered;
            BodyExited += OnBodyExited;
            
            _hideBoxMesh = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
            if (_hideBoxMesh != null && _hideBoxMesh.MaterialOverride is StandardMaterial3D mat)
            {
                _hideMat = (StandardMaterial3D)mat.Duplicate();
                _hideBoxMesh.MaterialOverride = _hideMat;
            }

            _label = GetNodeOrNull<Label3D>("Label3D");
        }
        
        private void OnBodyEntered(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                GD.Print("[HideSpot] Player hidden inside!");
                if (_hideMat != null)
                {
                    _hideMat.AlbedoColor = new Color(0.1f, 0.9f, 0.3f, 0.3f); // Semi-transparent green
                }
                if (_label != null)
                {
                    _label.Text = "[ Hiding Inside ]\nGuards must melee to check";
                    _label.Modulate = new Color(0.2f, 1f, 0.4f);
                }
            }
        }
        
        private void OnBodyExited(Node3D body)
        {
            if (body.Name.ToString().Contains("Player"))
            {
                GD.Print("[HideSpot] Player left hide spot.");
                if (_hideMat != null)
                {
                    _hideMat.AlbedoColor = new Color(0.5f, 0.5f, 0.5f, 0.9f); // Solid gray
                }
                if (_label != null)
                {
                    _label.Text = "[ Hide Spot ]\nStep inside to hide";
                    _label.Modulate = new Color(0.8f, 0.8f, 0.8f);
                }
            }
        }
    }
}