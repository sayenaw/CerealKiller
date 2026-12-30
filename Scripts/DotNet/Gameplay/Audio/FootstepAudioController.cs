using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;

namespace Gameplay.Audio
{
    public partial class FootstepAudioController : Node3D
    {
        private AudioStreamPlayer3D _stepPlayer;
        private AudioStreamPlayer3D _fxPlayer;

        private readonly List<AudioStream> _walkClips = new();
        private readonly List<AudioStream> _runClips = new();
        private readonly List<AudioStream> _crouchClips = new();
        private readonly List<AudioStream> _stairClips = new();
        private AudioStream _jumpClip;
        private AudioStream _landClip;

        private PlayerCharacter _owner;
        private Vector3 _lastPos;
        private float _distanceAccum = 0f;
        private float _stepCooldownTimer = 0f;
        private bool _hasLastPos = false;
        private readonly Random _rng = new();

        public int StairClipCount => _stairClips.Count;

        public override void _Ready()
        {
            _owner = GetParentOrNull<PlayerCharacter>();

            _stepPlayer = new AudioStreamPlayer3D
            {
                Name = "FootstepPlayer3D",
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 12f,
                UnitSize = 2.0f,
                VolumeDb = -10f
            };
            AddChild(_stepPlayer);

            _fxPlayer = new AudioStreamPlayer3D
            {
                Name = "JumpLandPlayer3D",
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 16f,
                UnitSize = 2.5f,
                VolumeDb = -6f
            };
            AddChild(_fxPlayer);

            LoadClips("res://Assets/Audio/Footsteps/walk_0", 4, _walkClips);
            LoadClips("res://Assets/Audio/Footsteps/run_0", 4, _runClips);
            LoadClips("res://Assets/Audio/Footsteps/crouch_0", 2, _crouchClips);
            LoadClips("res://Assets/Audio/Footsteps/stair_0", 4, _stairClips);
            _jumpClip = LoadSingle("res://Assets/Audio/Footsteps/jump");
            _landClip = LoadSingle("res://Assets/Audio/Footsteps/land");
        }

        private static void LoadClips(string prefix, int count, List<AudioStream> dest)
        {
            for (int i = 1; i <= count; i++)
            {
                var s = LoadSingle($"{prefix}{i}");
                if (s != null) dest.Add(s);
            }
        }

        private static AudioStream LoadSingle(string basePath)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                string path = basePath + ext;
                if (ResourceLoader.Exists(path))
                {
                    return ResourceLoader.Load<AudioStream>(path);
                }
            }
            return null;
        }

        public override void _PhysicsProcess(double delta)
        {
            float dt = (float)delta;
            if (_stepCooldownTimer > 0f)
            {
                _stepCooldownTimer = Mathf.Max(0f, _stepCooldownTimer - dt);
            }

            if (_owner == null || !IsInstanceValid(_owner) || _owner.IsDead)
            {
                _hasLastPos = false;
                _distanceAccum = 0f;
                return;
            }

            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;

            Vector3 pos = _owner.GlobalPosition;
            if (!_hasLastPos)
            {
                _lastPos = pos;
                _hasLastPos = true;
                return;
            }

            float deltaY = pos.Y - _lastPos.Y;
            Vector3 diff = pos - _lastPos;
            diff.Y = 0f;
            float horizDist = diff.Length();
            _lastPos = pos;

            bool onFloor = _owner.IsMultiplayerAuthority() ? _owner.IsOnFloor() : _owner.SyncedIsOnFloor;
            if (!onFloor || horizDist < 0.002f || horizDist > 2.5f) return;

            _distanceAccum += horizDist;

            float speed = _owner.IsMultiplayerAuthority()
                ? (horizDist / Mathf.Max(dt, 0.001f))
                : _owner.SyncedHorizSpeed;
            bool isCrouch = _owner.IsCrouchPressed;
            bool isSprint = _owner.IsSprintPressed && !isCrouch && speed > 5.0f;
            bool onStairs = IsOnStairs(deltaY, horizDist);

            float threshold = isCrouch ? 1.35f : (isSprint ? 2.80f : 1.80f);
            if (onStairs) threshold *= 0.82f;

            float minCooldown = isCrouch ? 0.52f : (isSprint ? 0.31f : 0.42f);
            if (onStairs) minCooldown *= 0.88f;

            if (_distanceAccum >= threshold && _stepCooldownTimer <= 0f)
            {
                _distanceAccum = 0f;
                _stepCooldownTimer = minCooldown;
                PlayStep(isCrouch, isSprint, onStairs);
            }
        }

        private bool IsOnStairs(float deltaY, float horizDist)
        {
            if (_owner != null && _owner.IsMultiplayerAuthority())
            {
                int colCount = _owner.GetSlideCollisionCount();
                for (int i = 0; i < colCount; i++)
                {
                    KinematicCollision3D col = _owner.GetSlideCollision(i);
                    if (col == null || col.GetNormal().Y < 0.45f) continue;

                    Node node = col.GetCollider() as Node;
                    for (int depth = 0; depth < 4 && node != null; depth++)
                    {
                        if (node.IsInGroup("Stairs")) return true;
                        string n = node.Name.ToString().ToLowerInvariant();
                        if (n.Contains("stair") || n.Contains("step") || n.Contains("schody") || n.Contains("ramp"))
                        {
                            return true;
                        }
                        node = node.GetParent();
                    }
                }
            }

            // Remote fallback or un-named ramp detection while grounded
            if (horizDist > 0.01f && Mathf.Abs(deltaY) > 0.014f && (Mathf.Abs(deltaY) / horizDist) > 0.14f)
            {
                return true;
            }
            return false;
        }

        private void PlayStep(bool isCrouch, bool isSprint, bool onStairs)
        {
            if (_stepPlayer == null) return;

            List<AudioStream> bank;
            if (onStairs && _stairClips.Count > 0)
            {
                bank = _stairClips;
            }
            else if (isCrouch && _crouchClips.Count > 0)
            {
                bank = _crouchClips;
            }
            else if (isSprint && _runClips.Count > 0)
            {
                bank = _runClips;
            }
            else
            {
                bank = _walkClips;
            }

            if (bank.Count == 0) bank = _runClips.Count > 0 ? _runClips : _crouchClips;
            if (bank.Count == 0) return;

            _stepPlayer.Stream = bank[_rng.Next(bank.Count)];
            _stepPlayer.PitchScale = isSprint
                ? 0.88f + (float)_rng.NextDouble() * 0.16f
                : 0.92f + (float)_rng.NextDouble() * 0.16f;

            if (isCrouch)
            {
                _stepPlayer.VolumeDb = onStairs ? -21f : -24f;
                _stepPlayer.MaxDistance = onStairs ? 4.2f : 3.2f;
                _stepPlayer.UnitSize = 0.9f;
            }
            else if (isSprint)
            {
                _stepPlayer.VolumeDb = -5f;
                _stepPlayer.MaxDistance = 18.0f;
                _stepPlayer.UnitSize = 3.4f;
            }
            else
            {
                _stepPlayer.VolumeDb = onStairs ? -8f : -10f;
                _stepPlayer.MaxDistance = onStairs ? 13.0f : 11.0f;
                _stepPlayer.UnitSize = 2.2f;
            }

            _stepPlayer.Play();
        }

        public void NotifyJump()
        {
            PlayJumpLandLocal(isLand: false, intensity: 1.0f);
            if (_owner != null && _owner.IsMultiplayerAuthority() && Gameplay.Multiplayer.NetworkManager.Instance?.IsOnline == true)
            {
                Rpc(nameof(RpcPlayJumpLand), false, 1.0f);
            }
        }

        public void NotifyLand(float impactSpeed)
        {
            float intensity = Mathf.Clamp(impactSpeed / 12f, 0.3f, 1.25f);
            PlayJumpLandLocal(isLand: true, intensity: intensity);
            if (_owner != null && _owner.IsMultiplayerAuthority() && Gameplay.Multiplayer.NetworkManager.Instance?.IsOnline == true)
            {
                Rpc(nameof(RpcPlayJumpLand), true, intensity);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, CallLocal = false)]
        public void RpcPlayJumpLand(bool isLand, float intensity)
        {
            PlayJumpLandLocal(isLand, intensity);
        }

        private void PlayJumpLandLocal(bool isLand, float intensity)
        {
            if (_fxPlayer == null || string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;

            AudioStream clip = isLand ? (_landClip ?? _jumpClip) : (_jumpClip ?? _landClip);
            if (clip == null) return;

            _fxPlayer.Stream = clip;
            _fxPlayer.PitchScale = isLand ? Mathf.Lerp(1.05f, 0.85f, Mathf.Clamp(intensity, 0f, 1f)) : 1.08f;
            _fxPlayer.VolumeDb = isLand ? Mathf.Lerp(-12f, -3f, Mathf.Clamp(intensity, 0f, 1f)) : -9f;
            _fxPlayer.MaxDistance = isLand ? 18f : 12f;
            _fxPlayer.Play();
        }
    }
}
