using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Items;

namespace Gameplay.Audio
{
    public partial class FootstepAudioController : Node3D
    {
        private AudioStreamPlayer3D _stepPlayer;
        private AudioStreamPlayer3D _fxPlayer;

        private readonly List<AudioStream> _walkClips = new();
        private readonly List<AudioStream> _runClips = new();
        private readonly List<AudioStream> _crouchClips = new();
        private AudioStream _jumpClip;
        private AudioStream _landClip;

        private PlayerCharacter _owner;
        private Vector3 _lastPos;
        private float _distanceAccum = 0f;
        private bool _hasLastPos = false;
        private readonly Random _rng = new();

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
            foreach (string ext in new[] { ".ogg", ".wav" })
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
            if (_owner == null || !IsInstanceValid(_owner) || _owner.IsDead)
            {
                _hasLastPos = false;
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

            Vector3 diff = pos - _lastPos;
            diff.Y = 0f;
            float horizDist = diff.Length();
            _lastPos = pos;

            bool onFloor = _owner.IsMultiplayerAuthority() ? _owner.IsOnFloor() : true;
            if (!onFloor || horizDist < 0.002f || horizDist > 2.5f) return;

            _distanceAccum += horizDist;

            bool isCrouch = _owner.IsCrouchPressed;
            bool isSprint = _owner.IsSprintPressed && !isCrouch && horizDist / Mathf.Max((float)delta, 0.001f) > 5.0f;
            float threshold = isCrouch ? 1.05f : (isSprint ? 1.65f : 1.40f);

            if (_distanceAccum >= threshold)
            {
                _distanceAccum -= threshold;
                PlayStep(isCrouch, isSprint);
            }
        }

        private void PlayStep(bool isCrouch, bool isSprint)
        {
            if (_stepPlayer == null) return;

            List<AudioStream> bank = isCrouch && _crouchClips.Count > 0 ? _crouchClips
                : isSprint && _runClips.Count > 0 ? _runClips
                : _walkClips;
            if (bank.Count == 0) bank = _runClips.Count > 0 ? _runClips : _crouchClips;
            if (bank.Count == 0) return;

            _stepPlayer.Stream = bank[_rng.Next(bank.Count)];
            _stepPlayer.PitchScale = 0.92f + (float)_rng.NextDouble() * 0.16f;

            if (isCrouch)
            {
                _stepPlayer.VolumeDb = -24f;
                _stepPlayer.MaxDistance = 3.2f;
                _stepPlayer.UnitSize = 0.8f;
            }
            else if (isSprint)
            {
                _stepPlayer.VolumeDb = -2f;
                _stepPlayer.MaxDistance = 20.0f;
                _stepPlayer.UnitSize = 3.8f;
            }
            else
            {
                _stepPlayer.VolumeDb = -10f;
                _stepPlayer.MaxDistance = 11.0f;
                _stepPlayer.UnitSize = 2.0f;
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
