using Godot;
using System;

namespace Gameplay.Combat
{
    public partial class MeleeCombat : Node
    {
        [Export] public float WindupTime = 0.6f;
        [Export] public float Damage = 30f;
        [Export] public float ParryCooldown = 2.0f;
        [Export] public float ParryWindow = 1.0f;
        [Export] public ShapeCast3D Hitbox;
        
        // These need to be synchronized visually
        [Export] public bool IsParrying { get; private set; } = false;
        [Export] public bool IsWindingUp { get; private set; } = false;
        [Export] public bool IsStunned { get; private set; } = false;
        
        private float _parryTimer = 0f;
        private float _windupTimer = 0f;
        private float _stunTimer = 0f;
        private Node3D _owner;
        
        public override void _Ready()
        {
            _owner = GetParent<Node3D>();
        }
        
        public override void _Process(double delta)
        {
            // Only server processes the actual timing logic
            if (Multiplayer.IsServer())
            {
                if (IsStunned)
                {
                    _stunTimer -= (float)delta;
                    if (_stunTimer <= 0)
                    {
                        IsStunned = false;
                    }
                    return;
                }
                
                if (_parryTimer > 0)
                    _parryTimer -= (float)delta;
                    
                if (IsWindingUp)
                {
                    _windupTimer += (float)delta;
                    if (_windupTimer >= WindupTime)
                    {
                        ExecuteAttack();
                    }
                }
            }
        }
        
        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcStartAttack()
        {
            if (!Multiplayer.IsServer()) return;
            
            if (IsWindingUp || IsParrying || IsStunned) return;
            IsWindingUp = true;
            _windupTimer = 0f;
        }
        
        public void ApplyStun(float duration)
        {
            if (!Multiplayer.IsServer()) return;
            
            IsStunned = true;
            _stunTimer = duration;
            IsWindingUp = false;
            IsParrying = false;
            _windupTimer = 0f;
        }
        
        private void ExecuteAttack()
        {
            IsWindingUp = false;
            _windupTimer = 0f;
            
            if (Hitbox != null)
            {
                Hitbox.ForceShapecastUpdate();
                for (int i = 0; i < Hitbox.GetCollisionCount(); i++)
                {
                    var collider = Hitbox.GetCollider(i);
                    if (collider is Node3D target && target != _owner)
                    {
                        var targetCombat = target.GetNodeOrNull<MeleeCombat>("MeleeCombat");
                        var targetHealth = target.GetNodeOrNull<HealthSystem>("HealthSystem");
                        
                        if (targetCombat != null && targetCombat.IsParrying)
                        {
                            Vector3 dirToTarget = (target.GlobalPosition - _owner.GlobalPosition).Normalized();
                            Vector3 targetForward = -target.GlobalTransform.Basis.Z.Normalized();
                            
                            if (targetForward.Dot(dirToTarget) < -0.1f)
                            {
                                ApplyStun(2.0f); 
                                break;
                            }
                        }
                        
                        if (targetHealth != null)
                        {
                            // We deal damage server side
                            targetHealth.TakeDamage(Damage);
                        }
                    }
                }
            }
        }
        
        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcParry()
        {
            if (!Multiplayer.IsServer()) return;
            
            if (_parryTimer <= 0 && !IsWindingUp && !IsStunned)
            {
                IsParrying = true;
                _parryTimer = ParryCooldown;
                
                var timer = GetTree().CreateTimer(ParryWindow);
                timer.Timeout += () => 
                {
                    IsParrying = false;
                };
            }
        }

        // Local shortcuts for Dummy AI logic in test arenas
        public void StartAttack() { if (Multiplayer.IsServer()) RpcStartAttack(); }
        public void Parry() { if (Multiplayer.IsServer()) RpcParry(); }
    }
}
