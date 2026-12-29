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

        private const float MaxTorsoTwistRad = 0.96f; // ~55 degrees before lower body follows
        private const float CatchupStopRad = 0.105f;  // ~6 degrees stop threshold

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

        private int _boneSpine01 = -1;
        private int _boneSpine02 = -1;
        private int _boneSpine03 = -1;
        private int _boneShoulderL = -1;
        private int _boneShoulderR = -1;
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

        private Vector3 _spine01LocalUp = Vector3.Up;
        private Vector3 _spine02LocalUp = Vector3.Up;
        private Vector3 _spine03LocalUp = Vector3.Up;
        private Vector3 _neckLocalUp = Vector3.Up;
        private Vector3 _headLocalUp = Vector3.Up;
        private Vector3 _spine03LocalRight = Vector3.Right;
        private Vector3 _headLocalRight = Vector3.Right;

        private TeamRole? _activeTeamModel = null;
        private bool _isLocalFirstPerson = false;
        private bool _isKidFirstPersonBody = false;
        private bool _isCrouching = false;
        private bool _isPointing = false;
        private bool _hasArtifact = false;
        private float _cameraPitchRad = 0f;
        private float _pointBlend = 0f;
        private MeleeCombat _lastMelee;
        private Color _lastColor = new(0.96f, 0.50f, 0.14f);
        private float _lastAlpha = 1f;
        private bool _lastVisible = true;

        private float _lowerBodyYawRad = 0f;
        private bool _lowerBodyInit = false;
        private bool _turningLowerBody = false;
        private float _torsoYawRad = 0f;

        private string _currentAnim = "";
        private bool _wasDead = false;
        private bool _wasWindingUp = false;
        private bool _isParryingPose = false;
        private float _parryBlend = 0f;
        private float _heavyFollowThroughTimer = 0f;

        public string CurrentAnimation => _currentAnim;
        public bool HasAnimation(string name) => _animPlayer != null && _animPlayer.HasAnimation(name);
        public float TorsoYawRad => _torsoYawRad;
        public float LowerBodyYawRad => _lowerBodyYawRad;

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
                _boneSpine01 = FindFirstBone(_skeleton, "DEF-spine.001", "spine_01.x");
                _boneSpine02 = FindFirstBone(_skeleton, "DEF-spine.002", "spine_02.x");
                _boneSpine03 = FindFirstBone(_skeleton, "DEF-spine.003", "spine_03.x");
                _boneShoulderL = FindFirstBone(_skeleton, "DEF-shoulder.L", "shoulder.l");
                _boneShoulderR = FindFirstBone(_skeleton, "DEF-shoulder.R", "shoulder.r");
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

                _spine01LocalUp = ComputeLocalAxis(_boneSpine01, Vector3.Up);
                _spine02LocalUp = ComputeLocalAxis(_boneSpine02, Vector3.Up);
                _spine03LocalUp = ComputeLocalAxis(_boneSpine03, Vector3.Up);
                _neckLocalUp = ComputeLocalAxis(_boneNeck, Vector3.Up);
                _headLocalUp = ComputeLocalAxis(_boneHead, Vector3.Up);
                _spine03LocalRight = ComputeLocalAxis(_boneSpine03, Vector3.Right);
                _headLocalRight = ComputeLocalAxis(_boneHead, Vector3.Right);
            }
            else
            {
                _boneSpine01 = _boneSpine02 = _boneSpine03 = -1;
                _boneShoulderL = _boneShoulderR = -1;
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

        private Vector3 ComputeLocalAxis(int boneIdx, Vector3 skelAxis)
        {
            if (_skeleton == null || boneIdx < 0) return skelAxis;
            Basis b = _skeleton.GetBoneGlobalRest(boneIdx).Basis.Orthonormalized();
            Vector3 local = b.Inverse() * skelAxis;
            return local.LengthSquared() > 0.0001f ? local.Normalized() : skelAxis;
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
                if (_isKidFirstPersonBody)
                {
                    _meshes[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }
            }
            if (_parryShieldArc != null)
            {
                _parryShieldArc.Layers = _isKidFirstPersonBody ? 2u : layer;
            }
        }

        public void ConfigureKidFirstPersonBody(bool enabled)
        {
            _isKidFirstPersonBody = enabled;
            if (enabled)
            {
                Position = new Vector3(0f, _isCrouching ? -0.06f : 0f, _isCrouching ? 0.46f : 0.26f);
                Rotation = Vector3.Zero;
                _torsoYawRad = 0f;
            }
            else
            {
                Position = Vector3.Zero;
                SetUpperBodyBoneScale(Vector3.One);
            }

            ConfigureLocalFirstPerson(_isLocalFirstPerson);
            SetAppearance(_lastColor, _lastAlpha, _lastVisible);
        }

        private void SetUpperBodyBoneScale(Vector3 scale)
        {
            if (_skeleton == null) return;
            if (_boneHead >= 0) _skeleton.SetBonePoseScale(_boneHead, scale);
            if (_boneNeck >= 0) _skeleton.SetBonePoseScale(_boneNeck, scale);
            if (_boneShoulderL >= 0) _skeleton.SetBonePoseScale(_boneShoulderL, scale);
            if (_boneShoulderR >= 0) _skeleton.SetBonePoseScale(_boneShoulderR, scale);
            if (_boneUpperArmL >= 0) _skeleton.SetBonePoseScale(_boneUpperArmL, scale);
            if (_boneUpperArmR >= 0) _skeleton.SetBonePoseScale(_boneUpperArmR, scale);
        }

        public void SetActionState(bool isPointing, bool hasArtifact, float cameraPitchRad, MeleeCombat melee)
        {
            _isPointing = isPointing;
            _hasArtifact = hasArtifact;
            _cameraPitchRad = cameraPitchRad;
            _lastMelee = melee;
        }

        public void UpdateTorsoTurnInPlace(float worldYawRad, float horizontalSpeed, float dt)
        {
            if (_isKidFirstPersonBody || _wasDead)
            {
                _lowerBodyYawRad = worldYawRad;
                _lowerBodyInit = true;
                _turningLowerBody = false;
                _torsoYawRad = 0f;
                Rotation = Vector3.Zero;
                return;
            }

            if (!_lowerBodyInit)
            {
                _lowerBodyYawRad = worldYawRad;
                _lowerBodyInit = true;
                _turningLowerBody = false;
            }
            else if (horizontalSpeed > 0.25f)
            {
                _lowerBodyYawRad = Mathf.LerpAngle(_lowerBodyYawRad, worldYawRad, Mathf.Clamp(dt * 10f, 0f, 1f));
                _turningLowerBody = false;
            }
            else
            {
                float diff = Mathf.Wrap(worldYawRad - _lowerBodyYawRad, -Mathf.Pi, Mathf.Pi);
                if (Mathf.Abs(diff) > MaxTorsoTwistRad)
                {
                    _turningLowerBody = true;
                }

                if (_turningLowerBody)
                {
                    _lowerBodyYawRad = Mathf.LerpAngle(_lowerBodyYawRad, worldYawRad, Mathf.Clamp(dt * 7.5f, 0f, 1f));
                    float rem = Mathf.Abs(Mathf.Wrap(worldYawRad - _lowerBodyYawRad, -Mathf.Pi, Mathf.Pi));
                    if (rem < CatchupStopRad)
                    {
                        _turningLowerBody = false;
                    }
                }
            }

            _torsoYawRad = Mathf.Clamp(Mathf.Wrap(worldYawRad - _lowerBodyYawRad, -Mathf.Pi, Mathf.Pi), -1.15f, 1.15f);
            Rotation = new Vector3(0f, -_torsoYawRad, 0f);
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
            var shadow = (!_isKidFirstPersonBody && show && alpha > 0.35f)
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
            _lowerBodyInit = false;
            _turningLowerBody = false;
            _torsoYawRad = 0f;
            _currentAnim = "";
            if (!_isKidFirstPersonBody) Rotation = Vector3.Zero;
            if (_parryShieldArc != null) _parryShieldArc.Visible = false;
            PlayAnim(PickAnim("Idle_Loop", "Idle", "Sneak2", "Sneak"), blend: 0.0, forceRestart: true);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (_isKidFirstPersonBody)
            {
                Vector3 targetPos = new(0f, _isCrouching ? -0.06f : 0f, _isCrouching ? 0.46f : 0.26f);
                Position = Position.Lerp(targetPos, Mathf.Clamp(dt * 14f, 0f, 1f));
            }

            _parryBlend = Mathf.MoveToward(_parryBlend, _isParryingPose && !_wasDead ? 1f : 0f, dt * 10f);
            bool wantPoint = _isPointing && !_hasArtifact && !_wasDead && !_isParryingPose
                && (_lastMelee == null || (!_lastMelee.IsWindingUp && !_lastMelee.IsStunned));
            _pointBlend = Mathf.MoveToward(_pointBlend, wantPoint ? 1f : 0f, dt * 12f);

            if (_parryShieldArc != null)
            {
                bool show = _parryBlend > 0.1f && !_wasDead && !_isKidFirstPersonBody;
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

            if (_isKidFirstPersonBody)
            {
                // Shrink upper body so camera-locked FirstPersonHands render cleanly with zero clipping
                SetUpperBodyBoneScale(Vector3.One * 0.001f);
                return;
            }

            SetUpperBodyBoneScale(Vector3.One);

            // Third-person torso-only look-around twist (legs stay planted until >55°)
            if (!_wasDead && Mathf.Abs(_torsoYawRad) > 0.002f)
            {
                ApplyAxisTwist(_boneSpine01, _spine01LocalUp, _torsoYawRad * 0.20f);
                ApplyAxisTwist(_boneSpine02, _spine02LocalUp, _torsoYawRad * 0.25f);
                ApplyAxisTwist(_boneSpine03, _spine03LocalUp, _torsoYawRad * 0.25f);
                ApplyAxisTwist(_boneNeck, _neckLocalUp, _torsoYawRad * 0.15f);
                ApplyAxisTwist(_boneHead, _headLocalUp, _torsoYawRad * 0.15f);
            }

            if (!_wasDead && Mathf.Abs(_cameraPitchRad) > 0.02f)
            {
                float p = Mathf.Clamp(_cameraPitchRad, -0.8f, 0.8f);
                ApplyAxisTwist(_boneSpine03, _spine03LocalRight, p * 0.20f);
                ApplyAxisTwist(_boneHead, _headLocalRight, p * 0.35f);
            }

            // Smoothly overlay raised crossed-forearms X-block parry pose onto the humanoid skeleton
            if (_parryBlend > 0.001f)
            {
                ApplyBlendedBoneRot(_boneUpperArmL, Quaternion.FromEuler(new Vector3(1.15f, -0.35f, -0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmL, Quaternion.FromEuler(new Vector3(0.45f, 0.15f, -1.25f)), _parryBlend);
                ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(1.15f, 0.35f, 0.55f)), _parryBlend);
                ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.45f, -0.15f, 1.25f)), _parryBlend);
            }

            // Third-person Right-Click pointing gesture + rest-pose finger curl fix on Girl.glb
            if (_pointBlend > 0.001f)
            {
                float pitchAdj = Mathf.Clamp(_cameraPitchRad, -0.9f, 0.9f);
                ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(1.38f - pitchAdj * 0.65f, 0.12f, 0.10f)), _pointBlend);
                ApplyBlendedBoneRot(_boneForearmR, Quaternion.FromEuler(new Vector3(0.18f, 0.0f, 0.05f)), _pointBlend);
                ApplyBlendedBoneRot(_boneHandR, Quaternion.FromEuler(new Vector3(-0.08f, 0.0f, 0.0f)), _pointBlend);
                ApplyBlendedBoneRot(_boneRing1R, Quaternion.FromEuler(new Vector3(1.25f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_boneRing2R, Quaternion.FromEuler(new Vector3(1.1f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_bonePinky1R, Quaternion.FromEuler(new Vector3(1.25f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_bonePinky2R, Quaternion.FromEuler(new Vector3(1.1f, 0f, 0f)), _pointBlend);
                ApplyBlendedBoneRot(_boneThumb1R, Quaternion.FromEuler(new Vector3(0.65f, 0f, -0.45f)), _pointBlend);
            }
            else if (!_wasDead && _boneMid1R >= 0)
            {
                // Relax/curl Girl.glb pointer finger at rest so it is NOT permanently extended
                float restCurl = 1f - _pointBlend;
                ApplyBlendedBoneRot(_boneMid1R, Quaternion.FromEuler(new Vector3(0.55f, 0f, 0f)), restCurl);
                ApplyBlendedBoneRot(_boneMid2R, Quaternion.FromEuler(new Vector3(0.65f, 0f, 0f)), restCurl);
                ApplyBlendedBoneRot(_boneMid3R, Quaternion.FromEuler(new Vector3(0.45f, 0f, 0f)), restCurl);
            }
        }

        private void ApplyAxisTwist(int boneIdx, Vector3 localAxis, float angleRad)
        {
            if (boneIdx < 0 || _skeleton == null || Mathf.Abs(angleRad) < 0.0005f) return;
            Quaternion axisRot = new Quaternion(localAxis.Normalized(), angleRad).Normalized();
            ApplyBlendedBoneRot(boneIdx, axisRot, 1f);
        }

        private void ApplyBlendedBoneRot(int boneIdx, Quaternion targetOffset, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;

            Quaternion current = _skeleton.GetBonePoseRotation(boneIdx);
            current = current.LengthSquared() < 0.00001f ? Quaternion.Identity : current.Normalized();
            Quaternion offset = targetOffset.LengthSquared() < 0.00001f ? Quaternion.Identity : targetOffset.Normalized();
            Quaternion target = (current * offset).Normalized();
            _skeleton.SetBonePoseRotation(boneIdx, current.Slerp(target, w).Normalized());
        }

        public void UpdateAnimation(
            float horizontalSpeed,
            bool isOnFloor,
            bool isCrouching,
            bool isSprinting,
            MeleeCombat melee,
            bool isDead)
        {
            _isCrouching = isCrouching;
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
