using Godot;
using System;
using Gameplay.Combat;
using Gameplay.Characters;

namespace Gameplay.Testing
{
    public partial class DummyPlayer : CharacterBody3D
    {
        public enum DummyMode { Passive, Aggressive, Defensive }
        
        [Export] public DummyMode Mode = DummyMode.Passive;
        
        private HealthSystem _health;
        private MeleeCombat _combat;
        private Label3D _healthLabel;
        private Label3D _modeLabel;
        private Node3D _player;
        
        private MeshInstance3D _mesh;
        private StandardMaterial3D _mat;
        
        public override void _Ready()
        {
            _health = GetNodeOrNull<HealthSystem>("HealthSystem");
            _combat = GetNodeOrNull<MeleeCombat>("MeleeCombat");
            _healthLabel = GetNodeOrNull<Label3D>("HealthLabel");
            _modeLabel = GetNodeOrNull<Label3D>("ModeLabel");
            
            _player = GetTree().Root.GetNodeOrNull<Node3D>("TestArena/Player");
            
            _mesh = GetNode<MeshInstance3D>("MeshInstance3D");
            var originalMat = _mesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
            _mat = (StandardMaterial3D)originalMat.Duplicate();
            _mesh.MaterialOverride = _mat;
            
            if (_health != null)
            {
                _health.HealthChanged += OnHealthChanged;
                _health.Died += OnDied;
                UpdateHealthLabel(_health.MaxHealth, _health.MaxHealth);
            }
            
            UpdateModeLabel();
        }

        private void UpdateModeLabel()
        {
            if (_modeLabel == null) return;
            switch (Mode)
            {
                case DummyMode.Passive:
                    _modeLabel.Text = "[ Passive Dummy ]\nDoes nothing (punch/throw bag)";
                    _modeLabel.Modulate = new Color(0.4f, 0.8f, 1f);
                    break;
                case DummyMode.Aggressive:
                    _modeLabel.Text = "[ Aggressive Dummy ]\nAttacks every 4s - Practice Parry [F]";
                    _modeLabel.Modulate = new Color(1f, 0.3f, 0.3f);
                    break;
                case DummyMode.Defensive:
                    _modeLabel.Text = "[ Defensive Dummy ]\nParries attacks - Turn away to Feint!";
                    _modeLabel.Modulate = new Color(1f, 0.85f, 0.2f);
                    break;
            }
        }
        
        private void OnHealthChanged(float current, float max)
        {
            UpdateHealthLabel(current, max);
        }
        
        private void UpdateHealthLabel(float current, float max)
        {
            if (_healthLabel != null)
            {
                _healthLabel.Text = $"HP: {current}/{max}";
                float pct = current / max;
                if (pct > 0.5f) _healthLabel.Modulate = new Color(0.2f, 1f, 0.3f);
                else if (pct > 0.25f) _healthLabel.Modulate = new Color(1f, 0.8f, 0.1f);
                else _healthLabel.Modulate = new Color(1f, 0.2f, 0.2f);
            }
        }
        
        private void OnDied()
        {
            QueueFree();
        }
        
        private float _attackTimer = 0f;
        
        public override void _Process(double delta)
        {
            if (_combat == null) return;
            
            // Handle capsule color indicator
            if (_combat.IsStunned) _mat.AlbedoColor = new Color(1f, 1f, 0f); // Yellow
            else if (_combat.IsParrying) _mat.AlbedoColor = new Color(0f, 0f, 1f); // Blue
            else if (_combat.IsWindingUp) _mat.AlbedoColor = new Color(1f, 0f, 0f); // Red
            else
            {
                _mat.AlbedoColor = new Color(1f, 1f, 1f); // Default White color when idle
            }
            
            if (Mode == DummyMode.Aggressive)
            {
                _attackTimer += (float)delta;
                
                if (_attackTimer >= 4.0f)
                {
                    _attackTimer = 0f;
                    _combat.StartAttack();
                }
            }
            else if (Mode == DummyMode.Defensive && _player != null)
            {
                var playerMelee = _player.GetNodeOrNull<MeleeCombat>("MeleeCombat");
                if (playerMelee != null && playerMelee.IsWindingUp)
                {
                    if (GlobalPosition.DistanceTo(_player.GlobalPosition) < 3.5f)
                    {
                        Vector3 dirToDummy = (GlobalPosition - _player.GlobalPosition).Normalized();
                        Vector3 playerForward = -_player.GlobalTransform.Basis.Z.Normalized();
                        
                        if (playerForward.Dot(dirToDummy) > 0.5f)
                        {
                            _combat.Parry();
                        }
                    }
                }
            }
        }
    }
}
