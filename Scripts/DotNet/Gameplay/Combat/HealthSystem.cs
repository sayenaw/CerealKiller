using Godot;
using System;

namespace Gameplay.Combat
{
    public partial class HealthSystem : Node
    {
        [Export] public float MaxHealth = 100f;
        public float CurrentHealth { get; private set; }
        
        [Signal] public delegate void HealthChangedEventHandler(float newHealth, float maxHealth);
        [Signal] public delegate void DiedEventHandler();
        
        public override void _Ready()
        {
            CurrentHealth = MaxHealth;
        }
        
        public void TakeDamage(float amount)
        {
            if (CurrentHealth <= 0) return;
            
            CurrentHealth -= amount;
            CurrentHealth = Mathf.Max(CurrentHealth, 0);
            
            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
            
            if (CurrentHealth <= 0)
            {
                Die();
            }
        }
        
        public void Heal(float amount)
        {
            if (CurrentHealth <= 0) return;
            
            CurrentHealth += amount;
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
            
            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
        }
        
        private void Die()
        {
            EmitSignal(SignalName.Died);
            // Additional death logic handled by character script
        }
    }
}
