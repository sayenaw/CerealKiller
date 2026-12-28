using Godot;
using System.Collections.Generic;
using Gameplay.Combat;

namespace Gameplay.Characters
{
    public partial class HumanoidVisualController : Node3D
    {
        public const float RawMannequinHeight = 1.83f;
        [Export] public float RawModelHeight = 1.83f;

        private readonly List<MeshInstance3D> _meshes = new();
        private AnimationPlayer _animPlayer;
        private Skeleton3D _skeleton;
        private StandardMaterial3D _mat;
        private MeshInstance3D _parryShieldArc;
        private StandardMaterial3D _parryShieldMat;

        private int _boneUpperArmL = -1;
        private int _boneForearmL = -1;
        private int _boneUpperArmR = -1;
        private int _boneForearmR = -1;

        private string _currentAnim = "";
        private bool _wasDead = false;
        private bool _wasWindingUp = false;
        private bool _isParryingPose = false;
        private float _parryBlend = 0f;
        private float _heavyFollowThroughTimer = 0f;

        public string CurrentAnimation => _currentAnim;
        public bool HasAnimation(string name) => _animPlayer != null && _animPlayer.HasAnimation(name);

        public override void _Ready()
        {
            Node searchRoot = GetNodeOrNull<Node>("HumanoidModel") ?? this;
            FindMeshesRecursive(searchRoot);
            _animPlayer = FindAnimationPlayerRecursive(searchRoot);
            _skeleton = FindSkeletonRecursive(searchRoot);

            if (_skeleton != null)
            {
                _boneUpperArmL = FindFirstBone(_skeleton, "DEF-upper_arm.L", "arm_stretch.l");
                _boneForearmL = FindFirstBone(_skeleton, "DEF-forearm.L", "forearm_stretch.l");
                _boneUpperArmR = FindFirstBone(_skeleton, "DEF-upper_arm.R", "arm_stretch.r");
                _boneForearmR = FindFirstBone(_skeleton, "DEF-forearm.R", "forearm_stretch.r");
            }

            // Third-person translucent parry shield arc shown during Parry guard stance
            _parryShieldMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.28f, 0.92f, 1.0f, 0.52f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(0.25f, 0.92f, 1.0f),
                EmissionEnergyMultiplier = 1.6f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            _parryShieldArc = new MeshInstance3D
            {
                Name = "ParryShieldArc",
                Mesh = new TorusMesh { InnerRadius = 0.28f, OuterRadius = 0.36f, Rings = 24, RingSegments = 12 },
                MaterialOverride = _parryShieldMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, 1.25f, -0.44f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Visible = false
            };
            AddChild(_parryShieldArc);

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
                    if (animName.EndsWith("_Loop") || animName is "Jog" or "Sneak" or "Sneak2" or "Sprint")
                    {
                        var anim = _animPlayer.GetAnimation(animName);
                        if (anim != null)
                        {
                            anim.LoopMode = Animation.LoopModeEnum.Linear;
                        }
                    }
                }

                PlayAnim(PickAnim("Idle_Loop", "Sneak2", "Sneak"), blend: 0.0, forceRestart: true);
            }
            else
            {
                GD.PushWarning($"[HumanoidVisualController] No AnimationPlayer found under '{Name}'.");
            }
        }

        private static int FindFirstBone(Skeleton3D sk, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                int idx = sk.FindBone(names[i]);
                if (idx >= 0) return idx;
            }
            return -1;
        }

        private string PickAnim(params string[] candidates)
        {
            if (_animPlayer == null) return "";
            for (int i = 0; i < candidates.Length; i++)
            {
                if (_animPlayer.HasAnimation(candidates[i])) return candidates[i];
            }
            return "";
        }

        public void PlayForcedLoop(string animName)
        {
            if (_animPlayer == null || !_animPlayer.HasAnimation(animName)) return;
            var anim = _animPlayer.GetAnimation(animName);
            if (anim != null) anim.LoopMode = Animation.LoopModeEnum.Linear;
            PlayAnim(animName, blend: 0.0, forceRestart: true);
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

        private static Skeleton3D FindSkeletonRecursive(Node node)
        {
            if (node is Skeleton3D sk) return sk;
            foreach (Node child in node.GetChildren())
            {
                var found = FindSkeletonRecursive(child);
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
            if (_parryShieldArc != null)
            {
                _parryShieldArc.Layers = layer;
            }
        }

        public void ApplyTeamScale(float targetStandHeight)
        {
            float baseH = RawModelHeight > 0.05f ? RawModelHeight : RawMannequinHeight;
            float factor = Mathf.Max(targetStandHeight / baseH, 0.1f);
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
            _isParryingPose = false;
            _parryBlend = 0f;
            _heavyFollowThroughTimer = 0f;
            _currentAnim = "";
            if (_parryShieldArc != null) _parryShieldArc.Visible = false;
            PlayAnim(PickAnim("Idle_Loop", "Sneak2", "Sneak"), blend: 0.0, forceRestart: true);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _parryBlend = Mathf.MoveToward(_parryBlend, _isParryingPose && !_wasDead ? 1f : 0f, dt * 10f);

            if (_parryShieldArc != null)
            {
                bool show = _parryBlend > 0.1f && !_wasDead;
                _parryShieldArc.Visible = show;
                if (show)
                {
                    float pulse = 1.0f + 0.08f * Mathf.Sin(Time.GetTicksMsec() * 0.018f);
                    _parryShieldArc.Scale = Vector3.One * (pulse * Mathf.Lerp(0.7f, 1.05f, _parryBlend));
                    if (_parryShieldMat != null)
                    {
                        _parryShieldMat.AlbedoColor = new Color(0.28f, 0.92f, 1.0f, 0.55f * _parryBlend);
                    }
                }
            }

            // Smoothly overlay raised crossed-forearms X-block parry pose onto the humanoid skeleton
            if (_skeleton != null && _parryBlend > 0.001f)
            {
                ApplyBlendedBoneRot(_boneUpperArmL, Quaternion.FromEuler(new Vector3(1.15f, -0.35f, -0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmL, Quaternion.FromEuler(new Vector3(0.45f, 0.15f, -1.25f)), _parryBlend);
                ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(1.15f, 0.35f, 0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.45f, -0.15f, 1.25f)), _parryBlend);
            }
        }

        private void ApplyBlendedBoneRot(int boneIdx, Quaternion targetOffset, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            Quaternion current = _skeleton.GetBonePoseRotation(boneIdx);
            _skeleton.SetBonePoseRotation(boneIdx, current.Slerp(current * targetOffset, weight));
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
                _isParryingPose = false;
                if (!_wasDead)
                {
                    _wasDead = true;
                    _wasWindingUp = false;
                    _heavyFollowThroughTimer = 0f;
                    string deathAnim = PickAnim("Death01");
                    if (!string.IsNullOrEmpty(deathAnim)) PlayAnim(deathAnim, blend: 0.1, forceRestart: true);
                    else _animPlayer.Stop(keepState: true);
                }
                return;
            }

            _isParryingPose = melee != null && melee.IsParrying;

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
                targetAnim = PickAnim("Hit_Chest", "Sneak2", "Sneak");
                isOneShot = _currentAnim != targetAnim;
            }
            else if (_isParryingPose)
            {
                targetAnim = PickAnim("Idle_Loop", "Sword_Idle", "Sneak2", "Sneak");
            }
            else if (isWindingUp)
            {
                targetAnim = PickAnim("Punch_Enter", "Sneak", "Sneak2");
            }
            else if (_heavyFollowThroughTimer > 0f)
            {
                targetAnim = PickAnim("Punch_Cross", "Sprint", "Jog");
            }
            else if (melee != null && melee.IsLightAttacking)
            {
                targetAnim = PickAnim("Punch_Jab", "Sprint", "Jog");
                isOneShot = _currentAnim != targetAnim;
            }
            else if (!isOnFloor)
            {
                targetAnim = PickAnim("Jump_Loop", "Sprint", "Jog");
            }
            else if (isCrouching)
            {
                targetAnim = horizontalSpeed > 0.2f
                    ? PickAnim("Crouch_Fwd_Loop", "Sneak", "Sneak2")
                    : PickAnim("Crouch_Idle_Loop", "Sneak2", "Sneak");
            }
            else if (isSprinting && horizontalSpeed > 4.5f)
            {
                targetAnim = PickAnim("Sprint_Loop", "Sprint", "Jog");
            }
            else if (horizontalSpeed > 2.8f)
            {
                targetAnim = PickAnim("Jog_Fwd_Loop", "Jog", "Walk_Loop");
            }
            else if (horizontalSpeed > 0.25f)
            {
                targetAnim = PickAnim("Walk_Loop", "Sneak", "Jog");
            }
            else
            {
                targetAnim = PickAnim("Idle_Loop", "Sneak2", "Sneak");
            }

            if (!string.IsNullOrEmpty(targetAnim))
            {
                PlayAnim(targetAnim, blend: 0.14, forceRestart: isOneShot);
            }
        }

        private void PlayAnim(string animName, double blend, bool forceRestart)
        {
            if (_animPlayer == null || string.IsNullOrEmpty(animName) || !_animPlayer.HasAnimation(animName)) return;
            if (!forceRestart && _currentAnim == animName && _animPlayer.IsPlaying()) return;

            _currentAnim = animName;
            _animPlayer.Play(animName, customBlend: blend);
        }
    }
}
