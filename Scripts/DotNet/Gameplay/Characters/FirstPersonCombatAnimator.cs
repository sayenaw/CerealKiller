using Godot;
using Gameplay.Combat;
using Gameplay.Teams;

namespace Gameplay.Characters
{
    public partial class FirstPersonCombatAnimator : Node3D
    {
        private PlayerCharacter _owner;
        private MeleeCombat _melee;

        private Node3D _leftArm;
        private Node3D _rightArm;
        private MeshInstance3D _indexFinger;
        private MeshInstance3D _parryShield;
        private StandardMaterial3D _armMat;
        private StandardMaterial3D _cuffMat;
        private StandardMaterial3D _shieldMat;

        private Color _baseColor = new(0.96f, 0.50f, 0.14f);
        private bool _nextJabLeft = true;
        private float _bobTime = 0f;
        private float _lightTimer = 0f;
        private float _lightDuration = 0.24f;
        private bool _lightIsLeft = true;
        private float _heavyTimer = 0f;
        private float _heavyDuration = 0.42f;
        private float _parrySuccessTimer = 0f;
        private float _parryBlend = 0f;
        private float _windupBlend = 0f;
        private float _pointBlend = 0f;
        private bool _bound = false;

        // Rest poses lowered cleanly so hands stay down when idle
        private static readonly Vector3 LeftRestPos = new(-0.36f, -0.52f, -0.40f);
        private static readonly Vector3 LeftRestRot = new(0.32f, -0.18f, 0.12f);
        private static readonly Vector3 RightRestPos = new(0.36f, -0.52f, -0.40f);
        private static readonly Vector3 RightRestRot = new(0.32f, 0.18f, -0.12f);

        public override void _Ready()
        {
            BuildViewmodel();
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

        private void BuildViewmodel()
        {
            _armMat = new StandardMaterial3D
            {
                AlbedoColor = _baseColor,
                Roughness = 0.40f,
                Metallic = 0.04f,
                EmissionEnabled = true,
                Emission = _baseColor,
                EmissionEnergyMultiplier = 0.14f
            };

            _cuffMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.98f, 0.96f, 0.90f),
                Roughness = 0.48f
            };

            _leftArm = CreateArm("LeftArm", isLeft: true);
            _rightArm = CreateArm("RightArm", isLeft: false);
            AddChild(_leftArm);
            AddChild(_rightArm);

            _leftArm.Position = LeftRestPos;
            _leftArm.Rotation = LeftRestRot;
            _rightArm.Position = RightRestPos;
            _rightArm.Rotation = RightRestRot;

            // Translucent cyan/gold shield ring displayed during Parry X-block
            _shieldMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.28f, 0.92f, 1.0f, 0.45f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(0.25f, 0.92f, 1.0f),
                EmissionEnergyMultiplier = 1.6f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            _parryShield = new MeshInstance3D
            {
                Name = "ParryShieldRing",
                Mesh = new TorusMesh { InnerRadius = 0.19f, OuterRadius = 0.25f, Rings = 24, RingSegments = 12 },
                MaterialOverride = _shieldMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, -0.14f, -0.58f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Visible = false
            };
            AddChild(_parryShield);
        }

        private Node3D CreateArm(string name, bool isLeft)
        {
            var root = new Node3D { Name = name };

            var forearm = new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 0.058f, Height = 0.34f, RadialSegments = 12, Rings = 4 },
                MaterialOverride = _armMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Position = new Vector3(0f, 0f, 0.10f)
            };
            root.AddChild(forearm);

            var cuff = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.066f, BottomRadius = 0.066f, Height = 0.055f, RadialSegments = 14 },
                MaterialOverride = _cuffMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                Position = new Vector3(0f, 0f, 0.02f)
            };
            root.AddChild(cuff);

            var fist = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.078f, Height = 0.156f, RadialSegments = 14, Rings = 8 },
                MaterialOverride = _armMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, 0f, -0.06f),
                Scale = new Vector3(1.0f, 0.92f, 1.15f)
            };
            root.AddChild(fist);

            var thumb = new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 0.024f, Height = 0.07f, RadialSegments = 8, Rings = 3 },
                MaterialOverride = _armMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(isLeft ? 0.068f : -0.068f, 0.02f, -0.05f),
                Rotation = new Vector3(0.45f, 0f, isLeft ? -0.6f : 0.6f)
            };
            root.AddChild(thumb);

            if (!isLeft)
            {
                _indexFinger = new MeshInstance3D
                {
                    Name = "IndexFinger",
                    Mesh = new CapsuleMesh { Radius = 0.017f, Height = 0.14f, RadialSegments = 8, Rings = 3 },
                    MaterialOverride = _armMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(-0.018f, 0.025f, -0.17f),
                    Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
                    Visible = false
                };
                root.AddChild(_indexFinger);
            }

            return root;
        }

        public bool IsIndexFingerVisible => _indexFinger != null && _indexFinger.Visible;

        public void ApplyTeamColor(Color teamColor)
        {
            ApplyTeamStyle(_owner != null ? _owner.Team : TeamRole.Guard, teamColor);
        }

        public void ApplyTeamStyle(TeamRole team, Color teamColor)
        {
            _baseColor = teamColor;
            if (_armMat != null)
            {
                _armMat.AlbedoColor = teamColor;
                _armMat.Emission = teamColor;
            }
            if (_cuffMat != null)
            {
                _cuffMat.AlbedoColor = team == TeamRole.Kid
                    ? new Color(1.0f, 0.94f, 0.84f)
                    : new Color(0.96f, 0.97f, 0.99f);
            }
            Scale = team == TeamRole.Kid
                ? new Vector3(0.84f, 0.84f, 0.90f)
                : Vector3.One;
        }

        private void OnAttackExecuted(bool isHeavy)
        {
            if (isHeavy)
            {
                _heavyTimer = _heavyDuration;
                _lightTimer = 0f;
            }
            else
            {
                _lightTimer = _lightDuration;
                _lightIsLeft = _nextJabLeft;
                _nextJabLeft = !_nextJabLeft;
            }
        }

        private void OnParrySucceeded()
        {
            _parrySuccessTimer = 0.32f;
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

            float dt = (float)delta;
            if (_lightTimer > 0f) _lightTimer = Mathf.Max(0f, _lightTimer - dt);
            if (_heavyTimer > 0f) _heavyTimer = Mathf.Max(0f, _heavyTimer - dt);
            if (_parrySuccessTimer > 0f) _parrySuccessTimer = Mathf.Max(0f, _parrySuccessTimer - dt);

            float horizSpeed = new Vector2(_owner.Velocity.X, _owner.Velocity.Z).Length();
            float bobFreq = horizSpeed > 5.0f ? 12.0f : (horizSpeed > 0.3f ? 7.5f : 1.8f);
            float bobAmp = horizSpeed > 5.0f ? 0.022f : (horizSpeed > 0.3f ? 0.012f : 0.005f);
            _bobTime += dt * bobFreq;

            Vector3 bobOffset = new(
                Mathf.Cos(_bobTime * 0.5f) * bobAmp * 0.7f,
                Mathf.Sin(_bobTime) * bobAmp,
                0f);

            if (_owner.IsCrouchPressed)
            {
                bobOffset.Y -= 0.055f;
            }

            Vector3 targetLPos = LeftRestPos + bobOffset;
            Vector3 targetLRot = LeftRestRot;
            Vector3 targetRPos = RightRestPos + new Vector3(-bobOffset.X, bobOffset.Y, 0f);
            Vector3 targetRRot = RightRestRot;

            // Carrying cereal cradles the right hand underneath the HoldPoint
            if (_owner.HasArtifact)
            {
                targetRPos = new Vector3(0.32f, -0.37f, -0.56f) + bobOffset * 0.5f;
                targetRRot = new Vector3(-0.35f, 0.32f, 0.15f);
            }

            bool isParrying = _melee != null && _melee.IsParrying;
            bool isWindingUp = _melee != null && _melee.IsWindingUp;
            bool isStunned = _melee != null && _melee.IsStunned;
            bool isPointing = _owner.IsPointing && !_owner.HasArtifact && !isParrying && !isWindingUp && !isStunned;

            _parryBlend = Mathf.MoveToward(_parryBlend, isParrying ? 1f : 0f, dt * 11f);
            _windupBlend = Mathf.MoveToward(_windupBlend, isWindingUp ? 1f : 0f, dt * 8f);
            _pointBlend = Mathf.MoveToward(_pointBlend, isPointing ? 1f : 0f, dt * 12f);

            if (_pointBlend > 0.001f)
            {
                targetRPos = targetRPos.Lerp(new Vector3(0.18f, -0.14f, -0.64f), _pointBlend);
                targetRRot = targetRRot.Lerp(new Vector3(0.02f, 0.08f, 0.0f), _pointBlend);
            }
            if (_indexFinger != null)
            {
                _indexFinger.Visible = _pointBlend > 0.08f;
                _indexFinger.Scale = new Vector3(1f, Mathf.Lerp(0.05f, 1f, _pointBlend), 1f);
            }

            Color armTint = _baseColor;
            float emissionBoost = 0.14f;

            // Heavy wind-up: pull right arm far back & shake with rising heat
            if (_windupBlend > 0.001f)
            {
                float ratio = _melee != null ? _melee.AttackHoldRatio : 0.5f;
                float shake = Mathf.Sin(Time.GetTicksMsec() * 0.055f) * 0.018f * ratio;
                Vector3 wRPos = new(0.54f + shake, -0.14f + shake * 0.6f, -0.16f);
                Vector3 wRRot = new(0.52f, -0.78f, -0.55f);
                Vector3 wLPos = new(-0.26f, -0.22f, -0.50f);
                Vector3 wLRot = new(0.18f, -0.55f, 0.42f);

                targetRPos = targetRPos.Lerp(wRPos, _windupBlend);
                targetRRot = targetRRot.Lerp(wRRot, _windupBlend);
                targetLPos = targetLPos.Lerp(wLPos, _windupBlend);
                targetLRot = targetLRot.Lerp(wLRot, _windupBlend);

                armTint = _baseColor.Lerp(new Color(1.0f, 0.25f, 0.15f), _windupBlend * 0.65f);
                emissionBoost = Mathf.Lerp(0.14f, 0.48f, _windupBlend);
            }

            // Heavy strike follow-through: huge sweeping haymaker across screen center
            if (_heavyTimer > 0f)
            {
                float u = 1f - (_heavyTimer / _heavyDuration);
                float punch = Mathf.Sin(u * Mathf.Pi);
                float sweep = Mathf.Lerp(0.45f, -0.42f, u);
                targetRPos = targetRPos.Lerp(new Vector3(sweep, -0.14f, -0.86f), punch);
                targetRRot = targetRRot.Lerp(new Vector3(-0.22f, 0.95f, -0.48f), punch);
                targetLPos = targetLPos.Lerp(new Vector3(-0.46f, -0.36f, -0.28f), punch * 0.8f);
                armTint = _baseColor.Lerp(new Color(1.0f, 0.45f, 0.10f), punch * 0.55f);
                emissionBoost = 0.14f + punch * 0.45f;
            }
            // Light attack: snappy alternating left/right jab straight forward
            else if (_lightTimer > 0f)
            {
                float u = 1f - (_lightTimer / _lightDuration);
                float punch = Mathf.Sin(u * Mathf.Pi);
                if (_lightIsLeft)
                {
                    targetLPos = targetLPos.Lerp(new Vector3(-0.08f, -0.20f, -0.84f), punch);
                    targetLRot = targetLRot.Lerp(new Vector3(-0.18f, -0.22f, 0.28f), punch);
                }
                else
                {
                    targetRPos = targetRPos.Lerp(new Vector3(0.08f, -0.20f, -0.84f), punch);
                    targetRRot = targetRRot.Lerp(new Vector3(-0.18f, 0.22f, -0.28f), punch);
                }
                emissionBoost = 0.14f + punch * 0.25f;
            }

            // Parry X-block stance (crosses both forearms cleanly across center screen)
            if (_parryBlend > 0.001f)
            {
                Vector3 pLPos = new(-0.10f, -0.15f, -0.52f);
                Vector3 pLRot = new(0.18f, -0.82f, -0.92f);
                Vector3 pRPos = new(0.10f, -0.17f, -0.48f);
                Vector3 pRRot = new(0.18f, 0.82f, 0.92f);

                targetLPos = targetLPos.Lerp(pLPos, _parryBlend);
                targetLRot = targetLRot.Lerp(pLRot, _parryBlend);
                targetRPos = targetRPos.Lerp(pRPos, _parryBlend);
                targetRRot = targetRRot.Lerp(pRRot, _parryBlend);

                armTint = armTint.Lerp(new Color(0.28f, 0.86f, 1.0f), _parryBlend * 0.6f);
                emissionBoost = Mathf.Max(emissionBoost, Mathf.Lerp(0.14f, 0.55f, _parryBlend));
            }

            // Parry succeeded burst: push both arms outward + bright gold ring flash
            bool showShield = _parryBlend > 0.15f || _parrySuccessTimer > 0f;
            if (_parrySuccessTimer > 0f)
            {
                float u = 1f - (_parrySuccessTimer / 0.32f);
                float burst = Mathf.Sin(u * Mathf.Pi);
                targetLPos += new Vector3(-0.08f * burst, 0.04f * burst, -0.22f * burst);
                targetRPos += new Vector3(0.08f * burst, 0.04f * burst, -0.22f * burst);
                armTint = new Color(1.0f, 0.92f, 0.25f);
                emissionBoost = 0.85f;
            }

            // Stunned: fling both hands wide apart & tremble
            if (isStunned)
            {
                float wobble = Mathf.Sin(Time.GetTicksMsec() * 0.025f) * 0.035f;
                targetLPos = new Vector3(-0.56f + wobble, -0.28f, -0.34f);
                targetLRot = new Vector3(0.55f, 0.48f, 0.65f);
                targetRPos = new Vector3(0.56f - wobble, -0.28f, -0.34f);
                targetRRot = new Vector3(0.55f, -0.48f, -0.65f);
                armTint = new Color(1.0f, 0.92f, 0.18f);
                emissionBoost = 0.35f;
            }

            float lerpSpeed = Mathf.Clamp(dt * 18f, 0f, 1f);
            _leftArm.Position = _leftArm.Position.Lerp(targetLPos, lerpSpeed);
            _leftArm.Rotation = _leftArm.Rotation.Lerp(targetLRot, lerpSpeed);
            _rightArm.Position = _rightArm.Position.Lerp(targetRPos, lerpSpeed);
            _rightArm.Rotation = _rightArm.Rotation.Lerp(targetRRot, lerpSpeed);

            if (_armMat != null)
            {
                _armMat.AlbedoColor = armTint;
                _armMat.Emission = armTint;
                _armMat.EmissionEnergyMultiplier = emissionBoost;
            }

            if (_parryShield != null && _shieldMat != null)
            {
                _parryShield.Visible = showShield;
                if (showShield)
                {
                    bool successFlash = _parrySuccessTimer > 0f;
                    float pulse = 1.0f + 0.08f * Mathf.Sin(Time.GetTicksMsec() * 0.02f);
                    float scale = successFlash ? 1.55f : pulse * Mathf.Lerp(0.75f, 1.05f, _parryBlend);
                    _parryShield.Scale = Vector3.One * scale;
                    _shieldMat.AlbedoColor = successFlash
                        ? new Color(1.0f, 0.92f, 0.25f, 0.68f)
                        : new Color(0.28f, 0.92f, 1.0f, 0.46f * _parryBlend);
                    _shieldMat.Emission = successFlash
                        ? new Color(1.0f, 0.90f, 0.20f)
                        : new Color(0.25f, 0.92f, 1.0f);
                }
            }
        }
    }
}
