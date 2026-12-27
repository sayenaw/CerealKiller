namespace Gameplay.Audio;

using Godot;
using Godot.Collections;

/// <summary>
/// Inspector-tunable settings for ONE category of player sounds (shots, reloads,
/// deaths...). Applied per playback, so every category can be balanced on its own:
/// how loud, how far it carries, and the shape of the distance falloff.
/// </summary>
[GlobalClass]
public partial class AudioCategory : Resource
{
    /// <summary>Clips for this category; one is picked at random per playback.</summary>
    [Export]
    public Array<AudioStream> Streams { get; set; } = new();

    /// <summary>Loudness offset in decibels. Roughly: +6 dB = twice as loud, -6 dB = half.</summary>
    [Export(PropertyHint.Range, "-40,12,0.5")]
    public float VolumeDb { get; set; }

    /// <summary>Random pitch spread per playback (0 = every playback identical).</summary>
    [Export(PropertyHint.Range, "0,0.3,0.005")]
    public float PitchVariation { get; set; } = 0.045f;

    /// <summary>Hard cutoff in meters: beyond this the sound is fully inaudible. 0 = no limit.</summary>
    [Export(PropertyHint.Range, "0,300,1")]
    public float MaxDistance { get; set; } = 55f;

    /// <summary>
    /// How far the sound "carries": the distance (meters) where falloff starts to
    /// bite. Bigger = stays loud farther out before fading.
    /// </summary>
    [Export(PropertyHint.Range, "0.1,40,0.1")]
    public float UnitSize { get; set; } = 8f;

    /// <summary>
    /// Falloff curve: InverseDistance = gentle/realistic, InverseSquareDistance =
    /// steep (goes quiet fast), Logarithmic = in between, Disabled = same volume
    /// at any distance (UI feedback sounds like the hit confirm).
    /// </summary>
    [Export]
    public AudioStreamPlayer3D.AttenuationModelEnum Attenuation { get; set; }
        = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
}
