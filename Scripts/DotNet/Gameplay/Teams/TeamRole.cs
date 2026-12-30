using Godot;

namespace Gameplay.Teams
{
    public enum TeamRole
    {
        Kid = 0,
        Guard = 1
    }

    public interface ITeamMember
    {
        TeamRole Team { get; }
    }

    public readonly struct TeamPreset
    {
        public readonly string DisplayName;
        public readonly Color BaseColor;
        public readonly float StandHeight;
        public readonly float CrouchHeight;
        public readonly float Radius;
        public readonly float MaxHealth;
        public readonly float WalkSpeed;
        public readonly float SprintSpeed;
        public readonly float CrouchSpeed;
        public readonly float JumpVelocity;
        public readonly float MaxStamina;
        public readonly float StaminaRegenRate;
        public readonly float SprintStaminaDrain;
        public readonly float LightDamage;
        public readonly float HeavyDamage;

        public TeamPreset(
            string displayName,
            Color baseColor,
            float standHeight,
            float crouchHeight,
            float radius,
            float maxHealth,
            float walkSpeed,
            float sprintSpeed,
            float crouchSpeed,
            float jumpVelocity,
            float maxStamina,
            float staminaRegenRate,
            float sprintStaminaDrain,
            float lightDamage,
            float heavyDamage)
        {
            DisplayName = displayName;
            BaseColor = baseColor;
            StandHeight = standHeight;
            CrouchHeight = crouchHeight;
            Radius = radius;
            MaxHealth = maxHealth;
            WalkSpeed = walkSpeed;
            SprintSpeed = sprintSpeed;
            CrouchSpeed = crouchSpeed;
            JumpVelocity = jumpVelocity;
            MaxStamina = maxStamina;
            StaminaRegenRate = staminaRegenRate;
            SprintStaminaDrain = sprintStaminaDrain;
            LightDamage = lightDamage;
            HeavyDamage = heavyDamage;
        }
    }

    public static class TeamConfig
    {
        public static readonly TeamPreset Kid = new(
            displayName: "KID",
            baseColor: new Color(0.96f, 0.50f, 0.14f),
            standHeight: 1.45f,
            crouchHeight: 0.85f,
            radius: 0.38f,
            maxHealth: 80f,
            walkSpeed: 4.4f,
            sprintSpeed: 8.2f,
            crouchSpeed: 2.4f,
            jumpVelocity: 7.3f,
            maxStamina: 85f,
            staminaRegenRate: 11f,
            sprintStaminaDrain: 20f,
            lightDamage: 8f,
            heavyDamage: 25f
        );

        public static readonly TeamPreset Guard = new(
            displayName: "GUARD",
            baseColor: new Color(0.22f, 0.52f, 0.92f),
            standHeight: 2.05f,
            crouchHeight: 1.15f,
            radius: 0.52f,
            maxHealth: 140f,
            walkSpeed: 3.9f,
            sprintSpeed: 7.2f,
            crouchSpeed: 1.9f,
            jumpVelocity: 6.7f,
            maxStamina: 145f,
            staminaRegenRate: 9.5f,
            sprintStaminaDrain: 15f,
            lightDamage: 15f,
            heavyDamage: 45f
        );

        public static TeamPreset Get(TeamRole role) => role == TeamRole.Guard ? Guard : Kid;
    }

    public enum CharacterVariant
    {
        Default = 0,
        VariantA = 1,
        VariantB = 2
    }

    public static class GameSessionConfig
    {
        public static TeamRole StartingTeam { get; set; } = TeamRole.Kid;
        public static int PreferredKidVariant { get; set; } = 0;   // 0 = Girl, 1 = Boy
        public static int PreferredGuardVariant { get; set; } = 0; // 0 = Sibil, 1 = Abroo
        public static string SelectedLevelPath { get; set; } = "res://Scenes/MechanicsTestArena.tscn";
        public static string LocalPlayerNickname { get; set; } = "";
        public static bool IsLobbyMatch { get; set; } = false;

        public static string GetSafeNickname(string steamName)
        {
            string trimmed = (LocalPlayerNickname ?? "").Trim();
            if (!string.IsNullOrEmpty(trimmed)) return trimmed.Length > 20 ? trimmed.Substring(0, 20) : trimmed;
            string s = (steamName ?? "").Trim();
            if (!string.IsNullOrEmpty(s) && !string.Equals(s, "Player", System.StringComparison.OrdinalIgnoreCase))
            {
                return s.Length > 20 ? s.Substring(0, 20) : s;
            }
            return "Player";
        }
    }
}
