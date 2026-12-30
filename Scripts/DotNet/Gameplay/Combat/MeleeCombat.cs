using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Environment;
using Gameplay.Multiplayer;
using Gameplay.Teams;
using Gameplay.Testing;

namespace Gameplay.Combat
{
    public partial class MeleeCombat : Node
    {
        public enum CombatSfxKind
        {
            LightHit = 0,
            HeavyWindup = 1,
            HeavySwing = 2,
            HeavyHit = 3,
            ParryUse = 4,
            ParrySuccess = 5,
            LightSwing = 6
        }

        [Export] public float HeavyHoldThreshold = 0.28f;
        [Export] public float HeavyWindupTime = 0.65f;
        [Export] public float LightDamage = 10f;
        [Export] public float HeavyDamage = 35f;
        [Export] public float LightRecoveryTime = 0.58f;
        [Export] public float HeavyRecoveryTime = 0.55f;
        [Export] public float ParryWindow = 0.9f;
        [Export] public float ParrySuccessCooldown = 1.0f;
        [Export] public float ParryWhiffCooldown = 4.5f;
        [Export] public float LightParryStunDuration = 1.8f;
        [Export] public float HeavyParryStunDuration = 2.5f;
        [Export] public float MeleeConeHalfAngleDeg = 55f;
        [Export] public float MeleeRange = 2.8f;
        [Export] public ShapeCast3D Hitbox;

        [Export] public bool IsChargingAttack { get; private set; } = false;
        [Export] public bool IsWindingUp { get; private set; } = false;
        [Export] public bool IsLightAttacking { get; private set; } = false;
        [Export] public bool IsParrying { get; private set; } = false;
        [Export] public bool IsStunned { get; private set; } = false;

        public float ParryCooldownRemaining => Mathf.Max(_parryCooldownTimer, 0f);
        public float AttackCooldownRemaining => Mathf.Max(_attackRecoveryTimer, 0f);
        public float StunRemaining => Mathf.Max(_stunTimer, 0f);
        public float AttackHoldRatio => HeavyWindupTime > 0f ? Mathf.Clamp(_attackHoldTimer / HeavyWindupTime, 0f, 1f) : 0f;

        [Signal] public delegate void AttackExecutedEventHandler(bool isHeavy);
        [Signal] public delegate void ParrySucceededEventHandler();
        [Signal] public delegate void ParryWhiffedEventHandler();
        [Signal] public delegate void StunnedEventHandler(float duration);

        private float _attackHoldTimer = 0f;
        private float _attackRecoveryTimer = 0f;
        private float _lightFlashTimer = 0f;
        private float _parryActiveTimer = 0f;
        private float _parryCooldownTimer = 0f;
        private bool _parrySucceededThisWindow = false;
        private float _stunTimer = 0f;
        private Node3D _owner;

        private bool _prevWindingUp, _prevLight, _prevParrying, _prevStunned;

        private AudioStreamPlayer3D _sfxPlayerA;
        private AudioStreamPlayer3D _sfxPlayerB;
        private readonly AudioStream[] _sfxClips = new AudioStream[7];
        private readonly Random _sfxRng = new();

        public override void _Ready()
        {
            _owner = GetParent<Node3D>();
            if (Hitbox != null) Hitbox.CollideWithAreas = true;
            SetupCombatAudio();
        }

        private void SetupCombatAudio()
        {
            if (_owner == null) return;

            _sfxPlayerA = new AudioStreamPlayer3D
            {
                Name = "CombatSfxPlayerA",
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 18f,
                UnitSize = 3.2f,
                VolumeDb = -4f
            };
            _sfxPlayerB = new AudioStreamPlayer3D
            {
                Name = "CombatSfxPlayerB",
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 24f,
                UnitSize = 3.8f,
                VolumeDb = -2f
            };
            _owner.CallDeferred(Node.MethodName.AddChild, _sfxPlayerA);
            _owner.CallDeferred(Node.MethodName.AddChild, _sfxPlayerB);

            _sfxClips[(int)CombatSfxKind.LightHit] = LoadSfx("res://Assets/Audio/SFX/combat_light_hit");
            _sfxClips[(int)CombatSfxKind.HeavyWindup] = LoadSfx("res://Assets/Audio/SFX/combat_heavy_windup");
            _sfxClips[(int)CombatSfxKind.HeavySwing] = LoadSfx("res://Assets/Audio/SFX/combat_heavy_swing");
            _sfxClips[(int)CombatSfxKind.HeavyHit] = LoadSfx("res://Assets/Audio/SFX/combat_heavy_hit");
            _sfxClips[(int)CombatSfxKind.ParryUse] = LoadSfx("res://Assets/Audio/SFX/combat_parry_use");
            _sfxClips[(int)CombatSfxKind.ParrySuccess] = LoadSfx("res://Assets/Audio/SFX/combat_parry_success");
            _sfxClips[(int)CombatSfxKind.LightSwing] = _sfxClips[(int)CombatSfxKind.HeavySwing];
        }

        private static AudioStream LoadSfx(string basePath)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                string path = basePath + ext;
                if (ResourceLoader.Exists(path)) return ResourceLoader.Load<AudioStream>(path);
            }
            return null;
        }

        private void TriggerCombatSfx(CombatSfxKind kind)
        {
            if (IsOnlineServer)
            {
                Rpc(nameof(RpcPlayCombatSfx), (int)kind);
            }
            else if (!SuppressSpawnBroadcast)
            {
                PlayCombatSfxLocal(kind);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcPlayCombatSfx(int kindInt)
        {
            int sender = Multiplayer.GetRemoteSenderId();
            if (sender != 0 && sender != 1) return;
            if (kindInt < 0 || kindInt >= _sfxClips.Length) return;
            PlayCombatSfxLocal((CombatSfxKind)kindInt);
        }

        private void PlayCombatSfxLocal(CombatSfxKind kind)
        {
            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;
            AudioStream clip = _sfxClips[(int)kind];
            if (clip == null) return;

            bool usePlayerB = kind is CombatSfxKind.LightHit or CombatSfxKind.HeavyHit or CombatSfxKind.ParrySuccess;
            AudioStreamPlayer3D player = usePlayerB ? _sfxPlayerB : _sfxPlayerA;
            if (player == null) return;

            player.Stream = clip;
            switch (kind)
            {
                case CombatSfxKind.LightHit:
                    player.VolumeDb = -2f;
                    player.MaxDistance = 16f;
                    player.PitchScale = 0.94f + (float)_sfxRng.NextDouble() * 0.14f;
                    break;
                case CombatSfxKind.LightSwing:
                    player.VolumeDb = -5.5f;
                    player.MaxDistance = 15f;
                    player.PitchScale = 1.42f + (float)_sfxRng.NextDouble() * 0.16f;
                    break;
                case CombatSfxKind.HeavyWindup:
                    player.VolumeDb = -7f;
                    player.MaxDistance = 16f;
                    player.PitchScale = 0.98f;
                    break;
                case CombatSfxKind.HeavySwing:
                    player.VolumeDb = -4f;
                    player.MaxDistance = 18f;
                    player.PitchScale = 0.94f + (float)_sfxRng.NextDouble() * 0.10f;
                    break;
                case CombatSfxKind.HeavyHit:
                    player.VolumeDb = -1f;
                    player.MaxDistance = 20f;
                    player.PitchScale = 0.92f + (float)_sfxRng.NextDouble() * 0.10f;
                    break;
                case CombatSfxKind.ParryUse:
                    player.VolumeDb = -7f;
                    player.MaxDistance = 14f;
                    player.PitchScale = 1.0f;
                    break;
                case CombatSfxKind.ParrySuccess:
                    player.VolumeDb = 0f;
                    player.MaxDistance = 24f;
                    player.PitchScale = 1.02f;
                    break;
            }
            player.Play();
        }

        public bool SuppressSpawnBroadcast { get; set; } = false;

        private bool IsOnlineServer =>
            !SuppressSpawnBroadcast && IsInsideTree() && NetworkManager.Instance != null && NetworkManager.Instance.IsOnline && Multiplayer.IsServer();

        private void BroadcastVisualsIfChanged(bool force = false)
        {
            if (!IsOnlineServer) return;

            if (force || _prevWindingUp != IsWindingUp || _prevLight != IsLightAttacking || _prevParrying != IsParrying || _prevStunned != IsStunned)
            {
                _prevWindingUp = IsWindingUp;
                _prevLight = IsLightAttacking;
                _prevParrying = IsParrying;
                _prevStunned = IsStunned;
                Rpc(nameof(RpcSyncCombatVisuals), IsWindingUp, IsLightAttacking, IsParrying, IsStunned, ParryCooldownRemaining, StunRemaining);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcSyncCombatVisuals(bool windingUp, bool lightAttacking, bool parrying, bool stunned, float parryCd, float stunRem)
        {
            int sender = Multiplayer.GetRemoteSenderId();
            if (sender != 0 && sender != 1) return;

            IsWindingUp = windingUp;
            IsLightAttacking = lightAttacking;
            IsParrying = parrying;
            IsStunned = stunned;
            _parryCooldownTimer = parryCd;
            _stunTimer = stunRem;
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcNotifyAttackExecuted(bool isHeavy)
        {
            int sender = Multiplayer.GetRemoteSenderId();
            if (sender != 0 && sender != 1) return;
            EmitSignal(SignalName.AttackExecuted, isHeavy);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcNotifyParrySucceeded()
        {
            int sender = Multiplayer.GetRemoteSenderId();
            if (sender != 0 && sender != 1) return;
            EmitSignal(SignalName.ParrySucceeded);
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (!Multiplayer.IsServer())
            {
                if (IsWindingUp) _attackHoldTimer = Mathf.Min(_attackHoldTimer + dt, HeavyWindupTime);
                else _attackHoldTimer = 0f;
                if (_parryCooldownTimer > 0f && !IsParrying) _parryCooldownTimer = Mathf.Max(0f, _parryCooldownTimer - dt);
                if (_stunTimer > 0f && IsStunned) _stunTimer = Mathf.Max(0f, _stunTimer - dt);
                return;
            }

            if (_lightFlashTimer > 0f)
            {
                _lightFlashTimer -= dt;
                if (_lightFlashTimer <= 0f)
                {
                    IsLightAttacking = false;
                }
            }

            if (_attackRecoveryTimer > 0f)
            {
                _attackRecoveryTimer -= dt;
            }

            if (!IsParrying && _parryCooldownTimer > 0f)
            {
                _parryCooldownTimer -= dt;
            }

            if (IsStunned)
            {
                _stunTimer -= dt;
                if (_stunTimer <= 0f)
                {
                    IsStunned = false;
                }
                BroadcastVisualsIfChanged();
                return;
            }

            if (IsParrying)
            {
                _parryActiveTimer -= dt;
                if (_parryActiveTimer <= 0f)
                {
                    IsParrying = false;
                    if (!_parrySucceededThisWindow)
                    {
                        _parryCooldownTimer = ParryWhiffCooldown;
                        EmitSignal(SignalName.ParryWhiffed);
                    }
                }
            }

            if (IsChargingAttack || IsWindingUp)
            {
                _attackHoldTimer += dt;

                if (IsChargingAttack && _attackHoldTimer >= HeavyHoldThreshold)
                {
                    IsChargingAttack = false;
                    IsWindingUp = true;
                    TriggerCombatSfx(CombatSfxKind.HeavyWindup);
                }

                if (IsWindingUp && _attackHoldTimer >= HeavyWindupTime)
                {
                    ExecuteStrike(HeavyDamage, isHeavy: true);
                }
            }

            BroadcastVisualsIfChanged();
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcBeginAttackInput()
        {
            if (!Multiplayer.IsServer()) return;
            if (IsChargingAttack || IsWindingUp || IsParrying || IsStunned || _attackRecoveryTimer > 0f) return;

            IsChargingAttack = true;
            _attackHoldTimer = 0f;
            BroadcastVisualsIfChanged();
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcReleaseAttackInput()
        {
            if (!Multiplayer.IsServer()) return;

            if (IsChargingAttack)
            {
                IsChargingAttack = false;
                _attackHoldTimer = 0f;
                ExecuteStrike(LightDamage, isHeavy: false);
            }
            BroadcastVisualsIfChanged();
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
        public void RpcParry()
        {
            if (!Multiplayer.IsServer()) return;
            if (_parryCooldownTimer > 0f || IsParrying || IsChargingAttack || IsWindingUp || IsStunned) return;

            IsParrying = true;
            _parryActiveTimer = ParryWindow;
            _parrySucceededThisWindow = false;
            TriggerCombatSfx(CombatSfxKind.ParryUse);
            BroadcastVisualsIfChanged();
        }

        public void NotifyParrySucceeded()
        {
            _parrySucceededThisWindow = true;
            IsParrying = false;
            _parryActiveTimer = 0f;
            _parryCooldownTimer = ParrySuccessCooldown;
            TriggerCombatSfx(CombatSfxKind.ParrySuccess);
            EmitSignal(SignalName.ParrySucceeded);
            if (IsOnlineServer) Rpc(nameof(RpcNotifyParrySucceeded));
            BroadcastVisualsIfChanged(force: true);
        }

        public void ResetState()
        {
            IsChargingAttack = false;
            IsWindingUp = false;
            IsLightAttacking = false;
            IsParrying = false;
            IsStunned = false;
            _attackHoldTimer = 0f;
            _attackRecoveryTimer = 0f;
            _lightFlashTimer = 0f;
            _parryActiveTimer = 0f;
            _parryCooldownTimer = 0f;
            _parrySucceededThisWindow = false;
            _stunTimer = 0f;
            BroadcastVisualsIfChanged(force: true);
        }

        public void ApplyStun(float duration)
        {
            if (!Multiplayer.IsServer()) return;

            IsStunned = true;
            _stunTimer = duration;
            IsChargingAttack = false;
            IsWindingUp = false;
            IsLightAttacking = false;
            IsParrying = false;
            _attackHoldTimer = 0f;
            _lightFlashTimer = 0f;
            _parryActiveTimer = 0f;

            EmitSignal(SignalName.Stunned, duration);
            if (_owner is PlayerCharacter stunnedPc && stunnedPc.HasArtifact)
            {
                stunnedPc.CarriedArtifact.Drop(stunnedPc.GlobalPosition + Vector3.Up * 0.9f, stunnedPc);
            }
            BroadcastVisualsIfChanged(force: true);
        }

        private void ExecuteStrike(float damage, bool isHeavy)
        {
            IsChargingAttack = false;
            IsWindingUp = false;
            _attackHoldTimer = 0f;
            _attackRecoveryTimer = isHeavy ? HeavyRecoveryTime : LightRecoveryTime;

            if (!isHeavy)
            {
                IsLightAttacking = true;
                _lightFlashTimer = 0.18f;
                TriggerCombatSfx(CombatSfxKind.LightSwing);
            }
            else
            {
                TriggerCombatSfx(CombatSfxKind.HeavySwing);
            }

            EmitSignal(SignalName.AttackExecuted, isHeavy);
            if (IsOnlineServer) Rpc(nameof(RpcNotifyAttackExecuted), isHeavy);
            BroadcastVisualsIfChanged(force: true);

            if (Hitbox == null || _owner == null) return;

            Hitbox.ForceShapecastUpdate();
            HashSet<Node3D> processed = new();
            bool hitAny = false;

            Node3D aimSource = Hitbox.GetParent<Node3D>() ?? _owner;
            Vector3 origin = aimSource.GlobalPosition;
            Vector3 aimForward = -aimSource.GlobalTransform.Basis.Z.Normalized();
            Vector3 flatAimForward = new Vector3(aimForward.X, 0f, aimForward.Z);
            if (flatAimForward.LengthSquared() > 0.0001f) flatAimForward = flatAimForward.Normalized();
            else flatAimForward = aimForward;

            for (int i = 0; i < Hitbox.GetCollisionCount(); i++)
            {
                var collider = Hitbox.GetCollider(i);

                HideSpot hideSpot = collider as HideSpot ?? (collider as Node)?.GetParent() as HideSpot;
                if (hideSpot != null)
                {
                    if (hideSpot.HitHiddenPlayers(_owner, damage, processed))
                    {
                        hitAny = true;
                    }
                    continue;
                }

                if (collider is not Node3D target || target == _owner || !processed.Add(target))
                {
                    continue;
                }

                if (_owner is ITeamMember atkMember && target is ITeamMember tgtMember && atkMember.Team == tgtMember.Team)
                {
                    continue;
                }

                var targetHealth = target.GetNodeOrNull<HealthSystem>("HealthSystem");
                if (targetHealth != null && targetHealth.IsDead)
                {
                    continue;
                }

                Vector3 targetCenter = target.GlobalPosition + Vector3.Up * 1.0f;
                Vector3 toTarget = targetCenter - origin;
                float distance = toTarget.Length();
                if (distance > MeleeRange + 1.0f) continue;

                Vector3 flatToTarget = new Vector3(toTarget.X, 0f, toTarget.Z);
                if (flatToTarget.LengthSquared() > 0.0001f)
                {
                    flatToTarget = flatToTarget.Normalized();
                    float dot = Mathf.Clamp(flatAimForward.Dot(flatToTarget), -1f, 1f);
                    float angleDeg = Mathf.RadToDeg(Mathf.Acos(dot));
                    if (angleDeg > MeleeConeHalfAngleDeg)
                    {
                        continue;
                    }
                }

                var targetCombat = target.GetNodeOrNull<MeleeCombat>("MeleeCombat");
                if (targetCombat != null && targetCombat.IsParrying)
                {
                    targetCombat.NotifyParrySucceeded();
                    ApplyStun(isHeavy ? HeavyParryStunDuration : LightParryStunDuration);
                    return;
                }

                if (target is PlayerCharacter hitTarget)
                {
                    hitTarget.LastDamageImpulse = flatAimForward * (isHeavy ? 6.2f : 3.6f) + Vector3.Up * (isHeavy ? 2.4f : 1.5f);
                }

                targetHealth?.TakeDamage(damage);
                hitAny = true;

                if (isHeavy && target is PlayerCharacter hitPc && hitPc.HasArtifact)
                {
                    hitPc.CarriedArtifact.Drop(hitPc.GlobalPosition + Vector3.Up * 0.9f, hitPc);
                }

                if (target is DummyPlayer dummy && dummy.IsHidden)
                {
                    dummy.RevealBriefly(1.2f);
                }
            }

            if (hitAny)
            {
                TriggerCombatSfx(isHeavy ? CombatSfxKind.HeavyHit : CombatSfxKind.LightHit);
            }
        }

        public void StartHeavyAttack()
        {
            if (!Multiplayer.IsServer()) return;
            if (IsChargingAttack || IsWindingUp || IsParrying || IsStunned || _attackRecoveryTimer > 0f) return;

            IsChargingAttack = false;
            IsWindingUp = true;
            _attackHoldTimer = HeavyHoldThreshold;
            TriggerCombatSfx(CombatSfxKind.HeavyWindup);
            BroadcastVisualsIfChanged();
        }

        public void StartLightAttack()
        {
            if (!Multiplayer.IsServer()) return;
            if (IsChargingAttack || IsWindingUp || IsParrying || IsStunned || _attackRecoveryTimer > 0f) return;

            ExecuteStrike(LightDamage, isHeavy: false);
        }

        public void Parry()
        {
            if (Multiplayer.IsServer()) RpcParry();
        }
    }
}
