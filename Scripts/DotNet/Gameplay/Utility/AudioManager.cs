using Godot;
using System;

namespace Gameplay.Utility
{
    public partial class AudioManager : Node
    {
        public static AudioManager Instance { get; private set; }
        
        private AudioStreamPlayer _uiPlayer;
        private AudioStreamPlayer3D _sfxPlayerTemplate;

        public override void _Ready()
        {
            Instance = this;
            
            _uiPlayer = new AudioStreamPlayer();
            AddChild(_uiPlayer);
            
            _sfxPlayerTemplate = new AudioStreamPlayer3D();
            _sfxPlayerTemplate.UnitSize = 10f;
            _sfxPlayerTemplate.MaxDb = 3f;
            AddChild(_sfxPlayerTemplate);
        }

        public void PlaySound3D(string soundName, Vector3 position, float volumeDb = 0f, float pitch = 1f)
        {
            var player = (AudioStreamPlayer3D)_sfxPlayerTemplate.Duplicate();
            GetTree().Root.AddChild(player);
            player.GlobalPosition = position;
            player.VolumeDb = volumeDb;
            player.PitchScale = pitch;
            
            GD.Print($"[Audio] Playing 3D Sound '{soundName}' at {position} (Pitch: {pitch:F1})");
            
            var timer = GetTree().CreateTimer(2.0f);
            timer.Timeout += () => 
            {
                if (IsInstanceValid(player)) player.QueueFree();
            };
        }
    }
}
