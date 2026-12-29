using Godot;
using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Teams;

namespace Gameplay.Characters
{
    public partial class HumanoidVisualController : Node3D
    {
        public const float RawMannequinHeight = 1.83f;
        public const string KidModelPath = "res://Assets/Models/Characters/Girl.glb";
        public const float KidRawHeight = 0.623f;
        public const string GuardModelPath = "res://Assets/Models/Characters/Humanoid/AnimationLibrary_Godot_Standard.gltf";
        public const float GuardRawHeight = 1.83f;

        [Export] public float RawModelHeight = 1.83f;
        public bool ShowcaseIdleFullSpeed = false;

        private static PackedScene _kidModelScene;
        private static PackedScene _guardModelScene;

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
        private int _boneHandR = -1;
        private int _boneHead = -1;
        private int _boneNeck = -1;
        private int _boneMid1R = -1;
        private int _boneMid2R = -1;
        private int _boneMid3R = -1;
        private int _boneRing1R = -1;
        private int _boneRing2R = -1;
        private int _bonePinky1R = -1;
        private int _bonePinky2R = -1;
        private int _boneThumb1R = -1;

        private TeamRole? _activeTeamModel = null;
        private bool _isLocalFirstPerson = false;
        private bool _isKidFirstPersonBody = false;
        private bool _isPointing = false;
        private bool _hasArtifact = false;
        private float _cameraPitchRad = 0f;
        private float _pointBlend = 0f;
        private MeleeCombat _lastMelee;
        private Color _lastColor = new(0.96f, 0.50f, 0.14f);
        private float _lastAlpha = 1f;
        private bool _lastVisible = true;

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

            Node searchRoot = GetNodeOrNull<Node>("HumanoidModel") ?? this;
            BindActiveModel(searchRoot);
        }

        private void BindActiveModel(Node searchRoot)
        {
            _meshes.Clear();
            FindMeshesRecursive(searchRoot);
            _animPlayer = FindAnimationPlayerRecursive(searchRoot);
            _skeleton = FindSkeletonRecursive(searchRoot);

            if (_skeleton != null)
            {
                _boneUpperArmL = FindFirstBone(_skeleton, "DEF-upper_arm.L", "arm_stretch.l");
                _boneForearmL = FindFirstBone(_skeleton, "DEF-forearm.L", "forearm_stretch.l");
                _boneUpperArmR = FindFirstBone(_skeleton, "DEF-upper_arm.R", "arm_stretch.r");
                _boneForearmR = FindFirstBone(_skeleton, "DEF-forearm.R", "forearm_stretch.r");
                _boneHandR = FindFirstBone(_skeleton, "DEF-hand.R", "hand.r");
                _boneHead = FindFirstBone(_skeleton, "DEF-head", "head.x");
                _boneNeck = FindFirstBone(_skeleton, "DEF-neck", "neck.x");
                _boneMid1R = FindFirstBone(_skeleton, "middle1.r");
                _boneMid2R = FindFirstBone(_skeleton, "middle2.r");
                _boneMid3R = FindFirstBone(_skeleton, "middle3.r");
                _boneRing1R = FindFirstBone(_skeleton, "ring1.r");
                _boneRing2R = FindFirstBone(_skeleton, "ring2.r");
                _bonePinky1R = FindFirstBone(_skeleton, "pinky1.r");
                _bonePinky2R = FindFirstBone(_skeleton, "pinky2.r");
                _boneThumb1R = FindFirstBone(_skeleton, "thumb1.r");
            }
            else
            {
                _boneUpperArmL = _boneForearmL = _boneUpperArmR = _boneForearmR = -1;
                _boneHandR = _boneHead = _boneNeck = -1;
                _boneMid1R = _boneMid2R = _boneMid3R = -1;
                _boneRing1R = _boneRing2R = _bonePinky1R = _bonePinky2R = _boneThumb1R = -1;
            }

            if (_mat != null)
            {
                for (int i = 0; i < _meshes.Count; i++)
                {
                    _meshes[i].MaterialOverride = _mat;
                }
            }

            ConfigureLocalFirstPerson(_isLocalFirstPerson);
            SetAppearance(_lastColor, _lastAlpha, _lastVisible);

            if (_animPlayer != null)
            {
                foreach (string animName in _animPlayer.GetAnimationList())
                {
                    if (animName.EndsWith("_Loop")
                        || animName is "Idle" or "Walk" or "Jog_Fwd" or "Sprint" or "Crouch_Idle" or "Crouch_Fwd" or "Jump" or "Jog" or "Sneak" or "Sneak2")
                    {
                        var anim = _animPlayer.GetAnimation(animName);
                        if (anim != null)
                        {
                            anim.LoopMode = Animation.LoopModeEnum.Linear;
                        }
                    }
                }

                PlayAnim(PickAnim("Idle_Loop", "Idle", "Sneak2", "Sneak"), blend: 0.0, forceRestart: true);
            }
            else
            {
                GD.PushWarning($"[HumanoidVisualController] No AnimationPlayer found under '{Name}'.");
            }
        }

        public void ApplyTeamVisual(TeamRole team, float targetStandHeight)
        {
            string targetPath = team == TeamRole.Kid ? KidModelPath : GuardModelPath;
            float targetRawHeight = team == TeamRole.Kid ? KidRawHeight : GuardRawHeight;

            Node3D currentModel = GetNodeOrNull<Node3D>("HumanoidModel");
            if (currentModel == null || currentModel.SceneFilePath != targetPath || _activeTeamModel != team)
            {
                if (currentModel != null && currentModel.SceneFilePath != targetPath)
                {
                    currentModel.Name = "OldHumanoidModel";
                    currentModel.QueueFree();
                    currentModel = null;
                }

                if (currentModel == null)
                {
                    PackedScene scene = team == TeamRole.Kid
                        ? (_kidModelScene ??= ResourceLoader.Load<PackedScene>(KidModelPath))
                        : (_guardModelScene ??= ResourceLoader.Load<PackedScene>(GuardModelPath));

                    if (scene != null)
                    {
                        var newModel = scene.Instantiate<Node3D>();
                        newModel.Name = "HumanoidModel";
                        newModel.Transform = new Transform3D(
                            new Basis(new Vector3(-1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, -1f)),
                            Vector3.Zero);
                        AddChild(newModel);
                        currentModel = newModel;
                    }
                }

                _currentAnim = "";
                if (currentModel != null)
                {
                    BindActiveModel(currentModel);
                }
                _activeTeamModel = team;
            }

            RawModelHeight = targetRawHeight;
            ApplyTeamScale(targetStandHeight);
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
            _isLocalFirstPerson = isLocalFirstPerson;
            uint layer = (isLocalFirstPerson && !_isKidFirstPersonBody) ? 2u : 1u;
            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].Layers = layer;
            }
            if (_parryShieldArc != null)
            {
                _parryShieldArc.Layers = layer;
            }
        }

        public void ConfigureKidFirstPersonBody(bool enabled)
        {
            _isKidFirstPersonBody = enabled;
            Position = enabled ? new Vector3(0f, 0f, 0.14f) : Vector3.Zero;

            if (!enabled && _skeleton != null)
            {
                if (_boneHead >= 0) _skeleton.SetBonePoseScale(_boneHead, Vector3.One);
                if (_boneNeck >= 0) _skeleton.SetBonePoseScale(_boneNeck, Vector3.One);
            }

            ConfigureLocalFirstPerson(_isLocalFirstPerson);
        }

        public void SetActionState(bool isPointing, bool hasArtifact, float cameraPitchRad, MeleeCombat melee)
        {
            _isPointing = isPointing;
            _hasArtifact = hasArtifact;
            _cameraPitchRad = cameraPitchRad;
            _lastMelee = melee;
        }

        public void ApplyTeamScale(float targetStandHeight)
        {
            float baseH = RawModelHeight > 0.05f ? RawModelHeight : RawMannequinHeight;
            float factor = Mathf.Max(targetStandHeight / baseH, 0.1f);
            Scale = Vector3.One * factor;
        }

        public void SetAppearance(Color color, float alpha, bool visible)
        {
            _lastColor = color;
            _lastAlpha = alpha;
            _lastVisible = visible;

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
            PlayAnim(PickAnim("Idle_Loop", "Idle", "Sneak2", "Sneak"), blend: 0.0, forceRestart: true);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _parryBlend = Mathf.MoveToward(_parryBlend, _isParryingPose && !_wasDead ? 1f : 0f, dt * 10f);
            bool wantPoint = _isPointing && !_hasArtifact && !_wasDead && !_isParryingPose
                && (_lastMelee == null || (!_lastMelee.IsWindingUp && !_lastMelee.IsStunned));
            _pointBlend = Mathf.MoveToward(_pointBlend, wantPoint ? 1f : 0f, dt * 12f);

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

            if (_skeleton == null) return;

            // True first-person Kid body: shrink head/neck so camera never clips inside pigtails/face
            if (_isKidFirstPersonBody)
            {
                if (_boneHead >= 0) _skeleton.SetBonePoseScale(_boneHead, Vector3.One * 0.001f);
                if (_boneNeck >= 0) _skeleton.SetBonePoseScale(_boneNeck, Vector3.One * 0.001f);
            }
            else
            {
                if (_boneHead >= 0) _skeleton.SetBonePoseScale(_boneHead, Vector3.One);
                if (_boneNeck >= 0) _skeleton.SetBonePoseScale(_boneNeck, Vector3.One);
            }

            // Smoothly overlay raised crossed-forearms X-block parry pose onto the humanoid skeleton
            if (_parryBlend > 0.001f)
            {
                ApplyBlendedBoneRot(_boneUpperArmL, Quaternion.FromEuler(new Vector3(1.15f, -0.35f, -0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmL, Quaternion.FromEuler(new Vector3(0.45f, 0.15f, -1.25f)), _parryBlend);
                ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(1.15f, 0.35f, 0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.45f, -0.15f, 1.25f)), _parryBlend);
            }

            // Right-click pointing gesture (works in BOTH 1st-person Kid and 3rd-person for everyone)
            if (_pointBlend > 0.001f)
            {
                float pitchAdj = Mathf.Clamp(_cameraPitchRad, -0.9f, 0.9f);
                ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(1.38f - pitchAdj * 0.65f, 0.12f, 0.10f)), _pointBlend);
                ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.18f, 0.0f, 0.05f)), _pointBlend);
                ApplyBlendedBoneRot(_boneHandR, Quaternion.FromEuler(new Vector3(-0.08f, 0.0f, 0.0f)), _pointBlend);
                // Curl other fingers while leaving pointer straight
                ApplyBlendedBoneRot(_boneRing1R, Quaternion.FromEuler(new Vector3(1.25f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_boneRing2R, Quaternion.FromEuler(new Vector3(1.1f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_bonePinky1R, Quaternion.FromEuler(new Vector3(1.25f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_bonePinky2R, Quaternion.FromEuler(new Vector3(1.1f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_boneThumb1R, Quaternion.FromEuler(new Vector3(0.65f, 0f, -0.45f)), _pointBlend);
                ApplyBlendedBoneRot(_boneMid1R, Quaternion.Identity, _pointBlend);
                ApplyBlendedBoneRot(_boneMid2R, Quaternion.Identity, _pointBlend);
                ApplyBlendedBoneRot(_boneMid3R, Quaternion.Identity, _pointBlend);
            }
            else if (_isKidFirstPersonBody && !_wasDead && _parryBlend < 0.05f)
            {
                // Lower Kid arms gently while empty-handed idle, raise slightly during attacks/carry
                bool combatActive = _lastMelee != null && (_lastMelee.IsWindingUp || _lastMelee.IsLightAttacking || _heavyFollowThroughTimer > 0f);
                if (combatActive)
                {
                    ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(0.95f - _cameraPitchRad * 0.4f, 0.15f, -0.10f)), 0.72f);
                    ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.45f, 0f, 0.15f)), 0.65f);
                }
                else if (_hasArtifact)
                {
                    ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(0.85f, -0.15f, 0.18f)), 0.65f);
                    ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.55f, 0f, -0.25f)), 0.65f);
                }
                else
                {
                    ApplyBlendedBoneRot(_boneUpperArmL, Quaternion.FromEuler(new Vector3(-0.22f, 0f, -0.06f)), 0.45f);
                    ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(-0.22f, 0f, 0.06f)), 0.45f);
                }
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
                targetAnim = PickAnim("Idle_Loop", "Idle", "Sword_Idle", "Sneak2", "Sneak");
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
                targetAnim = PickAnim("Jump_Loop", "Jump", "Sprint", "Jog");
            }
            else if (isCrouching)
            {
                targetAnim = horizontalSpeed > 0.2f
                    ? PickAnim("Crouch_Fwd_Loop", "Crouch_Fwd", "Sneak", "Sneak2")
                    : PickAnim("Crouch_Idle_Loop", "Crouch_Idle", "Sneak2", "Sneak");
            }
            else if (isSprinting && horizontalSpeed > 4.5f)
            {
                targetAnim = PickAnim("Sprint_Loop", "Sprint", "Jog");
            }
            else if (horizontalSpeed > 2.8f)
            {
                targetAnim = PickAnim("Jog_Fwd_Loop", "Jog_Fwd", "Jog", "Walk_Loop", "Walk");
            }
            else if (horizontalSpeed > 0.25f)
            {
                targetAnim = PickAnim("Walk_Loop", "Walk", "Sneak", "Jog");
            }
            else
            {
                targetAnim = PickAnim("Idle_Loop", "Idle", "Sneak2", "Sneak");
            }

            if (!string.IsNullOrEmpty(targetAnim))
            {
                PlayAnim(targetAnim, blend: 0.14, forceRestart: isOneShot);
            }

            if (_animPlayer != null)
            {
                bool isGirlRigWithoutIdle = !_animPlayer.HasAnimation("Idle_Loop")
                    && !_animPlayer.HasAnimation("Idle")
                    && !_animPlayer.HasAnimation("Crouch_Idle_Loop")
                    && !_animPlayer.HasAnimation("Crouch_Idle");
                _animPlayer.SpeedScale = (isGirlRigWithoutIdle && horizontalSpeed <= 0.15f && !ShowcaseIdleFullSpeed)
                    ? 0.22f
                    : 1.0f;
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
