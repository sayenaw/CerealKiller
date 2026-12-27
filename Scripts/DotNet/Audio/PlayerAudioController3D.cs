namespace Gameplay.Audio;

using Godot;
using System.Collections.Generic;

/// <summary>
/// Small pooled 3D sound emitter for player presentation events.
/// Gameplay scripts call these methods once; multiplayer code decides whether
/// the local owner or remote proxy should hear the event.
/// Every sound type is an <see cref="AudioCategory"/> resource — tune volume,
/// carry distance, and falloff curve per category in the inspector.
/// </summary>
[GlobalClass]
public partial class PlayerAudioController3D : Node3D
{
	[ExportGroup("Categories")]
	[Export]
	public AudioCategory Shot { get; private set; }

	[Export]
	public AudioCategory Footstep { get; private set; }

	[Export]
	public AudioCategory Bolt { get; private set; }

	[Export]
	public AudioCategory Reload { get; private set; }

	[Export]
	public AudioCategory Landing { get; private set; }

	[Export]
	public AudioCategory Utility { get; private set; }

	[Export]
	public AudioCategory Hit { get; private set; }

	[Export]
	public AudioCategory Death { get; private set; }

	[ExportGroup("Global")]
	/// <summary>Master offset in decibels, added on top of every category's own VolumeDb.</summary>
	[Export(PropertyHint.Range, "-40,12,0.1")]
	public float VolumeDb { get; private set; } = -2f;

	[Export(PropertyHint.Range, "1,32,1")]
	public int PoolSize { get; private set; } = 8;

	/// <summary>Seconds between a shot and its bolt-cycle sound.</summary>
	[Export(PropertyHint.Range, "0.05,1.5,0.05")]
	public float BoltDelay { get; private set; } = 0.4f;

	/// <summary>Seconds between footsteps at normal run speed (cadence scales with speed).</summary>
	[Export(PropertyHint.Range, "0.15,1,0.01")]
	public float FootstepInterval { get; private set; } = 0.38f;

	/// <summary>Speed (m/s) treated as normal running cadence.</summary>
	[Export(PropertyHint.Range, "1,15,0.5")]
	public float FootstepReferenceSpeed { get; private set; } = 6f;

	private readonly List<AudioStreamPlayer3D> _players = new();
	private readonly RandomNumberGenerator _random = new();
	private double _stepClock;

	public override void _Ready()
	{
		_random.Randomize();
		ensurePool();
	}

	public void PlayShot()
	{
		play(Shot);
		scheduleBolt();
	}

	public void PlayBolt() => play(Bolt);

	public void PlayFootstep() => play(Footstep);

	/// <summary>
	/// Drives footstep cadence: call every frame with the player's grounded state
	/// and horizontal speed. Steps play faster when moving faster; stopping or
	/// leaving the ground re-primes so the first step lands quickly on resume.
	/// </summary>
	public void TickFootsteps(double delta, bool grounded, float speed)
	{
		if (!grounded || speed < 0.8f)
		{
			_stepClock = FootstepInterval * 0.35;
			return;
		}

		float cadence = Mathf.Clamp(speed / FootstepReferenceSpeed, 0.6f, 1.8f);
		_stepClock -= delta * cadence;

		if (_stepClock <= 0)
		{
			PlayFootstep();
			_stepClock += FootstepInterval;
		}
	}

	public void PlayReload() => play(Reload);

	public void PlayLanding() => play(Landing);

	public void PlayUtility() => play(Utility);

	public void PlayHit() => play(Hit);

	public void PlayDeath() => play(Death);

	/// <summary>
	/// Bolt-action rechamber follows each shot after a short delay. No-op when the
	/// Bolt category has no sounds (e.g. a future automatic weapon).
	/// </summary>
	private void scheduleBolt()
	{
		if (Bolt?.Streams is null || Bolt.Streams.Count == 0 || !IsInsideTree())
			return;

		GetTree().CreateTimer(BoltDelay).Timeout += () =>
		{
			if (IsInstanceValid(this) && IsInsideTree())
				PlayBolt();
		};
	}

	private void play(AudioCategory category)
	{
		if (category?.Streams is null || category.Streams.Count == 0)
			return;

		AudioStream stream = category.Streams[_random.RandiRange(0, category.Streams.Count - 1)];
		if (stream is null)
			return;

		AudioStreamPlayer3D player = getAvailablePlayer();
		player.Stream = stream;
		player.VolumeDb = VolumeDb + category.VolumeDb;
		player.PitchScale = 1f + _random.RandfRange(-category.PitchVariation, category.PitchVariation);
		player.MaxDistance = category.MaxDistance;
		player.UnitSize = category.UnitSize;
		player.AttenuationModel = category.Attenuation;
		player.Play();
	}

	private AudioStreamPlayer3D getAvailablePlayer()
	{
		ensurePool();

		foreach (AudioStreamPlayer3D player in _players)
		{
			if (!player.Playing)
				return player;
		}

		return createPlayer();
	}

	private void ensurePool()
	{
		while (_players.Count < PoolSize)
			createPlayer();
	}

	private AudioStreamPlayer3D createPlayer()
	{
		var player = new AudioStreamPlayer3D
		{
			Name = $"AudioEmitter{_players.Count}",
		};

		AddChild(player);
		_players.Add(player);
		return player;
	}
}
