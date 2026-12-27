namespace Gameplay.Audio;

using Godot;
using System.Collections.Generic;

/// <summary>
/// Global 2D (non-positional) audio channel — countdown beeps, event klaxons,
/// thunder, kill confirms. An AUTOLOAD: player-attached AudioStreamPlayer3Ds
/// die with their player node, so announcer-style sounds must live here.
/// Streams are loaded lazily and missing files fail silently (a warning once),
/// so the game never crashes over an un-imported asset.
/// </summary>
public partial class UiAudio : Node
{
    public static UiAudio Instance { get; private set; }

    [Export(PropertyHint.Range, "-40,6,0.5")]
    public float VolumeDb { get; set; } = -6f;

    private const string SoundDir = "res://Assets/SoundEffects/UI/";
    private const int MaxPlayers = 8;

    private readonly List<AudioStreamPlayer> _pool = new();
    private readonly Dictionary<string, AudioStream> _streams = new();
    private readonly HashSet<string> _warned = new();

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    // NOTE: the countdown beep / bomb-tick players were removed with the countdown
    // audio itself (JamHud.updateCountdown) — the timer is silent by design now.
    // beep.wav, beep_final.wav and bomb_tick.wav are still on disk if it comes back.

    // The Doom Clock klaxon / event sting were removed with the countdown beeps —
    // klaxon.wav and event_start.wav remain on disk if they are ever wanted back.

    /// <summary>
    /// Storm thunder. Fires every few seconds for the whole back half of a round,
    /// so it is deliberately well under the stingers — it is ambience, not an alert.
    /// </summary>
    public void PlayThunder() => play("thunder", volumeOffset: -4f);

    public void PlayKillConfirm() => play("kill_confirm");

    public void PlayRoundStart() => play("round_start");

    public void PlayWin() => play("win", volumeOffset: 1f);

    public void PlayLose() => play("lose", volumeOffset: 1f);

    private static bool IsHeadlessServer() =>
        OS.HasFeature("dedicated_server") || DisplayServer.GetName() == "headless";

    /// <summary>Ambient music bed; loops until stopped. Safe to call repeatedly.</summary>
    public void StartMusic()
    {
        if (IsHeadlessServer())
            return;

        if (_music is not null && _music.Playing)
            return;

        AudioStream stream = resolve("music_loop");
        if (stream is null)
            return;

        // MP3/WAV don't loop by default — force it on the stream we generated.
        if (stream is AudioStreamWav wav)
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;

        _music ??= createMusicPlayer();
        _music.Stream = stream;
        _music.VolumeDb = MusicVolumeDb;
        _music.Play();
    }

    public void StopMusic() => _music?.Stop();

    [Export(PropertyHint.Range, "-40,0,0.5")]
    public float MusicVolumeDb { get; set; } = -20f;

    private AudioStreamPlayer _music;

    private AudioStreamPlayer createMusicPlayer()
    {
        var player = new AudioStreamPlayer { Bus = "Master" };
        AddChild(player);

        // Restart on finish in case the loop flag doesn't survive import.
        player.Finished += () =>
        {
            if (IsInstanceValid(player) && player.Stream is not null)
                player.Play();
        };

        return player;
    }

    private void play(string name, float pitch = 1f, float volumeOffset = 0f)
    {
        // The dedicated/headless server runs the same autoloads — stay silent.
        if (IsHeadlessServer())
            return;

        AudioStream stream = resolve(name);
        if (stream is null)
            return;

        AudioStreamPlayer player = getAvailablePlayer();
        if (player is null)
            return;

        player.Stream = stream;
        player.PitchScale = pitch;
        player.VolumeDb = VolumeDb + volumeOffset;
        player.Play();
    }

    private AudioStream resolve(string name)
    {
        if (_streams.TryGetValue(name, out AudioStream cached))
            return cached;

        string path = $"{SoundDir}{name}.wav";
        AudioStream stream = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;

        if (stream is null && _warned.Add(name))
            GD.PushWarning($"UiAudio: missing sound '{path}' — open the editor once so new assets import.");

        _streams[name] = stream;
        return stream;
    }

    private AudioStreamPlayer getAvailablePlayer()
    {
        foreach (AudioStreamPlayer player in _pool)
        {
            if (!player.Playing)
                return player;
        }

        if (_pool.Count >= MaxPlayers)
            return _pool[0];

        var created = new AudioStreamPlayer();
        AddChild(created);
        _pool.Add(created);
        return created;
    }
}
