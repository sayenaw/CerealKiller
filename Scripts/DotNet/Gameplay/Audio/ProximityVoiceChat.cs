using Godot;
using System;
using Gameplay.Characters;
using Gameplay.Items;
using Gameplay.Multiplayer;
using Gameplay.Settings;

namespace Gameplay.Audio
{
    public partial class ProximityVoiceChat : Node3D
    {
        public static float LocalMicLevel { get; private set; } = 0f;

        private const int TargetSampleRate = 16000;
        private const int ChunkSamples = 320; // 20ms at 16kHz

        private PlayerCharacter _owner;
        private AudioStreamPlayer _micPlayer;
        private AudioEffectCapture _captureEffect;
        private AudioStreamPlayer3D _voicePlayer;
        private AudioStreamGeneratorPlayback _playback;

        private readonly float[] _accumBuffer = new float[ChunkSamples * 4];
        private int _accumCount = 0;
        private float _resamplePhase = 0f;
        private float _occlusionTimer = 0f;
        private bool _isOccluded = false;
        private bool _micActive = false;

        public override void _Ready()
        {
            _owner = GetParentOrNull<PlayerCharacter>();

            _voicePlayer = GetNodeOrNull<AudioStreamPlayer3D>("VoicePlayer3D");
            if (_voicePlayer == null)
            {
                _voicePlayer = new AudioStreamPlayer3D
                {
                    Name = "VoicePlayer3D",
                    Bus = "Voice",
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                    MaxDistance = 20.0f,
                    UnitSize = 3.2f
                };
                AddChild(_voicePlayer);
            }

            if (ShouldSkipVoice()) return;

            if (_owner != null && _owner.IsMultiplayerAuthority())
            {
                InitLocalMic();
            }
            else
            {
                InitRemotePlayback();
            }
        }

        private static bool ShouldSkipVoice()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string raw in OS.GetCmdlineUserArgs())
            {
                if (raw.StartsWith("--autotest-", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private void InitLocalMic()
        {
            int micBusIdx = AudioServer.GetBusIndex("MicCapture");
            if (micBusIdx < 0 || AudioServer.GetBusEffectCount(micBusIdx) <= 0) return;

            _captureEffect = AudioServer.GetBusEffect(micBusIdx, 0) as AudioEffectCapture;
            if (_captureEffect == null) return;

            try
            {
                _micPlayer = new AudioStreamPlayer
                {
                    Name = "MicInputPlayer",
                    Stream = new AudioStreamMicrophone(),
                    Bus = "MicCapture"
                };
                AddChild(_micPlayer);
                _micPlayer.Play();
                _micActive = true;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[ProximityVoiceChat] Could not start microphone: {ex.Message}");
                _micActive = false;
            }
        }

        private void InitRemotePlayback()
        {
            var gen = new AudioStreamGenerator
            {
                MixRate = TargetSampleRate,
                BufferLength = 0.25f
            };
            _voicePlayer.Stream = gen;
            _voicePlayer.Play();
            _playback = _voicePlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }

        public override void _Process(double delta)
        {
            if (_owner == null || !IsInstanceValid(_owner)) return;

            if (_owner.IsMultiplayerAuthority())
            {
                ProcessLocalMic();
            }
            else
            {
                ProcessRemoteOcclusion((float)delta);
            }
        }

        private void ProcessLocalMic()
        {
            if (!_micActive || _captureEffect == null)
            {
                LocalMicLevel = 0f;
                return;
            }

            int avail = _captureEffect.GetFramesAvailable();
            if (avail <= 0) return;

            Vector2[] frames = _captureEffect.GetBuffer(avail);
            float mixRate = AudioServer.GetMixRate();
            if (mixRate <= 100f) mixRate = 48000f;
            float ratio = mixRate / TargetSampleRate;

            float sumSq = 0f;
            int outSamples = 0;

            while (_resamplePhase < frames.Length)
            {
                int idx = Mathf.Clamp((int)_resamplePhase, 0, frames.Length - 1);
                float mono = (frames[idx].X + frames[idx].Y) * 0.5f * GameSettings.MicGain;
                mono = Mathf.Clamp(mono, -1f, 1f);
                sumSq += mono * mono;
                outSamples++;

                if (_accumCount < _accumBuffer.Length)
                {
                    _accumBuffer[_accumCount++] = mono;
                }
                _resamplePhase += ratio;
            }
            _resamplePhase -= frames.Length;

            float rms = outSamples > 0 ? Mathf.Sqrt(sumSq / outSamples) : 0f;
            LocalMicLevel = Mathf.Lerp(LocalMicLevel, Mathf.Clamp(rms * 4.5f, 0f, 1f), 0.35f);

            bool allowed = GameSettings.VoiceEnabled
                && (!_owner.IsDead)
                && (!GameSettings.PushToTalk || Input.IsActionPressed("push_to_talk"))
                && rms >= GameSettings.MicThreshold;

            bool isOnline = NetworkManager.Instance != null && NetworkManager.Instance.IsOnline;

            while (_accumCount >= ChunkSamples)
            {
                if (allowed && isOnline)
                {
                    byte[] encoded = new byte[ChunkSamples];
                    for (int i = 0; i < ChunkSamples; i++)
                    {
                        encoded[i] = EncodeMuLaw(_accumBuffer[i]);
                    }
                    Rpc(nameof(RpcVoiceChunk), encoded);
                }

                int remaining = _accumCount - ChunkSamples;
                if (remaining > 0)
                {
                    Array.Copy(_accumBuffer, ChunkSamples, _accumBuffer, 0, remaining);
                }
                _accumCount = remaining;
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, CallLocal = false)]
        public void RpcVoiceChunk(byte[] mulawData)
        {
            if (_playback == null || mulawData == null || mulawData.Length == 0) return;
            if (!GameSettings.VoiceEnabled) return;

            var cam = GetViewport()?.GetCamera3D();
            if (cam != null && cam.GlobalPosition.DistanceTo(GlobalPosition) > 22f) return;

            int pushable = _playback.GetFramesAvailable();
            int count = Math.Min(mulawData.Length, pushable);
            for (int i = 0; i < count; i++)
            {
                float sample = DecodeMuLaw(mulawData[i]);
                _playback.PushFrame(new Vector2(sample, sample));
            }
        }

        private void ProcessRemoteOcclusion(float dt)
        {
            if (_voicePlayer == null) return;

            _occlusionTimer -= dt;
            if (_occlusionTimer > 0f) return;
            _occlusionTimer = 0.10f;

            var cam = GetViewport()?.GetCamera3D();
            if (cam == null) return;

            Vector3 from = cam.GlobalPosition;
            Vector3 to = _owner.GlobalPosition + Vector3.Up * 1.25f;
            float dist = from.DistanceTo(to);

            if (dist > 22f)
            {
                _isOccluded = true;
            }
            else
            {
                var exclude = new Godot.Collections.Array<Rid>();
                var players = GetTree().GetNodesInGroup("Players");
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] is CollisionObject3D co) exclude.Add(co.GetRid());
                }
                if (Artifact.ActiveInstance != null && IsInstanceValid(Artifact.ActiveInstance))
                {
                    exclude.Add(Artifact.ActiveInstance.GetRid());
                }

                var query = PhysicsRayQueryParameters3D.Create(from, to);
                query.Exclude = exclude;
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                _isOccluded = hit.Count > 0;
            }

            string targetBus = _isOccluded ? "VoiceOccluded" : "Voice";
            if (_voicePlayer.Bus != targetBus)
            {
                _voicePlayer.Bus = targetBus;
            }
            _voicePlayer.VolumeDb = _isOccluded ? -12f : 0f;
        }

        // Standard ITU-T G.711 mu-law 8-bit companding for compact voice packets
        private static byte EncodeMuLaw(float sample)
        {
            int pcm = Math.Clamp((int)(sample * 32767f), -32768, 32767);
            const int bias = 0x84;
            const int clip = 32635;
            int sign = (pcm >> 8) & 0x80;
            if (sign != 0) pcm = -pcm;
            if (pcm > clip) pcm = clip;
            pcm += bias;

            int exponent = 7;
            for (int mask = 0x4000; (pcm & mask) == 0 && exponent > 0; mask >>= 1)
            {
                exponent--;
            }

            int mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        private static float DecodeMuLaw(byte ulaw)
        {
            int u = ~ulaw;
            int sign = u & 0x80;
            int exponent = (u >> 4) & 0x07;
            int mantissa = u & 0x0F;
            int sample = ((mantissa << 3) + 0x84) << exponent;
            sample -= 0x84;
            if (sign != 0) sample = -sample;
            return sample / 32768f;
        }
    }
}
