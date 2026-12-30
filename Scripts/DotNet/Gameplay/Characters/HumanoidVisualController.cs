using Godot;
using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Teams;

namespace Gameplay.Characters
{
    public partial class HumanoidVisualController : Node3D
    {
        public const float RawMannequinHeight = 1.83f;
        public const string GirlModelPath = "res://Assets/Models/Characters/Girl.glb";
        public const float GirlRawHeight = 0.6225f;
        public const string BoyModelPath = "res://Assets/Models/Characters/Boy.glb";
        public const float BoyRawHeight = 0.6339f;
        public const string SibilModelPath = "res://Assets/Models/Characters/Sibil.glb";
        public const float SibilRawHeight = 0.6584f;
        public const string AbrooModelPath = "res://Assets/Models/Characters/Abroo.glb";
        public const float AbrooRawHeight = 0.6584f;

        // Backward-compatible aliases
        public const string KidModelPath = GirlModelPath;
        public const float KidRawHeight = GirlRawHeight;
        public const string GuardModelPath = SibilModelPath;
        public const float GuardRawHeight = SibilRawHeight;

        private const float MaxTorsoTwistRad = 0.96f;
        private const float CatchupStopRad = 0.105f;

        [Export] public float RawModelHeight = GirlRawHeight;
        public bool ShowcaseIdleFullSpeed = false;

        private static readonly Dictionary<string, PackedScene> _sceneCache = new();

        private readonly List<MeshInstance3D> _meshes = new();
        private readonly List<ArrayMesh> _originalMeshes = new();
        private readonly List<List<ArtistMaterialSlot>> _materialSlots = new();
        private readonly Dictionary<int, Quaternion> _cerealHoldUpperPose = new();
        private readonly Dictionary<int, Quaternion> _preOverrideBoneRots = new();
        private float _carryBobTime = 0f;

        private AnimationPlayer _animPlayer;
        private Skeleton3D _skeleton;

        private int _boneSpine01 = -1;
        private int _boneSpine02 = -1;
        private int _boneSpine03 = -1;
        private int _boneShoulderL = -1;
        private int _boneShoulderR = -1;
        private int _boneUpperArmL = -1;
        private int _boneForearmL = -1;
        private int _boneHandL = -1;
        private int _boneMid2L = -1;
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

        private string _activeModelPath = "";
        private TeamRole _activeTeam = TeamRole.Kid;
        private int _activeVariant = 0;
        private bool _isLocalFirstPerson = false;
        private bool _isLocalFpLowerBody = false;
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
        private float _animSpeedScale = 1.0f;
        private bool _wasDead = false;
        private bool _wasWindingUp = false;
        private bool _isParryingPose = false;
        private bool _wasParryingPose = false;
        private bool _wasLightAttacking = false;
        private bool _wasOnFloor = true;
        private float _currentHorizSpeed = 0f;
        private bool _currentIsSprinting = false;
        private float _parryBlend = 0f;
        private float _heavyFollowThroughTimer = 0f;
        private float _lightAnimTimer = 0f;
        private bool _locoMoving = false;
        private bool _locoSprinting = false;
        private bool _locoSneakMoving = false;
        private float _airTime = 0f;

        public string CurrentAnimation => _currentAnim;
        public string ActiveModelPath => _activeModelPath;
        public bool HasAnimation(string name) => _animPlayer != null && _animPlayer.HasAnimation(name);
        public float TorsoYawRad => _torsoYawRad;
        public float LowerBodyYawRad => _lowerBodyYawRad;

        public static (string path, float rawHeight) ResolveCharacterModel(TeamRole team, int variantIndex)
        {
            int v = Mathf.Abs(variantIndex) % 2;
            if (team == TeamRole.Kid)
            {
                return v == 1 ? (BoyModelPath, BoyRawHeight) : (GirlModelPath, GirlRawHeight);
            }
            return v == 1 ? (AbrooModelPath, AbrooRawHeight) : (SibilModelPath, SibilRawHeight);
        }

        public static PackedScene LoadModelScene(string path)
        {
            if (!_sceneCache.TryGetValue(path, out PackedScene scene) || scene == null)
            {
                scene = ResourceLoader.Load<PackedScene>(path);
                if (scene != null) _sceneCache[path] = scene;
            }
            return scene;
        }

        public override void _Ready()
        {
            ProcessPriority = 50;

            Node searchRoot = GetNodeOrNull<Node>("HumanoidModel") ?? this;
            if (searchRoot is Node3D s3 && !string.IsNullOrEmpty(s3.SceneFilePath))
            {
                _activeModelPath = s3.SceneFilePath;
            }
            BindActiveModel(searchRoot);
        }

        private void BindActiveModel(Node searchRoot)
        {
            _meshes.Clear();
            _originalMeshes.Clear();
            _materialSlots.Clear();
            _preOverrideBoneRots.Clear();

            FindMeshesRecursive(searchRoot);
            _animPlayer = FindAnimationPlayerRecursive(searchRoot);
            _skeleton = FindSkeletonRecursive(searchRoot);

            if (_animPlayer != null && _skeleton != null)
            {
                CharacterMeshFilter.EnsureGuardIdleAnimation(_animPlayer, _skeleton);
            }

            // Convert artist GLB materials to cel shading + jet-black eyes/outline fix
            for (int i = 0; i < _meshes.Count; i++)
            {
                ArrayMesh srcMesh = _meshes[i].Mesh as ArrayMesh;
                _originalMeshes.Add(srcMesh);
                _meshes[i].MaterialOverride = null;
                var slots = CharacterMeshFilter.ConvertArtistMaterials(_meshes[i], srcMesh, allowShaderOutline: !_isLocalFpLowerBody);
                _materialSlots.Add(slots);
            }

            if (_animPlayer != null)
            {
                if (_animPlayer.HasAnimation("SneakIdle"))
                {
                    _animPlayer.GetAnimation("SneakIdle").LoopMode = Animation.LoopModeEnum.Linear;
                }
                if (_animPlayer.HasAnimation("Idle"))
                {
                    _animPlayer.GetAnimation("Idle").LoopMode = Animation.LoopModeEnum.Linear;
                }
                if (_animPlayer.HasAnimation("Stunned"))
                {
                    _animPlayer.GetAnimation("Stunned").LoopMode = Animation.LoopModeEnum.None;
                }
            }

            CacheCerealHoldUpperPose();

            if (_skeleton != null)
            {
                _boneSpine01 = FindFirstBone(_skeleton, "DEF-spine.001", "spine_01.x");
                _boneSpine02 = FindFirstBone(_skeleton, "DEF-spine.002", "spine_02.x");
                _boneSpine03 = FindFirstBone(_skeleton, "DEF-spine.003", "spine_03.x");
                _boneShoulderL = FindFirstBone(_skeleton, "DEF-shoulder.L", "shoulder.l");
                _boneShoulderR = FindFirstBone(_skeleton, "DEF-shoulder.R", "shoulder.r");
                _boneUpperArmL = FindFirstBone(_skeleton, "DEF-upper_arm.L", "arm_stretch.l");
                _boneForearmL = FindFirstBone(_skeleton, "DEF-forearm.L", "forearm_stretch.l");
                _boneHandL = FindFirstBone(_skeleton, "DEF-hand.L", "hand.l");
                _boneMid2L = FindFirstBone(_skeleton, "middle2.l");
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
                // HumanoidModel is rotated 180° around Y, so skeleton -X is character Right
                _spine03LocalRight = ComputeLocalAxis(_boneSpine03, Vector3.Left);
                _headLocalRight = ComputeLocalAxis(_boneHead, Vector3.Left);
            }
            else
            {
                _boneSpine01 = _boneSpine02 = _boneSpine03 = -1;
                _boneShoulderL = _boneShoulderR = -1;
                _boneUpperArmL = _boneForearmL = _boneHandL = _boneMid2L = _boneUpperArmR = _boneForearmR = -1;
                _boneHandR = _boneHead = _boneNeck = -1;
                _boneMid1R = _boneMid2R = _boneMid3R = -1;
                _boneRing1R = _boneRing2R = _bonePinky1R = _bonePinky2R = _boneThumb1R = -1;
            }

            ApplyMeshFilterState();
            ConfigureLocalFirstPerson(_isLocalFirstPerson);
            SetAppearance(_lastColor, _lastAlpha, _lastVisible);

            if (_animPlayer != null)
            {
                _animPlayer.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;

                foreach (string animName in _animPlayer.GetAnimationList())
                {
                    var anim = _animPlayer.GetAnimation(animName);
                    if (anim == null) continue;

                    if (animName is "Parry" or "Jump" or "Kick" or "Punch" or "Damaged" or "Death01" or "Cereal grab")
                    {
                        anim.LoopMode = Animation.LoopModeEnum.None;
                    }
                    else if (animName.EndsWith("_Loop")
                        || animName is "Idle" or "Walk" or "Jog_Fwd" or "Sprint" or "Crouch_Idle" or "Crouch_Fwd" or "Jog" or "Sneak" or "Sneak2" or "SneakIdle")
                    {
                        anim.LoopMode = Animation.LoopModeEnum.Linear;
                    }
                }

                PlayAnim(PickAnim("Idle", "Idle_Loop", "SneakIdle", "Sneak"), blend: 0.0, forceRestart: true);
                _animPlayer.SpeedScale = 1.0f;
                _animPlayer.Advance(0.0);
            }
            else if (_meshes.Count > 0)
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

        public void ApplyTeamVisual(TeamRole team, float targetStandHeight, int variantIndex = 0)
        {
            var (targetPath, targetRawHeight) = ResolveCharacterModel(team, variantIndex);
            _activeTeam = team;
            _activeVariant = variantIndex;

            Node3D currentModel = GetNodeOrNull<Node3D>("HumanoidModel");
            if (currentModel == null || currentModel.SceneFilePath != targetPath || _activeModelPath != targetPath)
            {
                if (currentModel != null && currentModel.SceneFilePath != targetPath)
                {
                    currentModel.Name = "OldHumanoidModel";
                    currentModel.QueueFree();
                    currentModel = null;
                }

                if (currentModel == null)
                {
                    PackedScene scene = LoadModelScene(targetPath);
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

                _activeModelPath = targetPath;
                _currentAnim = "";
                if (currentModel != null)
                {
                    BindActiveModel(currentModel);
                }
            }

            RawModelHeight = targetRawHeight;
            ApplyTeamScale(targetStandHeight);
        }

        private void CacheCerealHoldUpperPose()
        {
            _cerealHoldUpperPose.Clear();
            if (_animPlayer == null || _skeleton == null || !_animPlayer.HasAnimation("Cereal grab")) return;
            Animation grabAnim = _animPlayer.GetAnimation("Cereal grab");
            if (grabAnim == null) return;

            int trackCount = grabAnim.GetTrackCount();
            for (int t = 0; t < trackCount; t++)
            {
                if (grabAnim.TrackGetType(t) != Animation.TrackType.Rotation3D) continue;
                string boneName = grabAnim.TrackGetPath(t).GetConcatenatedSubNames().ToString();
                if (string.IsNullOrEmpty(boneName)) continue;
                string low = boneName.ToLowerInvariant();
                bool isUpperCarry = low.Contains("shoulder.") || low.Contains("arm_stretch") || low.Contains("arm_twist")
                    || low.Contains("forearm") || low.Contains("hand.")
                    || low.Contains("middle") || low.Contains("ring") || low.Contains("pinky") || low.Contains("thumb");
                if (!isUpperCarry) continue;

                int boneIdx = _skeleton.FindBone(boneName);
                if (boneIdx >= 0)
                {
                    Quaternion rot = grabAnim.RotationTrackInterpolate(t, 0.0);
                    if (rot.LengthSquared() > 0.0001f)
                    {
                        _cerealHoldUpperPose[boneIdx] = rot.Normalized();
                    }
                }
            }
        }

        private void ApplyMeshFilterState()
        {
            for (int i = 0; i < _meshes.Count; i++)
            {
                ArrayMesh orig = i < _originalMeshes.Count ? _originalMeshes[i] : null;
                if (orig == null) continue;

                // Clear stale overrides before swapping mesh (filtered meshes re-index surfaces when upper-body surfaces are removed!)
                int prevCount = _meshes[i].Mesh != null ? _meshes[i].Mesh.GetSurfaceCount() : 0;
                for (int s = 0; s < prevCount; s++)
                {
                    _meshes[i].SetSurfaceOverrideMaterial(s, null);
                }

                if (_isLocalFpLowerBody && _skeleton != null && !string.IsNullOrEmpty(_activeModelPath))
                {
                    ArrayMesh filtered = CharacterMeshFilter.GetFilteredMesh(_activeModelPath, orig, _skeleton, armsOnly: false);
                    _meshes[i].Mesh = filtered;
                    _meshes[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    if (i < _materialSlots.Count)
                    {
                        _materialSlots[i] = CharacterMeshFilter.ConvertArtistMaterials(_meshes[i], filtered, allowShaderOutline: false);
                    }
                }
                else
                {
                    _meshes[i].Mesh = orig;
                    if (i < _materialSlots.Count)
                    {
                        _materialSlots[i] = CharacterMeshFilter.ConvertArtistMaterials(_meshes[i], orig, allowShaderOutline: true);
                    }
                }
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
            _isLocalFirstPerson = isLocalFirstPerson;
            uint layer = (isLocalFirstPerson && !_isLocalFpLowerBody) ? 2u : 1u;
            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].Layers = layer;
                if (_isLocalFpLowerBody)
                {
                    _meshes[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }
            }
        }

        public void ConfigureKidFirstPersonBody(bool enabled) => ConfigureLocalFirstPersonBody(enabled);

        public void ConfigureLocalFirstPersonBody(bool enabled)
        {
            _isLocalFpLowerBody = enabled;
            if (enabled)
            {
                float standZ = _activeTeam == TeamRole.Guard ? 0.52f : 0.42f;
                Position = new Vector3(0f, _isCrouching ? -0.05f : 0f, _isCrouching ? 0.52f : standZ);
                Rotation = Vector3.Zero;
                _torsoYawRad = 0f;
            }
            else
            {
                Position = Vector3.Zero;
            }

            ApplyMeshFilterState();
            ConfigureLocalFirstPerson(_isLocalFirstPerson);
            SetAppearance(_lastColor, _lastAlpha, _lastVisible);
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
            if (_isLocalFpLowerBody || _wasDead)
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
                    if (Mathf.Abs(Mathf.Wrap(worldYawRad - _lowerBodyYawRad, -Mathf.Pi, Mathf.Pi)) < CatchupStopRad)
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

            // Only apply combat tint overlay when caller passes a non-base combat state color
            Color teamBase = TeamConfig.Get(_activeTeam).BaseColor;
            bool hasCombatTint = !color.IsEqualApprox(teamBase) && (
                Mathf.Abs(color.R - teamBase.R) + Mathf.Abs(color.G - teamBase.G) + Mathf.Abs(color.B - teamBase.B) > 0.12f);

            bool show = visible && alpha > 0.01f;
            var shadow = (!_isLocalFpLowerBody && show && alpha > 0.35f)
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;

            for (int i = 0; i < _meshes.Count; i++)
            {
                _meshes[i].Visible = show;
                _meshes[i].CastShadow = shadow;

                if (i >= _materialSlots.Count) continue;
                var slots = _materialSlots[i];
                for (int s = 0; s < slots.Count; s++)
                {
                    slots[s].ApplyAppearance(color, hasCombatTint, alpha);
                }
            }
        }

        public Dictionary<int, Quaternion> CaptureBonePoseRotations()
        {
            var result = new Dictionary<int, Quaternion>();
            if (_skeleton == null) return result;
            int count = _skeleton.GetBoneCount();
            for (int b = 0; b < count; b++)
            {
                Quaternion q = _skeleton.GetBonePoseRotation(b);
                if (q.LengthSquared() >= 0.00001f)
                {
                    result[b] = q.Normalized();
                }
            }
            return result;
        }

        public float GetHeadAngleFromRestDeg()
        {
            if (_skeleton == null || _boneHead < 0) return 0f;
            Quaternion cur = _skeleton.GetBonePoseRotation(_boneHead);
            cur = cur.LengthSquared() < 0.00001f ? Quaternion.Identity : cur.Normalized();
            Quaternion rest = _skeleton.GetBoneRest(_boneHead).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            float dot = Mathf.Clamp(Mathf.Abs(cur.Dot(rest)), 0f, 1f);
            return Mathf.RadToDeg(2f * Mathf.Acos(dot));
        }

        private void RestorePreOverrideBones()
        {
            if (_skeleton == null || _preOverrideBoneRots.Count == 0)
            {
                _preOverrideBoneRots.Clear();
                return;
            }
            foreach (var kv in _preOverrideBoneRots)
            {
                if (kv.Key >= 0 && kv.Key < _skeleton.GetBoneCount())
                {
                    _skeleton.SetBonePoseRotation(kv.Key, kv.Value);
                }
            }
            _preOverrideBoneRots.Clear();
        }

        private void TrackBoneBeforeOverride(int boneIdx)
        {
            if (_skeleton == null || boneIdx < 0 || _preOverrideBoneRots.ContainsKey(boneIdx)) return;
            Quaternion q = _skeleton.GetBonePoseRotation(boneIdx);
            _preOverrideBoneRots[boneIdx] = q.LengthSquared() < 0.00001f ? Quaternion.Identity : q.Normalized();
        }

        public void ResetToAlive()
        {
            _preOverrideBoneRots.Clear();
            _wasDead = false;
            _wasWindingUp = false;
            _isParryingPose = false;
            _wasParryingPose = false;
            _wasLightAttacking = false;
            _wasOnFloor = true;
            _parryBlend = 0f;
            _heavyFollowThroughTimer = 0f;
            _lightAnimTimer = 0f;
            _locoMoving = false;
            _locoSprinting = false;
            _locoSneakMoving = false;
            _airTime = 0f;
            _lowerBodyInit = false;
            _turningLowerBody = false;
            _torsoYawRad = 0f;
            _currentAnim = "";
            _animSpeedScale = 1.0f;
            if (!_isLocalFpLowerBody) Rotation = Vector3.Zero;
            PlayAnim(PickAnim("Idle", "Idle_Loop", "SneakIdle", "Sneak"), blend: 0.0, forceRestart: true);
            _animPlayer?.Advance(0.0);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            // Restore last frame's pre-override bone rotations BEFORE Advance() so unkeyed/held-at-end clips
            // (especially Guard head/neck/spine) never accumulate procedural yaw/pitch twist and spin!
            RestorePreOverrideBones();

            // Advance AnimationPlayer manually FIRST so every bone resets cleanly before procedural overrides
            if (_animPlayer != null)
            {
                _animPlayer.SpeedScale = 1.0f;
                _animPlayer.Advance(dt * _animSpeedScale);
            }

            if (_isLocalFpLowerBody)
            {
                bool movingFast = _currentHorizSpeed > 1.2f;
                float targetZ;
                if (_activeTeam == TeamRole.Guard)
                {
                    targetZ = movingFast ? 0.60f : 0.52f;
                }
                else
                {
                    targetZ = _isCrouching ? 0.52f : (movingFast ? 0.48f : 0.42f);
                }
                Vector3 targetPos = new(0f, _isCrouching ? -0.05f : 0f, targetZ);
                Position = Position.Lerp(targetPos, Mathf.Clamp(dt * 14f, 0f, 1f));
            }

            _parryBlend = Mathf.MoveToward(_parryBlend, _isParryingPose && !_wasDead ? 1f : 0f, dt * 10f);
            bool wantPoint = _isPointing && !_hasArtifact && !_wasDead && !_isParryingPose
                && (_lastMelee == null || (!_lastMelee.IsWindingUp && !_lastMelee.IsStunned));
            _pointBlend = Mathf.MoveToward(_pointBlend, wantPoint ? 1f : 0f, dt * 12f);

            if (_skeleton == null || _isLocalFpLowerBody) return;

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

            // Carrying cereal upper-body layer so EVERY locomotion state (Idle, Walk, Run, CrouchIdle, CrouchSneak, Jump) holds the box naturally!
            bool combatBusy = _parryBlend >= 0.1f
                || _heavyFollowThroughTimer > 0f
                || _lightAnimTimer > 0f
                || (_lastMelee != null && (_lastMelee.IsWindingUp || _lastMelee.IsLightAttacking || _lastMelee.IsStunned));
            if (_hasArtifact && !_wasDead && !combatBusy)
            {
                _carryBobTime += dt * (_currentIsSprinting ? 12.0f : (_currentHorizSpeed > 0.25f ? 7.8f : 1.8f));
                float bobPitch = (_currentHorizSpeed > 0.25f ? 0.055f : 0.015f) * Mathf.Sin(_carryBobTime);

                if (_cerealHoldUpperPose.Count > 0)
                {
                    // Kids (Girl & Boy): blend exact artist-authored "Cereal grab" upper-body arm & finger rotations over ANY base clip!
                    foreach (var kv in _cerealHoldUpperPose)
                    {
                        TrackBoneBeforeOverride(kv.Key);
                        Quaternion cur = _skeleton.GetBonePoseRotation(kv.Key);
                        cur = cur.LengthSquared() < 0.00001f ? Quaternion.Identity : cur.Normalized();
                        _skeleton.SetBonePoseRotation(kv.Key, cur.Slerp(kv.Value, 0.94f).Normalized());
                    }
                    if (Mathf.Abs(bobPitch) > 0.001f)
                    {
                        ApplyBlendedBoneRot(_boneUpperArmL, Quaternion.FromEuler(new Vector3(bobPitch, 0f, 0f)), 0.7f);
                        ApplyBlendedBoneRot(_boneUpperArmR, Quaternion.FromEuler(new Vector3(bobPitch, 0f, 0f)), 0.7f);
                    }
                }
                else
                {
                    // Guards (Sibil & Abroo): flip X in 180°-rotated skeleton space so arms cup tightly INWARD around the box
                    RaiseArmForwardToHold(_boneUpperArmL, new Vector3(-0.20f, -0.26f + bobPitch * 0.5f, 0.94f), 0.95f);
                    RaiseArmForwardToHold(_boneUpperArmR, new Vector3(0.20f, -0.26f + bobPitch * 0.5f, 0.94f), 0.95f);
                    RaiseArmForwardToHold(_boneForearmL, new Vector3(-0.42f, 0.14f, 0.90f), 0.95f);
                    RaiseArmForwardToHold(_boneForearmR, new Vector3(0.42f, 0.14f, 0.90f), 0.95f);
                    SetBoneRestWithOffset(_boneHandL, new Vector3(0f, -0.15f, 0.10f), 0.75f);
                    SetBoneRestWithOffset(_boneHandR, new Vector3(0f, 0.15f, -0.10f), 0.75f);
                }
            }

            // Third-person Right-Click pointing gesture using skeleton-space arm aim & negative-X palm curl
            if (_pointBlend > 0.001f)
            {
                RaiseArmForwardToPoint(_boneUpperArmR, _pointBlend, _cameraPitchRad);
                SetBoneTowardRest(_boneForearmR, _pointBlend);
                SetBoneTowardRest(_boneHandR, _pointBlend);
                SetBoneTowardRest(_boneMid1R, _pointBlend);
                SetBoneTowardRest(_boneMid2R, _pointBlend);
                SetBoneTowardRest(_boneMid3R, _pointBlend);
                SetBoneRestWithOffset(_boneRing1R, new Vector3(-1.40f, 0f, 0f), _pointBlend);
                SetBoneRestWithOffset(_boneRing2R, new Vector3(-1.30f, 0f, 0f), _pointBlend);
                SetBoneRestWithOffset(_bonePinky1R, new Vector3(-1.40f, 0f, 0f), _pointBlend);
                SetBoneRestWithOffset(_bonePinky2R, new Vector3(-1.30f, 0f, 0f), _pointBlend);
                SetBoneRestWithOffset(_boneThumb1R, new Vector3(-0.70f, 0f, 0.35f), _pointBlend);
            }
            else if (!_wasDead && _boneMid1R >= 0 && _activeTeam == TeamRole.Kid)
            {
                // Soft rest-based curl for Kid pointer finger so it never sticks out when not pointing
                SetBoneRestWithOffset(_boneMid1R, new Vector3(-0.38f, 0f, 0f), 0.75f);
                SetBoneRestWithOffset(_boneMid2R, new Vector3(-0.45f, 0f, 0f), 0.75f);
                SetBoneRestWithOffset(_boneMid3R, new Vector3(-0.30f, 0f, 0f), 0.75f);
            }
        }

        public bool TryGetHeldCerealGlobalTransform(out Transform3D worldXform)
        {
            worldXform = Transform3D.Identity;
            if (_skeleton == null || !IsInsideTree()) return false;

            int leftIdx = _boneMid2L >= 0 ? _boneMid2L : _boneHandL;
            int rightIdx = _boneMid2R >= 0 ? _boneMid2R : _boneHandR;
            if (leftIdx < 0 || rightIdx < 0) return false;

            Vector3 leftWorld = _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(leftIdx).Origin;
            Vector3 rightWorld = _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(rightIdx).Origin;
            Vector3 charForward = -GlobalTransform.Basis.Z.Normalized();
            Vector3 mid = (leftWorld + rightWorld) * 0.5f
                + charForward * 0.055f
                + Vector3.Up * (_activeTeam == TeamRole.Kid ? 0.02f : 0.03f);

            // Natural cradled tilt: tilted back slightly toward chest with subtle organic yaw/roll
            float pitchDeg = 14f - (_currentIsSprinting ? 6f : 0f) - (_isCrouching ? 5f : 0f);
            Basis tiltBasis = Basis.FromEuler(new Vector3(
                Mathf.DegToRad(pitchDeg),
                Mathf.DegToRad(7f),
                Mathf.DegToRad(-5f)));
            Basis alignedBasis = (GlobalTransform.Basis.Orthonormalized() * tiltBasis).Orthonormalized();
            worldXform = new Transform3D(alignedBasis, mid);
            return true;
        }

        private void RaiseArmForwardToHold(int boneIdx, Vector3 skeletonAimDir, float weight)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;
            TrackBoneBeforeOverride(boneIdx);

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

        private void RaiseArmForwardToPoint(int boneIdx, float weight, float pitchRad)
        {
            if (boneIdx < 0 || _skeleton == null) return;
            float w = Mathf.Clamp(weight, 0f, 1f);
            if (w <= 0.0001f) return;
            TrackBoneBeforeOverride(boneIdx);

            // HumanoidModel is rotated 180° around Y, so skeleton +Z is character forward
            float pitchAdj = Mathf.Clamp(pitchRad, -0.75f, 0.75f);
            Transform3D curGlobal = _skeleton.GetBoneGlobalPose(boneIdx);
            Vector3 curDir = (curGlobal.Basis.Orthonormalized() * Vector3.Up).Normalized();
            Vector3 aimDir = new Vector3(0.10f, Mathf.Sin(pitchAdj) + 0.05f, Mathf.Cos(pitchAdj)).Normalized();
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
            TrackBoneBeforeOverride(boneIdx);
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
            TrackBoneBeforeOverride(boneIdx);
            Quaternion current = _skeleton.GetBonePoseRotation(boneIdx);
            current = current.LengthSquared() < 0.00001f ? Quaternion.Identity : current.Normalized();
            Quaternion rest = _skeleton.GetBoneRest(boneIdx).Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            Quaternion target = (rest * Quaternion.FromEuler(eulerOffset)).Normalized();
            _skeleton.SetBonePoseRotation(boneIdx, current.Slerp(target, w).Normalized());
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
            TrackBoneBeforeOverride(boneIdx);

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
            bool isDead,
            float dtOverride = -1f)
        {
            _isCrouching = isCrouching && _activeTeam == TeamRole.Kid;
            _currentHorizSpeed = horizontalSpeed;
            _currentIsSprinting = isSprinting;
            if (_animPlayer == null) return;

            float dt = dtOverride > 0f ? dtOverride : (float)GetProcessDeltaTime();
            if (_heavyFollowThroughTimer > 0f) _heavyFollowThroughTimer = Mathf.Max(0f, _heavyFollowThroughTimer - dt);
            if (_lightAnimTimer > 0f) _lightAnimTimer = Mathf.Max(0f, _lightAnimTimer - dt);

            if (isDead)
            {
                _isParryingPose = false;
                _wasParryingPose = false;
                if (!_wasDead)
                {
                    _wasDead = true;
                    _wasWindingUp = false;
                    _heavyFollowThroughTimer = 0f;
                    string deathAnim = PickAnim("Death01", "Damaged");
                    if (!string.IsNullOrEmpty(deathAnim)) PlayAnim(deathAnim, blend: 0.08, forceRestart: true, holdAtEnd: true);
                    else _animPlayer.Stop(keepState: true);
                }
                return;
            }

            bool parryNow = melee != null && melee.IsParrying;
            bool justStartedParry = parryNow && !_wasParryingPose;
            _wasParryingPose = parryNow;
            _isParryingPose = parryNow;

            bool isWindingUp = melee != null && melee.IsWindingUp;
            if (_wasWindingUp && !isWindingUp)
            {
                _heavyFollowThroughTimer = 0.45f;
            }
            _wasWindingUp = isWindingUp;

            bool isLightNow = melee != null && melee.IsLightAttacking;
            bool justStartedLight = isLightNow && !_wasLightAttacking;
            _wasLightAttacking = isLightNow;
            if (justStartedLight)
            {
                _lightAnimTimer = 0.44f;
            }

            bool prevAirborne = _airTime >= 0.06f;
            if (isOnFloor) _airTime = 0f;
            else _airTime += dt;
            bool isAirborne = _airTime >= 0.06f;
            bool justLeftFloor = !prevAirborne && isAirborne;
            _wasOnFloor = !isAirborne;

            if (_isCrouching)
            {
                _locoSneakMoving = _locoSneakMoving ? horizontalSpeed > 0.14f : horizontalSpeed > 0.24f;
                _locoMoving = false;
                _locoSprinting = false;
            }
            else
            {
                _locoSneakMoving = false;
                _locoMoving = _locoMoving ? horizontalSpeed > 0.18f : horizontalSpeed > 0.30f;
                _locoSprinting = isSprinting && (_locoSprinting ? horizontalSpeed > 4.0f : horizontalSpeed > 4.7f);
            }

            string targetAnim;
            bool isOneShot = false;
            bool holdAtEnd = false;
            double blend = 0.12;
            float speedScale = 1.0f;

            if (melee != null && melee.IsStunned)
            {
                targetAnim = PickAnim("Stunned", "Damaged", "Hit_Chest", "Idle");
                isOneShot = _currentAnim != targetAnim;
                holdAtEnd = true;
                blend = 0.05;
            }
            else if (_isParryingPose)
            {
                targetAnim = PickAnim("Parry", "Idle");
                isOneShot = justStartedParry;
                holdAtEnd = true;
                blend = 0.05;
                speedScale = 1.0f;
            }
            else if (isWindingUp)
            {
                targetAnim = PickAnim("Punch", "Sneak");
                holdAtEnd = true;
                blend = 0.06;
                speedScale = 0.28f;
            }
            else if (_heavyFollowThroughTimer > 0f)
            {
                targetAnim = PickAnim("Punch", "Sprint", "Jog");
                holdAtEnd = true;
                blend = 0.04;
                speedScale = 1.15f;
            }
            else if (_lightAnimTimer > 0f)
            {
                targetAnim = _activeTeam == TeamRole.Kid
                    ? PickAnim("Kick", "Punch")
                    : PickAnim("Punch", "Jog");
                isOneShot = justStartedLight;
                holdAtEnd = true;
                blend = 0.03;
                speedScale = _activeTeam == TeamRole.Kid ? 1.0f : 1.05f;
            }
            else if (isAirborne)
            {
                targetAnim = PickAnim("Jump", "Sprint", "Jog");
                isOneShot = justLeftFloor;
                holdAtEnd = true;
                blend = 0.04;
            }
            else if (_isCrouching)
            {
                targetAnim = _locoSneakMoving
                    ? PickAnim("Sneak", "Sneak2")
                    : PickAnim("SneakIdle", "Idle");
            }
            else if (_locoSprinting)
            {
                targetAnim = PickAnim("Sprint", "Jog");
            }
            else if (_locoMoving)
            {
                targetAnim = PickAnim("Jog", "Sneak");
            }
            else
            {
                targetAnim = PickAnim("Idle", "SneakIdle", "Sneak");
            }

            if (!string.IsNullOrEmpty(targetAnim))
            {
                PlayAnim(targetAnim, blend: blend, forceRestart: isOneShot, holdAtEnd: holdAtEnd);
            }

            _animSpeedScale = speedScale;
            _animPlayer.SpeedScale = 1.0f;
        }

        private void PlayAnim(string animName, double blend, bool forceRestart, bool holdAtEnd = false)
        {
            if (_animPlayer == null || string.IsNullOrEmpty(animName) || !_animPlayer.HasAnimation(animName)) return;
            if (!forceRestart && _currentAnim == animName && (holdAtEnd || _animPlayer.IsPlaying())) return;

            _currentAnim = animName;
            _animPlayer.Play(animName, customBlend: blend);
        }
    }
}
