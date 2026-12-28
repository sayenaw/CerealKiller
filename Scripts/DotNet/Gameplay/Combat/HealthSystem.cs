using Godot;
using Gameplay.Characters;

namespace Gameplay.Combat
{
    public partial class HealthSystem : Node
    {
        [Export] public float MaxHealth = 100f;
        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;

        [Signal] public delegate void HealthChangedEventHandler(float newHealth, float maxHealth);
        [Signal] public delegate void DiedEventHandler();

        public override void _Ready()
        {
            CurrentHealth = MaxHealth;
        }

        public void ConfigureMaxHealth(float newMaxHealth, bool resetToFull = true)
        {
            MaxHealth = Mathf.Max(newMaxHealth, 1f);
            CurrentHealth = resetToFull ? MaxHealth : Mathf.Min(CurrentHealth, MaxHealth);
            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
            SyncParentPlayerHealth();
        }

        public void ResetHealth()
        {
            CurrentHealth = MaxHealth;
            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
            SyncParentPlayerHealth();
        }

        public void TakeDamage(float amount)
        {
            if (CurrentHealth <= 0f) return;

            CurrentHealth -= amount;
            CurrentHealth = Mathf.Max(CurrentHealth, 0f);

            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
            SyncParentPlayerHealth();

            if (CurrentHealth <= 0f)
            {
                Die();
            }
        }

        public void Heal(float amount)
        {
            if (CurrentHealth <= 0f) return;

            CurrentHealth += amount;
            CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);

            EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
            SyncParentPlayerHealth();
        }

        private void SyncParentPlayerHealth()
        {
            if (GetParent() is PlayerCharacter pc && Multiplayer.IsServer())
            {
                pc.BroadcastHealth(CurrentHealth, MaxHealth);
            }
        }

        private void Die()
        {
            EmitSignal(SignalName.Died);
        }
    }
}
