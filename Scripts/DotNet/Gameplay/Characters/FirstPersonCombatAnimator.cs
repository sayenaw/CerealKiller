using Godot;
using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Teams;

namespace Gameplay.Characters
{
    public partial class FirstPersonCombatAnimator : Node3D
    {
        private PlayerCharacter _owner;
        private MeleeCombat _melee;

        private Node3D _armsRoot;
        private Node3D _armsModel;
        private AnimationPlayer _animPlayer;
        private Skeleton3D _skeleton;
        private MeshInstance3D _armsMeshInst;
        private readonly List<ArtistMaterialSlot> _matSlots = new();

        private Node3D _parryRingRoot;
        private MeshInstance3D _parryShield;
        private MeshInstance3D _parryAccent;
        private StandardMaterial3D _shieldMat;
        private StandardMaterial3D _shieldAccentMat;

        private Node3D _stunEffectRoot;
        private StandardMaterial3D _stunRingMat;
        private StandardMaterial3D _stunSparkMat;

        private int _boneUpperArmL = -1;
        private int _boneUpperArmR = -1;
        private int _boneForearmR = -1;
        private int _boneHandR = -1;
        private int _boneMid1R = -1;
        private int _boneMid2R = -1;
        private int _boneMid3R = -1;
        private int _boneRing1R = -1;
        private int _boneRing2R = -1;
        private int _bonePinky1R = -1;
        private int _bonePinky2R = -1;
        private int _boneThumb1R = -1;

        private string _activeModelPath = "";
        private string _currentAnim = "";
        private float _standHeight = 1.45f;
        private float _rawHeight = HumanoidVisualController.GirlRawHeight;
        private float _shoulderBoneY = 0.42f;
        private float _fpBodyScale = 2.3f;
        private Color _baseColor = new(0.96f, 0.50f, 0.14f);

        private float _bobTime = 0f;
        private float _lightTimer = 0f;
        private float _lightDuration = 0.28f;
        private float _heavyTimer = 0f;
        private float _heavyDuration = 0.44f;
        private float _parrySuccessTimer = 0f;
        private float _parryBlend = 0f;
        private bool _wasParrying = false;
        private float _windupBlend = 0f;
        private float _stunBlend = 0f;
        private float _pointBlend = 0f;
        private bool _bound = false;

        public bool IsIndexFingerVisible => _pointBlend > 0.15f;
        public bool HasRiggedArms => _skeleton != null && _armsMeshInst != null;
        public string ActiveModelPath => _activeModelPath;

        public override void _Ready()
        {
            _armsRoot = new Node3D { Name = "RiggedArmsRoot" };
            AddChild(_armsRoot);

            _parryRingRoot = new Node3D
            {
                Name = "ParryRingRoot",
                Position = new Vector3(0f, -0.04f, -0.60f),
                Visible = false
            };
            AddChild(_parryRingRoot);

            _shieldMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.32f, 0.86f, 1.0f, 0.30f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(0.32f, 0.86f, 1.0f),
                EmissionEnergyMultiplier = 1.15f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            _shieldAccentMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.38f, 0.90f, 1.0f, 0.14f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(0.38f, 0.90f, 1.0f),
                EmissionEnergyMultiplier = 0.95f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            _parryShield = new MeshInstance3D
            {
                Name = "ParryShieldRing",
                Mesh = new TorusMesh { InnerRadius = 0.245f, OuterRadius = 0.264f, Rings = 48, RingSegments = 16 },
                MaterialOverride = _shieldMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            };
            _parryRingRoot.AddChild(_parryShield);

            _parryAccent = new MeshInstance3D
            {
                Name = "ParryShieldAccent",
                Mesh = new TorusMesh { InnerRadius = 0.282f, OuterRadius = 0.290f, Rings = 48, RingSegments = 12 },
                MaterialOverride = _shieldAccentMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            };
            _parryRingRoot.AddChild(_parryAccent);

            // Sleek FPS-only stunned indicator (translucent amber ring + 4 orbiting golden diamond motes)
            _stunEffectRoot = new Node3D
            {
                Name = "StunEffectRoot",
                Position = new Vector3(0f, -0.02f, -0.58f),
                Visible = false
            };
            AddChild(_stunEffectRoot);

            _stunRingMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.76f, 0.18f, 0.24f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.74f, 0.16f),
                EmissionEnergyMultiplier = 1.15f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            _stunSparkMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.88f, 0.32f, 0.42f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.86f, 0.28f),
                EmissionEnergyMultiplier = 1.4f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            var stunRing = new MeshInstance3D
            {
                Name = "StunRing",
                Mesh = new TorusMesh { InnerRadius = 0.272f, OuterRadius = 0.285f, Rings = 48, RingSegments = 14 },
                MaterialOverride = _stunRingMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f)
            };
            _stunEffectRoot.AddChild(stunRing);

            var sparkMesh = new BoxMesh { Size = new Vector3(0.032f, 0.032f, 0.006f) };
            Vector3[] sparkPos =
            {
                new(0.28f, 0f, 0f),
                new(-0.28f, 0f, 0f),
                new(0f, 0.28f, 0f),
                new(0f, -0.28f, 0f)
            };
            for (int i = 0; i < sparkPos.Length; i++)
            {
                _stunEffectRoot.AddChild(new MeshInstance3D
                {
                    Name = $"StunSpark{i}",
                    Mesh = sparkMesh,
                    MaterialOverride = _stunSparkMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = sparkPos[i],
                    Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.25f)
                });
            }
        }

        public void Bind(PlayerCharacter owner, MeleeCombat melee)
        {
            if (_bound && _melee != null && IsInstanceValid(_melee))
            {
                _melee.AttackExecuted -= OnAttackExecuted;
                _melee.ParrySucceeded -= OnParrySucceeded;
            }

            _owner = owner;
            _melee = melee;

            if (_melee != null)
            {
                _melee.AttackExecuted += OnAttackExecuted;
                _melee.ParrySucceeded += OnParrySucceeded;
            }

            _bound = true;
            Visible = _owner != null && _owner.IsMultiplayerAuthority() && !_owner.IsDead;
        }

        public override void _ExitTree()
        {
            if (_melee != null && IsInstanceValid(_melee))
            {
                _melee.AttackExecuted -= OnAttackExecuted;
                _melee.ParrySucceeded -= OnParrySucceeded;
            }
        }

        public void ApplyTeamColor(Color teamColor)
        {
            TeamRole t = _owner != null ? _owner.Team : TeamRole.Kid;
            int v = _owner != null ? _owner.CharacterVariant : 0;
            float h = TeamConfig.Get(t).StandHeight;
            ApplyCharacterModel(t, v, h, teamColor);
        }

        public void ApplyTeamStyle(TeamRole team, Color teamColor)
        {
            int v = _owner != null ? _owner.CharacterVariant : 0;
            float h = TeamConfig.Get(team).StandHeight;
            ApplyCharacterModel(team, v, h, teamColor);
        }

        public void ApplyCharacterModel(TeamRole team, int variantIndex, float targetStandHeight, Color teamColor)
        {
            _baseColor = teamColor;
            _standHeight = targetStandHeight;
            var (path, rawH) = HumanoidVisualController.ResolveCharacterModel(team, variantIndex);
            _rawHeight = rawH;

            if (_armsRoot == null) return;
            if (_activeModelPath == path && _armsModel != null && IsInstanceValid(_armsModel))
            {
                UpdateArmsRootRestTransform();
                return;
            }

            if (_armsModel != null && IsInstanceValid(_armsModel))
            {
                _armsModel.QueueFree();
                _armsModel = null;
            }

            _matSlots.Clear();
            _armsMeshInst = null;
            _skeleton = null;
            _animPlayer = null;
            _currentAnim = "";

            PackedScene scene = HumanoidVisualController.LoadModelScene(path);
            if (scene == null) return;

            _activeModelPath = path;
            _armsModel = scene.Instantiate<Node3D>();
            _armsModel.Name = "ArmsModel";
            // Rotate 180° around Y so model forward matches CameraPivot (-Z)
            _armsModel.Rotation = new Vector3(0f, Mathf.Pi, 0f);
            _armsRoot.AddChild(_armsModel);

            _animPlayer = FindFirst<AnimationPlayer>(_armsModel);
            _skeleton = FindFirst<Skeleton3D>(_armsModel);
            _armsMeshInst = FindFirst<MeshInstance3D>(_armsModel);

            if (_animPlayer != null)
            {
                _animPlayer.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            }

            if (_animPlayer != null && _skeleton != null)
            {
                CharacterMeshFilter.EnsureGuardIdleAnimation(_animPlayer, _skeleton);
                foreach (string animName in _animPlayer.GetAnimationList())
                {
                    var a = _animPlayer.GetAnimation(animName);
                    if (a == null) continue;
                    if (animName is "Parry" or "Punch" or "Kick" or "Damaged" or "Jump")
                    {
                        a.LoopMode = Animation.LoopModeEnum.None;
                    }
                    else if (animName is "Idle" or "Jog" or "Sprint" or "Sneak" or "Sneak2" or "SneakIdle")
                    {
                        a.LoopMode = Animation.LoopModeEnum.Linear;
                    }
                }
            }

            if (_armsMeshInst != null && _skeleton != null && _armsMeshInst.Mesh is ArrayMesh srcMesh)
            {
                ArrayMesh armsMesh = CharacterMeshFilter.GetFilteredMesh(path, srcMesh, _skeleton, armsOnly: true);
                _armsMeshInst.Mesh = armsMesh;
                _armsMeshInst.MaterialOverride = null;
                _armsMeshInst.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                _armsMeshInst.Layers = 1u;
                _matSlots.AddRange(CharacterMeshFilter.ConvertArtistMaterials(_armsMeshInst, armsMesh, allowShaderOutline: false));
            }

            if (_skeleton != null)
            {
                _boneUpperArmL = _skeleton.FindBone("arm_stretch.l");
                _boneUpperArmR = _skeleton.FindBone("arm_stretch.r");
                _boneForearmR = _skeleton.FindBone("forearm_stretch.r");
                _boneHandR = _skeleton.FindBone("hand.r");
                _boneMid1R = _skeleton.FindBone("middle1.r");
                _boneMid2R = _skeleton.FindBone("middle2.r");
                _boneMid3R = _skeleton.FindBone("middle3.r");
                _boneRing1R = _skeleton.FindBone("ring1.r");
                _boneRing2R = _skeleton.FindBone("ring2.r");
                _bonePinky1R = _skeleton.FindBone("pinky1.r");
                _bonePinky2R = _skeleton.FindBone("pinky2.r");
                _boneThumb1R = _skeleton.FindBone("thumb1.r");
                _shoulderBoneY = _boneUpperArmR >= 0
                    ? _skeleton.GetBoneGlobalRest(_boneUpperArmR).Origin.Y
                    : _rawHeight * 0.70f;
            }
            else
            {
                _shoulderBoneY = _rawHeight * 0.70f;
            }

            UpdateArmsRootRestTransform();
            PlayAnim("Idle", 0.0, forceRestart: true);
            _animPlayer?.Advance(0.0);
        }

        private void UpdateArmsRootRestTransform()
        {
            if (_armsRoot == null) return;
            _fpBodyScale = Mathf.Max(_standHeight / Mathf.Max(_rawHeight, 0.05f), 0.1f);
            _armsRoot.Scale = Vector3.One * _fpBodyScale;
        }

        private Vector3 GetBaseArmsOffset()
        {
            // Place the cut shoulder seam behind the camera so hollow shoulders are never visible.
            // Guard models have longer sleeves/arms, so nudge slightly lower & further back to match Kid framing.
            if (_owner != null && _owner.Team == TeamRole.Guard)
            {
                return new Vector3(0f, -0.34f - (_shoulderBoneY * _fpBodyScale), 0.14f);
            }
            return new Vector3(0f, -0.22f - (_shoulderBoneY * _fpBodyScale), 0.09f);
        }

        private void OnAttackExecuted(bool isHeavy)
        {
            if (isHeavy)
            {
                _heavyTimer = _heavyDuration;
                _lightTimer = 0f;
                PlayAnim("Punch", 0.04, forceRestart: true);
            }
            else
            {
                _lightTimer = _lightDuration;
                PlayAnim("Punch", 0.04, forceRestart: true);
            }
        }

        private void OnParrySucceeded()
        {
            _parrySuccessTimer = 0.34f;
        }

        public override void _Process(double delta)
        {
            if (_owner == null || !IsInstanceValid(_owner) || !_owner.IsMultiplayerAuthority())
            {
                Visible = false;
                return;
            }

            if (_owner.IsDead)
            {
                Visible = false;
                return;
            }

            if (_armsRoot == null) return;

            float dt = (float)delta;
            if (_lightTimer > 0f) _lightTimer = Mathf.Max(0f, _lightTimer - dt);
            if (_heavyTimer > 0f) _heavyTimer = Mathf.Max(0f, _heavyTimer - dt);
            if (_parrySuccessTimer > 0f) _parrySuccessTimer = Mathf.Max(0f, _parrySuccessTimer - dt);

            float horizSpeed = new Vector2(_owner.Velocity.X, _owner.Velocity.Z).Length();
            float bobFreq = horizSpeed > 5.0f ? 11.0f : (horizSpeed > 0.3f ? 7.0f : 1.6f);
            float bobAmp = horizSpeed > 5.0f ? 0.018f : (horizSpeed > 0.3f ? 0.010f : 0.004f);
            _bobTime += dt * bobFreq;

            Vector3 bobOffset = new(
                Mathf.Cos(_bobTime * 0.5f) * bobAmp * 0.6f,
                Mathf.Sin(_bobTime) * bobAmp,
                0f);

            bool isParrying = _melee != null && _melee.IsParrying;
            bool justStartedParry = isParrying && !_wasParrying;
            _wasParrying = isParrying;
            bool isWindingUp = _melee != null && _melee.IsWindingUp;
            bool isStunned = _melee != null && _melee.IsStunned;
            bool isPointing = _owner.IsPointing && !_owner.HasArtifact && !isParrying && !isWindingUp && !isStunned;

            _parryBlend = Mathf.MoveToward(_parryBlend, isParrying ? 1f : 0f, dt * 11f);
            _windupBlend = Mathf.MoveToward(_windupBlend, isWindingUp ? 1f : 0f, dt * 8f);
            _stunBlend = Mathf.MoveToward(_stunBlend, isStunned ? 1f : 0f, dt * 9f);
            _pointBlend = Mathf.MoveToward(_pointBlend, isPointing ? 1f : 0f, dt * 12f);

            // Base camera-relative offset for the same-body rigged arms
            Vector3 targetPos = GetBaseArmsOffset() + bobOffset;
            Vector3 targetRot = Vector3.Zero;

            // Default lowered rest pose when idle empty-handed (hands rest cleanly down out of view)
            if (!_owner.HasArtifact && !isParrying && !isWindingUp && _heavyTimer <= 0f && _lightTimer <= 0f && !isPointing)
            {
                targetPos.Y -= 0.05f;
            }

            if (_owner.HasArtifact && !isParrying && !isWindingUp && _heavyTimer <= 0f && _lightTimer <= 0f)
            {
                if (HasAnim("Cereal grab"))
                {
                    targetPos += new Vector3(0.0f, -0.05f, -0.18f);
                }
                else
                {
                    targetPos += new Vector3(0.0f, -0.06f, -0.06f);
                }
            }

            Color tintColor = _baseColor;
            float tintAmount = 0f;
            float emissionBoost = 0.06f;

            string targetAnim = "Idle";
            float animSpeed = 1.0f;

            if (isStunned)
            {
                targetAnim = HasAnim("Damaged") ? "Damaged" : "Idle";
                float wob = Mathf.Sin(Time.GetTicksMsec() * 0.026f) * 0.03f;
                targetPos += new Vector3(wob, -0.06f, 0.04f);
                tintColor = new Color(1.0f, 0.92f, 0.18f);
                tintAmount = 0.45f;
                emissionBoost = 0.30f;
            }
            else if (_parryBlend > 0.05f)
            {
                targetAnim = HasAnim("Parry") ? "Parry" : "Idle";
                targetPos += new Vector3(0f, 0.14f * _parryBlend, -0.06f * _parryBlend);
                tintColor = new Color(0.28f, 0.86f, 1.0f);
                tintAmount = 0.35f * _parryBlend;
                emissionBoost = Mathf.Lerp(0.06f, 0.38f, _parryBlend);
            }
            else if (_windupBlend > 0.05f)
            {
                targetAnim = HasAnim("Punch") ? "Punch" : "Idle";
                animSpeed = 0.25f;
                float ratio = _melee != null ? _melee.AttackHoldRatio : 0.5f;
                float shake = Mathf.Sin(Time.GetTicksMsec() * 0.055f) * 0.014f * ratio;
                targetPos += new Vector3(0.05f * _windupBlend + shake, 0.06f * _windupBlend, 0.03f * _windupBlend);
                targetRot += new Vector3(0.04f * _windupBlend, -0.10f * _windupBlend, 0f);
                tintColor = new Color(1.0f, 0.25f, 0.15f);
                tintAmount = 0.42f * _windupBlend;
                emissionBoost = Mathf.Lerp(0.06f, 0.40f, _windupBlend);
            }
            else if (_heavyTimer > 0f)
            {
                targetAnim = HasAnim("Punch") ? "Punch" : "Idle";
                animSpeed = 1.65f;
                float u = 1f - (_heavyTimer / _heavyDuration);
                float punch = Mathf.Sin(u * Mathf.Pi);
                targetPos += new Vector3(Mathf.Lerp(0.04f, -0.06f, u) * punch, 0.07f * punch, -0.08f * punch);
                targetRot += new Vector3(-0.04f * punch, Mathf.Lerp(-0.08f, 0.12f, u) * punch, 0f);
                tintColor = new Color(1.0f, 0.45f, 0.10f);
                tintAmount = 0.35f * punch;
                emissionBoost = 0.06f + 0.35f * punch;
            }
            else if (_lightTimer > 0f)
            {
                targetAnim = HasAnim("Punch") ? "Punch" : "Idle";
                animSpeed = 2.0f;
                float u = 1f - (_lightTimer / _lightDuration);
                float punch = Mathf.Sin(u * Mathf.Pi);
                targetPos += new Vector3(-0.02f * punch, 0.06f * punch, -0.06f * punch);
                emissionBoost = 0.06f + 0.20f * punch;
            }
            else if (_owner.HasArtifact)
            {
                targetAnim = HasAnim("Cereal grab") ? "Cereal grab" : "Idle";
            }
            else if (horizSpeed > 5.0f && _owner.IsSprintPressed)
            {
                targetAnim = HasAnim("Sprint") ? "Sprint" : "Idle";
            }
            else if (horizSpeed > 0.35f)
            {
                targetAnim = HasAnim("Jog") ? "Jog" : "Idle";
            }

            if (_parrySuccessTimer > 0f)
            {
                float u = 1f - (_parrySuccessTimer / 0.34f);
                float burst = Mathf.Sin(u * Mathf.Pi);
                targetPos += new Vector3(0f, 0.04f * burst, -0.04f * burst);
                tintColor = new Color(1.0f, 0.92f, 0.25f);
                tintAmount = 0.55f * burst;
                emissionBoost = 0.65f;
            }

            bool holdAtEnd = isParrying || isWindingUp || isStunned || _heavyTimer > 0f || _lightTimer > 0f;
            bool forceAnimRestart = isParrying && justStartedParry;
            PlayAnim(targetAnim, blend: isParrying ? 0.05 : 0.10, forceRestart: forceAnimRestart, holdAtEnd: holdAtEnd);
            if (_animPlayer != null)
            {
                _animPlayer.SpeedScale = 1.0f;
                _animPlayer.Advance(dt * animSpeed);
            }

            // Apply Right-Click pointing or Guard two-hand hold overlay AFTER Advance()
            if (_skeleton != null)
            {
                if (_owner.HasArtifact && !HasAnim("Cereal grab") && !isParrying && !isWindingUp && !isStunned && _heavyTimer <= 0f && _lightTimer <= 0f)
                {
                    RaiseArmToward(_boneUpperArmL, new Vector3(-0.28f, -0.10f, 0.95f), 0.85f);
                    RaiseArmToward(_boneUpperArmR, new Vector3(0.28f, -0.10f, 0.95f), 0.85f);
                }
                else if (_pointBlend > 0.001f)
                {
                    RaiseArmForwardToPoint(_boneUpperArmR, _pointBlend);
                    SetBoneTowardRest(_boneForearmR, _pointBlend);
                    SetBoneTowardRest(_boneHandR, _pointBlend);
                    SetBoneTowardRest(_boneMid1R, _pointBlend);
                    SetBoneTowardRest(_boneMid2R, _pointBlend);
                    SetBoneTowardRest(_boneMid3R, _pointBlend);
                    // Negative X rotates finger tips (+Y) toward palm (-Z) in this Blender rig
                    SetBoneRestWithOffset(_boneRing1R, new Vector3(-1.45f, 0f, 0f), _pointBlend);
                    SetBoneRestWithOffset(_boneRing2R, new Vector3(-1.35f, 0f, 0f), _pointBlend);
                    SetBoneRestWithOffset(_bonePinky1R, new Vector3(-1.45f, 0f, 0f), _pointBlend);
                    SetBoneRestWithOffset(_bonePinky2R, new Vector3(-1.35f, 0f, 0f), _pointBlend);
                    SetBoneRestWithOffset(_boneThumb1R, new Vector3(-0.75f, 0f, 0.35f), _pointBlend);
                    targetPos += new Vector3(0.04f * _pointBlend, 0.08f * _pointBlend, -0.03f * _pointBlend);
                }
                else
                {
                    // Curl pointer finger gently toward palm at rest so it NEVER sticks out when not pointing
                    ApplyBlendedBoneRot(_boneMid1R, Quaternion.FromEuler(new Vector3(-0.55f, 0f, 0f)), 1f);
                    ApplyBlendedBoneRot(_boneMid2R, Quaternion.FromEuler(new Vector3(-0.65f, 0f, 0f)), 1f);
                    ApplyBlendedBoneRot(_boneMid3R, Quaternion.FromEuler(new Vector3(-0.45f, 0f, 0f)), 1f);
                }
            }

            float lerpT = Mathf.Clamp(dt * 16f, 0f, 1f);
            _armsRoot.Position = _armsRoot.Position.Lerp(targetPos, lerpT);
            _armsRoot.Rotation = _armsRoot.Rotation.Lerp(targetRot, lerpT);

            // Preserve real artist colors (cel-shaded + jet-black details) normally, blend combat feedback tints cleanly
            bool hasTint = tintAmount > 0.01f;
            Shader opaqueCel = CharacterMeshFilter.OpaqueCelShader;
            Shader fadeCel = CharacterMeshFilter.FadeCelShader;
            for (int i = 0; i < _matSlots.Count; i++)
            {
                _matSlots[i].ApplyAppearance(tintColor, hasTint, 1.0f, opaqueCel, fadeCel);
                if (!hasTint && _matSlots[i].CelMaterial != null)
                {
                    _matSlots[i].CelMaterial.SetShaderParameter("emission_strength", emissionBoost);
                }
            }

            bool showRing = _parryBlend > 0.08f || _parrySuccessTimer > 0f;
            if (_parryRingRoot != null && _shieldMat != null && _shieldAccentMat != null)
            {
                _parryRingRoot.Visible = showRing;
                if (showRing)
                {
                    bool successFlash = _parrySuccessTimer > 0f;
                    if (successFlash)
                    {
                        float u = 1f - (_parrySuccessTimer / 0.34f);
                        float fade = 1f - u;
                        float s = Mathf.Lerp(1.0f, 1.26f, u);
                        _parryRingRoot.Scale = Vector3.One * s;
                        _shieldMat.AlbedoColor = new Color(1.0f, 0.90f, 0.42f, 0.32f * fade);
                        _shieldMat.Emission = new Color(1.0f, 0.88f, 0.38f);
                        _shieldAccentMat.AlbedoColor = new Color(1.0f, 0.92f, 0.55f, 0.16f * fade);
                        _shieldAccentMat.Emission = new Color(1.0f, 0.90f, 0.45f);
                    }
                    else
                    {
                        float breath = 1.0f + 0.02f * Mathf.Sin(Time.GetTicksMsec() * 0.006f);
                        float s = Mathf.Lerp(0.84f, 1.0f, _parryBlend) * breath;
                        _parryRingRoot.Scale = Vector3.One * s;
                        _parryRingRoot.RotateZ(dt * 0.4f);
                        _shieldMat.AlbedoColor = new Color(0.32f, 0.86f, 1.0f, 0.30f * _parryBlend);
                        _shieldMat.Emission = new Color(0.32f, 0.86f, 1.0f);
                        _shieldAccentMat.AlbedoColor = new Color(0.38f, 0.90f, 1.0f, 0.14f * _parryBlend);
                        _shieldAccentMat.Emission = new Color(0.38f, 0.90f, 1.0f);
                    }
                }
            }

            if (_stunEffectRoot != null && _stunRingMat != null && _stunSparkMat != null)
            {
                bool showStun = _stunBlend > 0.05f;
                _stunEffectRoot.Visible = showStun;
                if (showStun)
                {
                    _stunEffectRoot.RotateZ(dt * 1.85f);
                    float breath = 1.0f + 0.025f * Mathf.Sin(Time.GetTicksMsec() * 0.007f);
                    float s = Mathf.Lerp(0.86f, 1.0f, _stunBlend) * breath;
                    _stunEffectRoot.Scale = Vector3.One * s;
                    _stunRingMat.AlbedoColor = new Color(1.0f, 0.76f, 0.18f, 0.24f * _stunBlend);
                    _stunSparkMat.AlbedoColor = new Color(1.0f, 0.88f, 0.32f, 0.42f * _stunBlend);
                }
            }
        }

        private void RaiseArmForwardToPoint(int boneIdx, float weight)
        {
            RaiseArmToward(boneIdx, new Vector3(0.14f, 0.22f, 0.965f), weight);
        }

        private void RaiseArmToward(int boneIdx, Vector3 skeletonAimDir, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;

            // ArmsModel is rotated 180° around Y inside CameraPivot, so skeleton +Z faces CameraPivot -Z (straight forward!)
            Transform3D curGlobal = _skeleton.GetBoneGlobalPose(boneIdx);
            Vector3 curDir = (curGlobal.Basis.Orthonormalized() * Vector3.Up).Normalized();
            Vector3 aimDir = skeletonAimDir.Normalized();
            Quaternion deltaGlobal = new Quaternion(curDir, aimDir).Normalized();

            int parentIdx = _skeleton.GetBoneParent(boneIdx);
            Basis parentGlobal = parentIdx >= 0
                ? _skeleton.GetBoneGlobalPose(parentIdx).Basis.Orthonormalized()
                : Basis.Identity;
            Basis desiredGlobal = (new Basis(deltaGlobal) * curGlobal.Basis.Orthonormalized()).Orthonormalized();
            Basis desiredLocal = (parentGlobal.Inverse() * desiredGlobal).Orthonormalized();

            Quaternion curLocal = _skeleton.GetBonePoseRotation(boneIdx).Normalized();
            Quaternion targetLocal = desiredLocal.GetRotationQuaternion().Normalized();
            _skeleton.SetBonePoseRotation(boneIdx, curLocal.Slerp(targetLocal, w).Normalized());
        }

        private void SetBoneTowardRest(int boneIdx, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;
            Quaternion current = _skeleton.GetBonePoseRotation(boneIdx);
            current = current.LengthSquared() < 0.00001f ? Quaternion.Identity : current.Normalized();
            Quaternion rest = _skeleton.GetBoneRest(boneIdx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            _skeleton.SetBonePoseRotation(boneIdx, current.Slerp(rest, w).Normalized());
        }

        private void SetBoneRestWithOffset(int boneIdx, Vector3 eulerOffset, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;
            Quaternion current = _skeleton.GetBonePoseRotation(boneIdx);
            current = current.LengthSquared() < 0.00001f ? Quaternion.Identity : current.Normalized();
            Quaternion rest = _skeleton.GetBoneRest(boneIdx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion target = (rest * Quaternion.FromEuler(eulerOffset)).Normalized();
            _skeleton.SetBonePoseRotation(boneIdx, current.Slerp(target, w).Normalized());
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

        private bool HasAnim(string name) => _animPlayer != null && _animPlayer.HasAnimation(name);

        private void PlayAnim(string animName, double blend, bool forceRestart, bool holdAtEnd = false)
        {
            if (_animPlayer == null || string.IsNullOrEmpty(animName) || !_animPlayer.HasAnimation(animName)) return;
            if (!forceRestart && _currentAnim == animName && (holdAtEnd || _animPlayer.IsPlaying())) return;
            _currentAnim = animName;
            _animPlayer.Play(animName, customBlend: blend);
        }

        private static T FindFirst<T>(Node root) where T : Node
        {
            if (root is T hit) return hit;
            foreach (Node ch in root.GetChildren())
            {
                var f = FindFirst<T>(ch);
                if (f != null) return f;
            }
            return null;
        }
    }
}
