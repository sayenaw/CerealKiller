using Godot;
using System.Collections.Generic;
using Gameplay.Combat;

namespace Gameplay.Characters
{
    public partial class HumanoidVisualController : Node3D
    {
        public const float RawMannequinHeight = 1.83f;

        private readonly List<MeshInstance3D> _meshes = new();
        private AnimationPlayer _animPlayer;
        private StandardMaterial3D _mat;

        private string _currentAnim = "";
        private bool _wasDead = false;
        private bool _wasWindingUp = false;
        private float _heavyFollowThroughTimer = 0f;

        public override void _Ready()
        {
            Node searchRoot = GetNodeOrNull<Node>("HumanoidModel") ?? this;
            FindMeshesRecursive(searchRoot);
            _animPlayer = FindAnimationPlayerRecursive(searchRoot);

            _mat = new StandardMaterial3D
            {
                Roughness = 0.42f,
                Metallic = 0.04f,
                EmissionEnabled = true,
                EmissionEnergyMultiplier = 0.12f
            };

            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].MaterialOverride = _mat;
            }

            if (_animPlayer != null)
            {
                foreach (string animName in _animPlayer.GetAnimationList())
                {
                    if (animName.EndsWith("_Loop"))
                    {
                        var anim = _animPlayer.GetAnimation(animName);
                        if (anim != null)
                        {
                            anim.LoopMode = Animation.LoopModeEnum.Linear;
                        }
                    }
                }

                PlayAnim("Idle_Loop", blend: 0.0, forceRestart: true);
            }
            else
            {
                GD.PushWarning($"[HumanoidVisualController] No AnimationPlayer found under '{Name}'.");
            }
        }

        private void FindMeshesRecursive(Node node)
        {
            if (node is MeshInstance3D mesh)
            {
                _meshes.Add(mesh);
            }

            foreach (Node child in node.GetChildren())
            {
                FindMeshesRecursive(child);
            }
        }

        private static AnimationPlayer FindAnimationPlayerRecursive(Node node)
        {
            if (node is AnimationPlayer ap) return ap;
            foreach (Node child in node.GetChildren())
            {
                var found = FindAnimationPlayerRecursive(child);
                if (found != null) return found;
            }
            return null;
        }

        public void ConfigureLocalFirstPerson(bool isLocalFirstPerson)
        {
            uint layer = isLocalFirstPerson ? 2u : 1u;
            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].Layers = layer;
            }
        }

        public void ApplyTeamScale(float targetStandHeight)
        {
            float factor = Mathf.Max(targetStandHeight / RawMannequinHeight, 0.1f);
            Scale = Vector3.One * factor;
        }

        public void SetAppearance(Color color, float alpha, bool visible)
        {
            if (_mat != null)
            {
                _mat.Transparency = alpha < 0.995f
                    ? BaseMaterial3D.TransparencyEnum.Alpha
                    : BaseMaterial3D.TransparencyEnum.Disabled;
                _mat.AlbedoColor = new Color(color.R, color.G, color.B, alpha);
                _mat.Emission = color;
            }

            bool show = visible && alpha > 0.01f;
            var shadow = (show && alpha > 0.35f)
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;

            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].Visible = show;
                _meshes[i].CastShadow = shadow;
            }
        }

        public void ResetToAlive()
        {
            _wasDead = false;
            _wasWindingUp = false;
            _heavyFollowThroughTimer = 0f;
            _currentAnim = "";
            PlayAnim("Idle_Loop", blend: 0.0, forceRestart: true);
        }

        public void UpdateAnimation(
            float horizontalSpeed,
            bool isOnFloor,
            bool isCrouching,
            bool isSprinting,
            MeleeCombat melee,
            bool isDead)
        {
            if (_animPlayer == null) return;

            float dt = (float)GetProcessDeltaTime();
            if (_heavyFollowThroughTimer > 0f)
            {
                _heavyFollowThroughTimer = Mathf.Max(0f, _heavyFollowThroughTimer - dt);
            }

            if (isDead)
            {
                if (!_wasDead)
                {
                    _wasDead = true;
                    _wasWindingUp = false;
                    _heavyFollowThroughTimer = 0f;
                    PlayAnim("Death01", blend: 0.1, forceRestart: true);
                }
                return;
            }

            bool isWindingUp = melee != null && melee.IsWindingUp;
            if (_wasWindingUp && !isWindingUp)
            {
                _heavyFollowThroughTimer = 0.45f;
            }
            _wasWindingUp = isWindingUp;

            string targetAnim;
            bool isOneShot = false;

            if (melee != null && melee.IsStunned)
            {
                targetAnim = "Hit_Chest";
                isOneShot = _currentAnim != targetAnim;
            }
            else if (melee != null && melee.IsParrying)
            {
                targetAnim = "Sword_Idle";
            }
            else if (isWindingUp)
            {
                targetAnim = "Punch_Enter";
            }
            else if (_heavyFollowThroughTimer > 0f)
            {
                targetAnim = "Punch_Cross";
            }
            else if (melee != null && melee.IsLightAttacking)
            {
                targetAnim = "Punch_Jab";
                isOneShot = _currentAnim != targetAnim;
            }
            else if (!isOnFloor)
            {
                targetAnim = "Jump_Loop";
            }
            else if (isCrouching)
            {
                targetAnim = horizontalSpeed > 0.2f ? "Crouch_Fwd_Loop" : "Crouch_Idle_Loop";
            }
            else if (isSprinting && horizontalSpeed > 4.5f)
            {
                targetAnim = "Sprint_Loop";
            }
            else if (horizontalSpeed > 2.8f)
            {
                targetAnim = "Jog_Fwd_Loop";
            }
            else if (horizontalSpeed > 0.25f)
            {
                targetAnim = "Walk_Loop";
            }
            else
            {
                targetAnim = "Idle_Loop";
            }

            PlayAnim(targetAnim, blend: 0.14, forceRestart: isOneShot);
        }

        private void PlayAnim(string animName, double blend, bool forceRestart)
        {
            if (_animPlayer == null || !_animPlayer.HasAnimation(animName)) return;
            if (!forceRestart && _currentAnim == animName && _animPlayer.IsPlaying()) return;

            _currentAnim = animName;
            _animPlayer.Play(animName, customBlend: blend);
        }
    }
}
