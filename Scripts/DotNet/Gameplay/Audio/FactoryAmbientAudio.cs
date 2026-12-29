using Godot;

namespace Gameplay.Audio
{
    public partial class FactoryAmbientAudio : Node
    {
        private AudioStreamPlayer _shutdownPlayer;
        private AudioStreamPlayer _phase2Player;
        private float _shutdownTargetDb = -20f;
        private float _phase2TargetDb = -13f;

        public override void _Ready()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _shutdownPlayer = CreateLoopPlayer("ShutdownAmbient", "res://Assets/Audio/Ambient/factory_shutdown", -20f);
            _phase2Player = CreateLoopPlayer("Phase2Ambient", "res://Assets/Audio/Ambient/factory_phase2", -60f);

            if (_shutdownPlayer?.Stream != null) _shutdownPlayer.Play();
            if (_phase2Player?.Stream != null) _phase2Player.Play();
        }

        private AudioStreamPlayer CreateLoopPlayer(string name, string basePath, float startDb)
        {
            AudioStream stream = LoadAudio(basePath);
            if (stream == null) return null;

            if (stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = true;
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
            float targetShut = isLightsOn ? -36f : _shutdownTargetDb;
            float targetP2 = isLightsOn ? _phase2TargetDb : -60f;
            float lerpT = Mathf.Clamp(dt * 1.4f, 0f, 1f);

            if (_shutdownPlayer != null)
            {
                _shutdownPlayer.VolumeDb = Mathf.Lerp(_shutdownPlayer.VolumeDb, targetShut, lerpT);
            }
            if (_phase2Player != null)
            {
                _phase2Player.VolumeDb = Mathf.Lerp(_phase2Player.VolumeDb, targetP2, lerpT);
            }
        }
    }
}
