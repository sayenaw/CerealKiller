using Godot;
using Gameplay.Characters;
using Gameplay.Match;
using Gameplay.Teams;

namespace Gameplay.Environment
{
    public partial class ExitZone : Area3D
    {
        public override void _Ready()
        {
            BodyEntered += OnBodyEntered;
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body is PlayerCharacter player && !player.IsDead && player.Team == TeamRole.Kid && player.HasArtifact)
            {
                MatchManager.Instance?.OnKidEscapedWithArtifact(player);
            }
        }
    }
}
