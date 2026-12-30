using Godot;

namespace Gameplay.Audio
{
    public partial class FactoryAmbientAudio : Node
    {
        private AudioStreamPlayer _shutdownPlayer;
        private AudioStreamPlayer _phase2GeneratorPlayer;
        private AudioStreamPlayer _phase2MachineryPlayer;

        private const float ShutdownPhase1Db = -20f;
        private const float ShutdownPhase2Db = -38f;
        private const float GeneratorPhase2Db = -15f;
        private const float MachineryPhase2Db = -18f;

        public override void _Ready()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _shutdownPlayer = CreateLoopPlayer("ShutdownAmbient", "res://Assets/Audio/Ambient/factory_shutdown", ShutdownPhase1Db, 1.0f);

            // Layered running-factory ambience for Phase 2 (lights ON)
            _phase2GeneratorPlayer = CreateLoopPlayer("Phase2Generator", "res://Assets/Audio/Ambient/factory_generator_loop", -60f, 0.92f)
                ?? CreateLoopPlayer("Phase2Fallback", "res://Assets/Audio/Ambient/factory_phase2", -60f, 1.0f);
            _phase2MachineryPlayer = CreateLoopPlayer("Phase2Machinery", "res://Assets/Audio/Ambient/factory_machinery_loop", -60f, 0.88f);

            if (_shutdownPlayer?.Stream != null) _shutdownPlayer.Play();
            if (_phase2GeneratorPlayer?.Stream != null) _phase2GeneratorPlayer.Play();
            if (_phase2MachineryPlayer?.Stream != null) _phase2MachineryPlayer.Play();
        }

        private AudioStreamPlayer CreateLoopPlayer(string name, string basePath, float startDb, float pitchScale)
        {
            AudioStream stream = LoadAudio(basePath);
            if (stream == null) return null;

            if (stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = true;
            }
            else if (stream is AudioStreamMP3 mp3)
            {
                mp3.Loop = true;
            }
            else if (stream is AudioStreamWav wav)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            }

            var player = new AudioStreamPlayer
            {
                Name = name,
                Stream = stream,
                VolumeDb = startDb,
                PitchScale = pitchScale,
                Bus = "Ambient"
            };
            AddChild(player);
            return player;
        }

        private static AudioStream LoadAudio(string basePath)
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

        public void SetPhase(bool isLightsOn, float dt)
        {
            float targetShut = isLightsOn ? ShutdownPhase2Db : ShutdownPhase1Db;
            float targetGen = isLightsOn ? GeneratorPhase2Db : -60f;
            float targetMach = isLightsOn ? MachineryPhase2Db : -60f;
            float lerpT = Mathf.Clamp(dt * 1.4f, 0f, 1f);

            if (_shutdownPlayer != null)
            {
                _shutdownPlayer.VolumeDb = Mathf.Lerp(_shutdownPlayer.VolumeDb, targetShut, lerpT);
            }
            if (_phase2GeneratorPlayer != null)
            {
                _phase2GeneratorPlayer.VolumeDb = Mathf.Lerp(_phase2GeneratorPlayer.VolumeDb, targetGen, lerpT);
            }
            if (_phase2MachineryPlayer != null)
            {
                _phase2MachineryPlayer.VolumeDb = Mathf.Lerp(_phase2MachineryPlayer.VolumeDb, targetMach, lerpT);
            }
        }
    }
}
