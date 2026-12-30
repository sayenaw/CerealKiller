using Godot;
using Gameplay.Characters;
using Gameplay.Combat;
using Gameplay.Match;
using Gameplay.Teams;

namespace Gameplay.Testing
{
    public partial class DummyPlayer : CharacterBody3D, ITeamMember
    {
        public enum DummyMode { Passive, Aggressive, Defensive, HideSpotPatrol }

        public enum ShowcaseAnimMode
        {
            None = 0,
            LookAround = 1,
            Walk = 2,
            Run = 3,
            CrouchSneak = 4,
            CrouchIdle = 5,
            Jump = 6,
            Pointing = 7,
            Throwing = 8,
            CombatParry = 9,
            Idle = 10,
            Damaged = 11,
            HoldingCereal = 12,
            HoldingCerealWalk = 13,
            HoldingCerealRun = 14,
            HoldingCerealCrouchIdle = 15,
            HoldingCerealCrouchSneak = 16,
            HoldingCerealJump = 17
        }

        [Export] public TeamRole Team { get; set; } = TeamRole.Guard;
        [Export] public int CharacterVariant { get; set; } = 0;
        [Export] public DummyMode Mode = DummyMode.Passive;

        [Export] public Vector3 PatrolPointA = new Vector3(-9.0f, 0.5f, 3.0f);
        [Export] public Vector3 PatrolPointB = new Vector3(-9.0f, 0.5f, -5.0f);
        [Export] public Vector3 HideSpotCenter = new Vector3(-9.0f, 0.5f, -1.0f);
        [Export] public float PatrolSpeed = 2.6f;
        [Export] public float PauseAtEnds = 1.4f;
        [Export] public float PauseInsideHideSpot = 2.5f;
        [Export] public float HideFadeDuration = 0.65f;
        [Export] public bool ShowcaseAnimatorClips = false;

        [Export] public bool IsShowcaseOnly = false;
        [Export] public ShowcaseAnimMode ShowcaseMode = ShowcaseAnimMode.None;
        [Export] public string CustomShowcaseTitle = "";

        public bool IsHidden { get; private set; } = false;
        public bool IsDead { get; private set; } = false;

        private HealthSystem _health;
        private MeleeCombat _combat;
        private CollisionShape3D _collisionShape;
        private CapsuleShape3D _capsuleShape;
        private Label3D _healthLabel;
        private Label3D _modeLabel;

        private MeshInstance3D _mesh;
        private CapsuleMesh _capsuleMesh;
        private StandardMaterial3D _mat;
        private HumanoidVisualController _humanoidVisual;

        private Color _baseTeamColor = new(0.22f, 0.52f, 0.92f);
        private Vector3 _initialSpawnPosition;
        private Vector3 _initialRotation;

        private float _attackTimer = 0f;
        private bool _nextAttackIsHeavy = true;
        private float _revealTimer = 0f;
        private float _visibilityProgress = 1f;
        private Color _modeBaseColor = new(1f, 0.8f, 0.2f);
        private Color _healthBaseColor = new(0.2f, 1f, 0.3f);

        private int _patrolStep = 0;
        private float _patrolPauseTimer = 0f;

        private float _showcaseTime = 0f;
        private float _showcasePhaseTimer = 0f;
        private int _showcaseCombatStep = 0;
        private Node3D _showcaseBoxVisual;
        private bool _showcaseBoxThrown = false;
        private Vector3 _showcaseBoxVel = Vector3.Zero;

        public override void _Ready()
        {
            AddToGroup("Dummies");

            _initialSpawnPosition = GlobalPosition;
            _initialRotation = Rotation;

            _health = GetNodeOrNull<HealthSystem>("HealthSystem");
            _combat = GetNodeOrNull<MeleeCombat>("MeleeCombat");
            _collisionShape = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
            _healthLabel = GetNodeOrNull<Label3D>("HealthLabel");
            _modeLabel = GetNodeOrNull<Label3D>("ModeLabel");

            if (_collisionShape != null && _collisionShape.Shape is CapsuleShape3D colShape)
            {
                _capsuleShape = (CapsuleShape3D)colShape.Duplicate();
                _collisionShape.Shape = _capsuleShape;
            }

            _mesh = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
            if (_mesh != null)
            {
                if (_mesh.Mesh is CapsuleMesh capMesh)
                {
                    _capsuleMesh = (CapsuleMesh)capMesh.Duplicate();
                    _mesh.Mesh = _capsuleMesh;
                }

                var originalMat = _mesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
                _mat = (StandardMaterial3D)originalMat.Duplicate();
                _mesh.MaterialOverride = _mat;
            }

            _humanoidVisual = GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            _humanoidVisual?.ConfigureLocalFirstPerson(false);

            if (_health != null)
            {
                _health.HealthChanged += OnHealthChanged;
                _health.Died += OnDied;
            }

            bool isHoldShowcase = ShowcaseMode is ShowcaseAnimMode.HoldingCereal
                or ShowcaseAnimMode.HoldingCerealWalk
                or ShowcaseAnimMode.HoldingCerealRun
                or ShowcaseAnimMode.HoldingCerealCrouchIdle
                or ShowcaseAnimMode.HoldingCerealCrouchSneak
                or ShowcaseAnimMode.HoldingCerealJump;
            if (ShowcaseMode == ShowcaseAnimMode.Throwing || isHoldShowcase)
            {
                var boxScene = ResourceLoader.Load<PackedScene>("res://Scenes/CerealBoxVisual.tscn");
                if (boxScene != null)
                {
                    _showcaseBoxVisual = boxScene.Instantiate<Node3D>();
                    _showcaseBoxVisual.Name = "ShowcaseCerealProp";
                    _showcaseBoxVisual.Scale = Vector3.One * (isHoldShowcase
                        ? (Team == TeamRole.Kid ? 0.94f : 1.12f)
                        : 0.88f);
                    if (isHoldShowcase)
                    {
                        _showcaseBoxVisual.Position = Team == TeamRole.Kid
                            ? new Vector3(0f, 0.82f, -0.34f)
                            : new Vector3(0f, 1.24f, -0.44f);
                    }
                    AddChild(_showcaseBoxVisual);
                }
            }

            if (ShowcaseMode != ShowcaseAnimMode.None)
            {
                ShowcaseAnimatorClips = true;
                IsShowcaseOnly = true;
            }

            ApplyTeamVisualsAndStats();
            UpdateModeLabel();
            ApplyVisibility(1f, _baseTeamColor);
        }

        private void ApplyTeamVisualsAndStats()
        {
            TeamPreset cfg = TeamConfig.Get(Team);
            _baseTeamColor = cfg.BaseColor;

            if (_capsuleShape != null && _collisionShape != null)
            {
                _capsuleShape.Radius = cfg.Radius;
                _capsuleShape.Height = cfg.StandHeight;
                Vector3 cPos = _collisionShape.Position;
                cPos.Y = cfg.StandHeight / 2f;
                _collisionShape.Position = cPos;
            }

            if (_capsuleMesh != null && _mesh != null)
            {
                _capsuleMesh.Radius = cfg.Radius;
                _capsuleMesh.Height = cfg.StandHeight;
                Vector3 mPos = _mesh.Position;
                mPos.Y = cfg.StandHeight / 2f;
                _mesh.Position = mPos;
            }

            if (_humanoidVisual != null)
            {
                _humanoidVisual.ShowcaseIdleFullSpeed = ShowcaseAnimatorClips;
                _humanoidVisual.ApplyTeamVisual(Team, cfg.StandHeight, CharacterVariant);
            }

            if (_healthLabel != null)
            {
                Vector3 hPos = _healthLabel.Position;
                hPos.Y = cfg.StandHeight + 0.35f;
                _healthLabel.Position = hPos;
                if (IsShowcaseOnly) _healthLabel.Visible = false;
            }

            if (_modeLabel != null)
            {
                Vector3 lPos = _modeLabel.Position;
                lPos.Y = cfg.StandHeight + 0.85f;
                _modeLabel.Position = lPos;
            }

            _health?.ConfigureMaxHealth(cfg.MaxHealth, resetToFull: true);

            if (_combat != null)
            {
                _combat.LightDamage = cfg.LightDamage;
                _combat.HeavyDamage = cfg.HeavyDamage;
            }
        }

        public void SetHidden(bool hidden)
        {
            IsHidden = hidden;
        }

        public void RevealBriefly(float duration)
        {
            _revealTimer = Mathf.Max(_revealTimer, duration);
        }

        public void RespawnAt(Vector3 pos)
        {
            IsDead = false;
            IsHidden = false;
            _revealTimer = 0f;
            _visibilityProgress = 1f;
            _attackTimer = 0f;
            _patrolStep = 0;
            _patrolPauseTimer = 0f;
            _showcaseTime = 0f;
            _showcasePhaseTimer = 0f;
            _showcaseCombatStep = 0;
            _showcaseBoxThrown = false;
            Velocity = Vector3.Zero;
            GlobalPosition = pos;
            Rotation = _initialRotation;

            _health?.ResetHealth();
            _combat?.ResetState();
            _collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
            _humanoidVisual?.ResetToAlive();

            UpdateModeLabel();
            ApplyVisibility(1f, _baseTeamColor);
        }

        public void ResetForNewRound()
        {
            RespawnAt(_initialSpawnPosition);
        }

        private void ApplyVisibility(float alpha, Color combatColor)
        {
            bool shouldShow = !IsDead && alpha > 0.01f;

            if (_mat != null)
            {
                _mat.Transparency = alpha < 0.995f
                    ? BaseMaterial3D.TransparencyEnum.Alpha
                    : BaseMaterial3D.TransparencyEnum.Disabled;
                _mat.AlbedoColor = new Color(combatColor.R, combatColor.G, combatColor.B, alpha);
            }

            if (_mesh != null)
            {
                _mesh.Visible = shouldShow;
                _mesh.CastShadow = (shouldShow && alpha > 0.35f)
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off;
            }

            _humanoidVisual?.SetAppearance(combatColor, alpha, !IsDead);

            ApplyLabelAlpha(_modeLabel, _modeBaseColor, alpha, shouldShow);
            if (!IsShowcaseOnly)
            {
                ApplyLabelAlpha(_healthLabel, _healthBaseColor, alpha, shouldShow);
            }
            else if (_healthLabel != null)
            {
                _healthLabel.Visible = false;
            }
        }

        private static void ApplyLabelAlpha(Label3D label, Color baseColor, float alpha, bool shouldShow)
        {
            if (label == null) return;
            label.Visible = shouldShow;
            label.Modulate = new Color(baseColor.R, baseColor.G, baseColor.B, alpha);
            label.OutlineModulate = new Color(0f, 0f, 0f, alpha);
        }

        private void UpdateModeLabel()
        {
            if (_modeLabel == null) return;

            if (ShowcaseMode != ShowcaseAnimMode.None)
            {
                if (!string.IsNullOrEmpty(CustomShowcaseTitle))
                {
                    _modeLabel.Text = CustomShowcaseTitle;
                }
                else
                {
                    string anim = _humanoidVisual != null ? _humanoidVisual.CurrentAnimation : "";
                    _modeLabel.Text = ShowcaseMode switch
                    {
                        ShowcaseAnimMode.LookAround => "[SHOWCASE]\nLook Around\n(Torso Turn-in-Place)",
                        ShowcaseAnimMode.Walk => $"[SHOWCASE]\nWalk / Jog\n({anim})",
                        ShowcaseAnimMode.Run => $"[SHOWCASE]\nRun / Sprint\n({anim})",
                        ShowcaseAnimMode.CrouchSneak => $"[SHOWCASE]\nCrouch Sneak\n({anim})",
                        ShowcaseAnimMode.CrouchIdle => $"[SHOWCASE]\nCrouch Idle\n({anim})",
                        ShowcaseAnimMode.Jump => "[SHOWCASE]\nJump Loop\n(Heavy Arc)",
                        ShowcaseAnimMode.Pointing => "[SHOWCASE]\nPointing\n(Index Finger)",
                        ShowcaseAnimMode.Throwing => "[SHOWCASE]\nThrowing\n(Parabolic Arc)",
                        ShowcaseAnimMode.CombatParry => "[SHOWCASE]\nCombat & Parry\n(Light / Heavy / Parry)",
                        ShowcaseAnimMode.Idle => "[SHOWCASE]\nIdle\n(Relaxed Stance)",
                        ShowcaseAnimMode.Damaged => Team == TeamRole.Kid
                            ? "[SHOWCASE]\nStunned\n(Parried Stagger)"
                            : "[SHOWCASE]\nDamaged\n(Hit Stagger)",
                        ShowcaseAnimMode.HoldingCereal => "[SHOWCASE]\nHolding Cereal\n(Idle Carry)",
                        ShowcaseAnimMode.HoldingCerealWalk => "[SHOWCASE]\nHolding Cereal\n(Walk / Jog)",
                        ShowcaseAnimMode.HoldingCerealRun => "[SHOWCASE]\nHolding Cereal\n(Sprint)",
                        ShowcaseAnimMode.HoldingCerealCrouchIdle => "[SHOWCASE]\nHolding Cereal\n(Crouch Idle)",
                        ShowcaseAnimMode.HoldingCerealCrouchSneak => "[SHOWCASE]\nHolding Cereal\n(Crouch Sneak)",
                        ShowcaseAnimMode.HoldingCerealJump => "[SHOWCASE]\nHolding Cereal\n(Jump)",
                        _ => "[SHOWCASE]"
                    };
                }
                _modeBaseColor = new Color(1f, 0.90f, 0.35f);
                return;
            }

            string teamTag = Team == TeamRole.Kid ? "[KID]" : "[GUARD]";

            switch (Mode)
            {
                case DummyMode.Passive:
                    _modeLabel.Text = $"{teamTag} Passive Dummy\nDoes nothing (punch/throw bag)";
                    _modeBaseColor = _baseTeamColor.Lightened(0.25f);
                    break;
                case DummyMode.Aggressive:
                    _modeLabel.Text = $"{teamTag} Aggressive Dummy\nAttacks every 3.5s (Heavy & Light) - Parry [F]";
                    _modeBaseColor = new Color(1f, 0.35f, 0.35f);
                    break;
                case DummyMode.Defensive:
                    if (_combat != null && _combat.ParryCooldownRemaining > 0.1f)
                    {
                        _modeLabel.Text = $"{teamTag} Defensive Dummy\n[PARRY CD: {_combat.ParryCooldownRemaining:F1}s]";
                        _modeBaseColor = new Color(1f, 0.45f, 0.15f);
                    }
                    else
                    {
                        _modeLabel.Text = $"{teamTag} Defensive Dummy\nParries attacks - Turn away to Feint!";
                        _modeBaseColor = new Color(1f, 0.85f, 0.2f);
                    }
                    break;
                case DummyMode.HideSpotPatrol:
                    if (ShowcaseAnimatorClips)
                    {
                        string animName = _humanoidVisual != null && !string.IsNullOrEmpty(_humanoidVisual.CurrentAnimation)
                            ? _humanoidVisual.CurrentAnimation
                            : "Sneak";
                        _modeLabel.Text = $"{teamTag} Girl Model\nAnim: {animName}";
                    }
                    else
                    {
                        _modeLabel.Text = $"{teamTag} Hide Spot Patrol\nWalks into smoke (fades out) & back out";
                    }
                    _modeBaseColor = new Color(0.35f, 0.95f, 0.65f);
                    break;
            }
        }

        private void OnHealthChanged(float current, float max)
        {
            UpdateHealthLabel(current, max);
        }

        private void UpdateHealthLabel(float current, float max)
        {
            if (_healthLabel != null)
            {
                _healthLabel.Text = $"HP: {Mathf.RoundToInt(current)}/{Mathf.RoundToInt(max)}";
                float pct = max > 0f ? current / max : 0f;
                if (pct > 0.5f) _healthBaseColor = new Color(0.2f, 1f, 0.3f);
                else if (pct > 0.25f) _healthBaseColor = new Color(1f, 0.8f, 0.1f);
                else _healthBaseColor = new Color(1f, 0.2f, 0.2f);
            }
        }

        private void OnDied()
        {
            if (IsDead) return;
            IsDead = true;
            IsHidden = false;
            _collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
            ApplyVisibility(0f, _baseTeamColor);
            _humanoidVisual?.UpdateAnimation(0f, true, false, false, _combat, isDead: true);
            _humanoidVisual?.SetAppearance(_baseTeamColor.Darkened(0.25f), 1f, true);
            if (!IsShowcaseOnly)
            {
                MatchManager.Instance?.OnCharacterDied(this, wasCarryingArtifact: false);
            }
        }

        private PlayerCharacter FindNearestEnemyPlayer()
        {
            var players = GetTree().GetNodesInGroup("Players");
            PlayerCharacter nearest = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is not PlayerCharacter p || !IsInstanceValid(p)) continue;
                if (p.IsDead || p.Team == Team) continue;

                float dSq = GlobalPosition.DistanceSquaredTo(p.GlobalPosition);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = p;
                }
            }

            return nearest;
        }

        public override void _Process(double delta)
        {
            if (IsDead) return;

            float dt = (float)delta;

            if (ShowcaseMode != ShowcaseAnimMode.None)
            {
                ProcessShowcase(dt);
                return;
            }

            if (_revealTimer > 0f)
            {
                _revealTimer -= dt;
                if (_revealTimer <= 0f) _revealTimer = 0f;
            }

            float targetProgress = (!IsHidden || _revealTimer > 0f) ? 1f : 0f;
            float fadeRate = 1f / Mathf.Max(HideFadeDuration, 0.05f);
            _visibilityProgress = Mathf.MoveToward(_visibilityProgress, targetProgress, dt * fadeRate);
            float alpha = _visibilityProgress * _visibilityProgress * (3f - 2f * _visibilityProgress);

            Color combatColor = _baseTeamColor;
            if (_combat != null)
            {
                if (_combat.IsStunned) combatColor = new Color(1f, 1f, 0f);
                else if (_combat.IsParrying) combatColor = new Color(0f, 0.3f, 1f);
                else if (_combat.IsWindingUp) combatColor = new Color(1f, 0f, 0f);
                else if (_combat.IsLightAttacking) combatColor = new Color(1f, 0.65f, 0.1f);
            }

            ApplyVisibility(alpha, combatColor);

            float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            bool animCrouching = false;
            bool animSprinting = false;
            if (Mode == DummyMode.HideSpotPatrol && ShowcaseAnimatorClips)
            {
                if (_patrolPauseTimer > 0f) animCrouching = true;
                else if (_patrolStep == 0 || _patrolStep == 2) animCrouching = true;
                else if (_patrolStep == 3) animSprinting = true;
                UpdateModeLabel();
            }
            bool dummyOnFloor = Mode == DummyMode.HideSpotPatrol ? IsOnFloor() : true;
            _humanoidVisual?.UpdateAnimation(horizSpeed, dummyOnFloor, animCrouching, animSprinting, _combat, isDead: false);

            if (_combat == null || MatchManager.IsRoundOver) return;

            if (Mode == DummyMode.Aggressive)
            {
                _attackTimer += dt;

                if (_attackTimer >= 3.5f)
                {
                    _attackTimer = 0f;
                    if (_nextAttackIsHeavy) _combat.StartHeavyAttack();
                    else _combat.StartLightAttack();
                    _nextAttackIsHeavy = !_nextAttackIsHeavy;
                }
            }
            else if (Mode == DummyMode.Defensive)
            {
                UpdateModeLabel();

                PlayerCharacter player = FindNearestEnemyPlayer();
                if (player != null)
                {
                    var playerMelee = player.GetNodeOrNull<MeleeCombat>("MeleeCombat");
                    if (playerMelee != null && playerMelee.IsWindingUp)
                    {
                        if (GlobalPosition.DistanceTo(player.GlobalPosition) < 3.5f)
                        {
                            Vector3 dirToDummy = (GlobalPosition - player.GlobalPosition).Normalized();
                            Vector3 playerForward = -player.GlobalTransform.Basis.Z.Normalized();

                            if (playerForward.Dot(dirToDummy) > 0.5f)
                            {
                                _combat.Parry();
                            }
                        }
                    }
                }
            }
        }

        private void ProcessShowcase(float dt)
        {
            _showcaseTime += dt;
            _showcasePhaseTimer += dt;

            Color combatColor = _baseTeamColor;
            if (_combat != null)
            {
                if (_combat.IsStunned) combatColor = new Color(1f, 1f, 0f);
                else if (_combat.IsParrying) combatColor = new Color(0f, 0.3f, 1f);
                else if (_combat.IsWindingUp) combatColor = new Color(1f, 0f, 0f);
                else if (_combat.IsLightAttacking) combatColor = new Color(1f, 0.65f, 0.1f);
            }
            ApplyVisibility(1f, combatColor);

            bool isPointing = false;
            bool hasArt = false;
            float pitch = 0f;
            bool isCrouch = false;
            bool isSprint = false;
            bool onFloor = true;
            float simSpeed = 0f;

            switch (ShowcaseMode)
            {
                case ShowcaseAnimMode.LookAround:
                    // Sweep ±42° (torso-only!) then push to ±85° so legs visibly turn to catch up
                    float sweep = Mathf.Sin(_showcaseTime * 0.9f) * 1.48f;
                    pitch = Mathf.Sin(_showcaseTime * 1.5f) * 0.35f;
                    Rotation = new Vector3(0f, _initialRotation.Y + sweep, 0f);
                    _humanoidVisual?.UpdateTorsoTurnInPlace(GlobalRotation.Y, 0f, dt);
                    break;

                case ShowcaseAnimMode.Walk:
                    simSpeed = 3.0f;
                    break;

                case ShowcaseAnimMode.Run:
                    simSpeed = 6.2f;
                    isSprint = true;
                    break;

                case ShowcaseAnimMode.CrouchSneak:
                    simSpeed = 2.1f;
                    isCrouch = true;
                    break;

                case ShowcaseAnimMode.CrouchIdle:
                    isCrouch = true;
                    break;

                case ShowcaseAnimMode.Jump:
                    onFloor = IsOnFloor();
                    break;

                case ShowcaseAnimMode.Pointing:
                    isPointing = true;
                    pitch = Mathf.Sin(_showcaseTime * 1.6f) * 0.42f;
                    Rotation = new Vector3(0f, _initialRotation.Y + Mathf.Sin(_showcaseTime * 0.8f) * 0.55f, 0f);
                    _humanoidVisual?.UpdateTorsoTurnInPlace(GlobalRotation.Y, 0f, dt);
                    break;

                case ShowcaseAnimMode.Throwing:
                    float cycle = _showcaseTime % 2.6f;
                    if (cycle < 1.0f)
                    {
                        hasArt = true;
                        _showcaseBoxThrown = false;
                        if (_showcaseBoxVisual != null)
                        {
                            _showcaseBoxVisual.Position = new Vector3(0.32f, 0.95f + Mathf.Sin(cycle * 3.1f) * 0.14f, -0.52f);
                            _showcaseBoxVisual.Rotation = new Vector3(-0.2f * cycle, 0f, 0f);
                            _showcaseBoxVisual.Visible = true;
                        }
                    }
                    else
                    {
                        if (!_showcaseBoxThrown && _showcaseBoxVisual != null)
                        {
                            _showcaseBoxThrown = true;
                            _showcaseBoxVisual.Position = new Vector3(0.1f, 1.25f, -0.6f);
                            _showcaseBoxVel = new Vector3(0f, 3.8f, -2.8f);
                        }
                        if (_showcaseBoxVisual != null)
                        {
                            _showcaseBoxVel.Y -= 9.8f * dt;
                            _showcaseBoxVisual.Position += _showcaseBoxVel * dt;
                            _showcaseBoxVisual.RotateX(dt * 4.5f);
                            if (_showcaseBoxVisual.Position.Y < 0.25f)
                            {
                                _showcaseBoxVisual.Position = new Vector3(_showcaseBoxVisual.Position.X, 0.25f, _showcaseBoxVisual.Position.Z);
                                _showcaseBoxVel = Vector3.Zero;
                            }
                        }
                    }
                    break;

                case ShowcaseAnimMode.CombatParry:
                    if (_combat != null && _showcasePhaseTimer >= 2.3f)
                    {
                        _showcasePhaseTimer = 0f;
                        _combat.ResetState();
                        switch (_showcaseCombatStep % 3)
                        {
                            case 0: _combat.StartLightAttack(); break;
                            case 1: _combat.StartHeavyAttack(); break;
                            case 2: _combat.Parry(); break;
                        }
                        _showcaseCombatStep++;
                    }
                    break;

                case ShowcaseAnimMode.Idle:
                    break;

                case ShowcaseAnimMode.Damaged:
                    if (_combat != null && _showcasePhaseTimer >= 2.75f)
                    {
                        _showcasePhaseTimer = 0f;
                        _combat.ApplyStun(2.25f);
                    }
                    break;

                case ShowcaseAnimMode.HoldingCereal:
                case ShowcaseAnimMode.HoldingCerealWalk:
                case ShowcaseAnimMode.HoldingCerealRun:
                case ShowcaseAnimMode.HoldingCerealCrouchIdle:
                case ShowcaseAnimMode.HoldingCerealCrouchSneak:
                case ShowcaseAnimMode.HoldingCerealJump:
                    hasArt = true;
                    if (ShowcaseMode == ShowcaseAnimMode.HoldingCerealWalk) simSpeed = 3.0f;
                    else if (ShowcaseMode == ShowcaseAnimMode.HoldingCerealRun) { simSpeed = 6.2f; isSprint = true; }
                    else if (ShowcaseMode == ShowcaseAnimMode.HoldingCerealCrouchIdle) isCrouch = true;
                    else if (ShowcaseMode == ShowcaseAnimMode.HoldingCerealCrouchSneak) { simSpeed = 2.1f; isCrouch = true; }
                    else if (ShowcaseMode == ShowcaseAnimMode.HoldingCerealJump) onFloor = IsOnFloor();
                    UpdateShowcaseHeldBox();
                    break;
            }

            _humanoidVisual?.SetActionState(isPointing, hasArt, pitch, _combat);
            if (ShowcaseMode == ShowcaseAnimMode.CrouchIdle || ShowcaseMode == ShowcaseAnimMode.HoldingCerealCrouchIdle)
            {
                // Play true stationary crouch idle ('SneakIdle') — NOT 'Sneak2' which is a crouch-walk!
                _humanoidVisual?.PlayForcedLoop("SneakIdle");
            }
            else if (ShowcaseMode == ShowcaseAnimMode.CrouchSneak || ShowcaseMode == ShowcaseAnimMode.HoldingCerealCrouchSneak)
            {
                _humanoidVisual?.UpdateAnimation(simSpeed, true, true, false, _combat, false);
            }
            else
            {
                _humanoidVisual?.UpdateAnimation(simSpeed, onFloor, isCrouch, isSprint, _combat, false);
            }
            if (hasArt && ShowcaseMode != ShowcaseAnimMode.Throwing)
            {
                UpdateShowcaseHeldBox();
            }
            UpdateModeLabel();
        }

        private void UpdateShowcaseHeldBox()
        {
            if (_showcaseBoxVisual == null) return;
            _showcaseBoxVisual.Visible = true;
            float s = Team == TeamRole.Kid ? 0.94f : 1.12f;
            if (_humanoidVisual != null && _humanoidVisual.TryGetHeldCerealGlobalTransform(out Transform3D hx))
            {
                _showcaseBoxVisual.GlobalTransform = new Transform3D(hx.Basis.Scaled(Vector3.One * s), hx.Origin);
            }
            else
            {
                _showcaseBoxVisual.Position = Team == TeamRole.Kid
                    ? new Vector3(0f, 0.82f, -0.34f)
                    : new Vector3(0f, 1.24f, -0.44f);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            if (IsDead) return;

            float dt = (float)delta;

            if (ShowcaseMode != ShowcaseAnimMode.None)
            {
                PhysicsShowcase(dt);
                return;
            }

            if (Mode != DummyMode.HideSpotPatrol || MatchManager.IsRoundOver) return;

            Vector3 vel = Velocity;

            if (!IsOnFloor())
            {
                vel.Y += GetGravity().Y * dt;
            }
            else if (vel.Y < 0f)
            {
                vel.Y = 0f;
            }

            if (_combat != null && _combat.IsStunned)
            {
                vel.X = 0f;
                vel.Z = 0f;
                Velocity = vel;
                MoveAndSlide();
                return;
            }

            if (_patrolPauseTimer > 0f)
            {
                _patrolPauseTimer -= dt;
                vel.X = 0f;
                vel.Z = 0f;
                Velocity = vel;
                MoveAndSlide();
                return;
            }

            Vector3 target = _patrolStep switch
            {
                0 => HideSpotCenter,
                1 => PatrolPointB,
                2 => HideSpotCenter,
                _ => PatrolPointA
            };

            Vector3 toTarget = target - GlobalPosition;
            toTarget.Y = 0f;
            float dist = toTarget.Length();

            if (dist < 0.2f)
            {
                bool isHideStep = (_patrolStep == 0 || _patrolStep == 2);
                _patrolPauseTimer = isHideStep ? PauseInsideHideSpot : PauseAtEnds;
                _patrolStep = (_patrolStep + 1) % 4;

                vel.X = 0f;
                vel.Z = 0f;
            }
            else
            {
                float moveSpeed = PatrolSpeed;
                if (ShowcaseAnimatorClips)
                {
                    moveSpeed = _patrolStep switch
                    {
                        0 => 2.2f, // Sneak
                        1 => 3.4f, // Jog
                        2 => 2.2f, // Sneak
                        _ => 5.2f  // Sprint
                    };
                }
                Vector3 dir = toTarget / dist;
                vel.X = dir.X * moveSpeed;
                vel.Z = dir.Z * moveSpeed;

                float targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
                Vector3 rot = Rotation;
                rot.Y = Mathf.LerpAngle(rot.Y, targetYaw, 8f * dt);
                Rotation = rot;
            }

            Velocity = vel;
            MoveAndSlide();
        }

        private void PhysicsShowcase(float dt)
        {
            Vector3 vel = Velocity;
            if (!IsOnFloor()) vel.Y += GetGravity().Y * 2.0f * dt;
            else if (vel.Y < 0f) vel.Y = 0f;

            if (ShowcaseMode is ShowcaseAnimMode.Jump or ShowcaseAnimMode.HoldingCerealJump)
            {
                if (IsOnFloor() && _showcasePhaseTimer >= 1.65f)
                {
                    _showcasePhaseTimer = 0f;
                    vel.Y = 6.2f;
                }
                vel.X = 0f;
                vel.Z = 0f;
            }
            else if (ShowcaseMode is ShowcaseAnimMode.Walk or ShowcaseAnimMode.Run or ShowcaseAnimMode.CrouchSneak
                or ShowcaseAnimMode.HoldingCerealWalk or ShowcaseAnimMode.HoldingCerealRun or ShowcaseAnimMode.HoldingCerealCrouchSneak)
            {
                bool isRun = ShowcaseMode is ShowcaseAnimMode.Run or ShowcaseAnimMode.HoldingCerealRun;
                bool isWalk = ShowcaseMode is ShowcaseAnimMode.Walk or ShowcaseAnimMode.HoldingCerealWalk;
                float halfLen = isRun ? 2.3f : 1.55f;
                float speed = isRun ? 6.2f : (isWalk ? 3.0f : 2.1f);
                float period = (halfLen * 2f) / speed;
                float u = (_showcaseTime % (period * 2f)) / period;
                float zOffset = u <= 1f ? Mathf.Lerp(-halfLen, halfLen, u) : Mathf.Lerp(halfLen, -halfLen, u - 1f);
                float facingDir = u <= 1f ? 1f : -1f;
                Vector3 target = _initialSpawnPosition + new Vector3(0f, 0f, zOffset);
                Vector3 cur = GlobalPosition;
                GlobalPosition = new Vector3(target.X, cur.Y, target.Z);
                Rotation = new Vector3(0f, facingDir > 0f ? Mathf.Pi : 0f, 0f);
                vel.X = 0f;
                vel.Z = 0f;
            }
            else
            {
                vel.X = 0f;
                vel.Z = 0f;
            }

            Velocity = vel;
            MoveAndSlide();
        }
    }
}
