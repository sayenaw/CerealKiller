using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Match;
using Gameplay.Multiplayer;
using Gameplay.Teams;

namespace Gameplay.Items
{
	public partial class Artifact : RigidBody3D
	{
		public static Artifact ActiveInstance { get; private set; }

		[Export] public float ThrowerPickupGraceTime = 0.4f;
		[Export] public Vector3 NetPosition { get; set; } = Vector3.Zero;
		[Export] public Vector3 NetRotation { get; set; } = Vector3.Zero;

		public bool IsCarried { get; private set; }
		public bool IsInTransit { get; private set; }
		public PlayerCharacter Carrier { get; private set; }

		private CollisionShape3D _collisionShape;
		private Area3D _pickupArea;
		private Node3D _boxVisual;
		private MultiplayerSynchronizer _synchronizer;
		private PlayerCharacter _lastThrower;
		private int _pendingCarrierPeerId = 0;
		private float _throwerGraceTimer;
		private bool _isAirborneThrow = false;
		private float _prevSpeed = 0f;
		private float _impactSoundCooldown = 0f;
		private AudioStreamPlayer3D _impactAudio;
		private readonly List<AudioStream> _impactClips = new();
		private readonly Random _rng = new();

		public override void _Ready()
		{
			if (ActiveInstance != null && IsInstanceValid(ActiveInstance) && ActiveInstance != this)
			{
				GD.PushWarning("[Artifact] Duplicate CerealArtifact detected and removed — only one box is allowed.");
				QueueFree();
				return;
			}

			ActiveInstance = this;
			AddToGroup("Cereal");
			SetMultiplayerAuthority(1);

			FreezeMode = FreezeModeEnum.Kinematic;
			ProcessPriority = 1000;
			ProcessPhysicsPriority = 1000;
			PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

			ContactMonitor = true;
			MaxContactsReported = 4;
			BodyEntered += OnRigidBodyContact;

			_collisionShape = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
			_pickupArea = GetNodeOrNull<Area3D>("PickupArea");
			_boxVisual = GetNodeOrNull<Node3D>("BoxVisual");
			_synchronizer = GetNodeOrNull<MultiplayerSynchronizer>("MultiplayerSynchronizer");

			if (_pickupArea != null)
			{
				_pickupArea.BodyEntered += OnPickupBodyEntered;
			}

			NetPosition = GlobalPosition;
			NetRotation = GlobalRotation;

			if (!Multiplayer.IsServer())
			{
				Freeze = true;
				_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
				_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
			}

			SetupImpactAudio();
			RefreshVisualAndSyncState();
		}

		private void SetupImpactAudio()
		{
			_impactAudio = new AudioStreamPlayer3D
			{
				Name = "ImpactAudio3D",
				Bus = "SFX",
				AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
				MaxDistance = 12f,
				UnitSize = 2.0f,
				VolumeDb = -12f
			};
			AddChild(_impactAudio);

			for (int i = 1; i <= 2; i++)
			{
				foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
				{
					string path = $"res://Assets/Audio/SFX/cereal_hit_0{i}{ext}";
					if (ResourceLoader.Exists(path))
					{
						_impactClips.Add(ResourceLoader.Load<AudioStream>(path));
						break;
					}
				}
			}
		}

		private void RefreshVisualAndSyncState()
		{
			if (IsCarried)
			{
				Visible = true;
				if (_boxVisual != null) _boxVisual.Visible = false;
				if (_synchronizer != null) _synchronizer.ProcessMode = ProcessModeEnum.Disabled;
			}
			else
			{
				Visible = !IsInTransit;
				if (_boxVisual != null) _boxVisual.Visible = !IsInTransit;
				if (_synchronizer != null) _synchronizer.ProcessMode = ProcessModeEnum.Inherit;
			}
		}

		private void SyncToCarrierHoldPoint()
		{
			if (IsCarried && Carrier != null && IsInstanceValid(Carrier))
			{
				Node3D holdTarget = Carrier.HoldPoint ?? (Node3D)Carrier;
				GlobalTransform = holdTarget.GlobalTransform;
			}
		}

		public override void _ExitTree()
		{
			if (ActiveInstance == this)
			{
				ActiveInstance = null;
			}
		}

		private bool IsOnlineServer =>
			NetworkManager.Instance != null && NetworkManager.Instance.IsOnline && Multiplayer.IsServer();

		private void BroadcastArtifactState()
		{
			if (!IsOnlineServer) return;
			int carrierId = (Carrier != null && IsInstanceValid(Carrier) && int.TryParse(Carrier.Name, out int pid)) ? pid : 0;
			Rpc(nameof(RpcSyncArtifactState), carrierId, IsInTransit, GlobalPosition);
		}

		public void SendStateToPeer(long peerId)
		{
			if (!Multiplayer.IsServer()) return;
			int carrierId = (Carrier != null && IsInstanceValid(Carrier) && int.TryParse(Carrier.Name, out int pid)) ? pid : 0;
			RpcId(peerId, nameof(RpcSyncArtifactState), carrierId, IsInTransit, GlobalPosition);
		}

		[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
		public void RpcSyncArtifactState(int carrierPeerId, bool inTransit, Vector3 worldPos)
		{
			if (Multiplayer.IsServer()) return;

			IsInTransit = inTransit;
			Freeze = true;
			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);

			if (carrierPeerId > 0)
			{
				if (!TryAttachRemoteCarrier(carrierPeerId))
				{
					_pendingCarrierPeerId = carrierPeerId;
				}
			}
			else
			{
				_pendingCarrierPeerId = 0;
				Carrier?.SetCarriedArtifact(null);
				Carrier = null;
				IsCarried = false;
				GlobalPosition = worldPos;
				NetPosition = worldPos;
			}
			RefreshVisualAndSyncState();
		}

		private bool TryAttachRemoteCarrier(int carrierPeerId)
		{
			var playersNode = MatchManager.Instance?.PlayersContainer ?? GetTree().CurrentScene?.GetNodeOrNull<Node3D>("Players");
			var player = playersNode?.GetNodeOrNull<PlayerCharacter>(carrierPeerId.ToString());
			if (player == null || !IsInstanceValid(player)) return false;

			if (Carrier != null && Carrier != player) Carrier.SetCarriedArtifact(null);
			Carrier = player;
			IsCarried = true;
			_pendingCarrierPeerId = 0;
			player.SetCarriedArtifact(this);
			Freeze = true;
			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
			RefreshVisualAndSyncState();
			SyncToCarrierHoldPoint();
			return true;
		}

		public override void _PhysicsProcess(double delta)
		{
			float dt = (float)delta;
			if (_impactSoundCooldown > 0f) _impactSoundCooldown = Mathf.Max(0f, _impactSoundCooldown - dt);

			if (!IsCarried && !IsInTransit && !Freeze)
			{
				_prevSpeed = LinearVelocity.Length();
			}
			else
			{
				_prevSpeed = 0f;
			}

			if (Multiplayer.IsServer())
			{
				if (_throwerGraceTimer > 0f)
				{
					_throwerGraceTimer -= dt;
				}

				if (!IsCarried && !IsInTransit && _pickupArea != null && _pickupArea.Monitoring)
				{
					var bodies = _pickupArea.GetOverlappingBodies();
					for (int i = 0; i < bodies.Count; i++)
					{
						TryAutoPickup(bodies[i]);
						if (IsCarried) break;
					}
				}

				NetPosition = GlobalPosition;
				NetRotation = GlobalRotation;
			}

			SyncToCarrierHoldPoint();
		}

		public override void _Process(double delta)
		{
			if (!Multiplayer.IsServer())
			{
				if (_pendingCarrierPeerId > 0)
				{
					TryAttachRemoteCarrier(_pendingCarrierPeerId);
				}
				if (!IsCarried && !IsInTransit)
				{
					float dt = (float)delta;
					if (GlobalPosition.DistanceTo(NetPosition) > 4.0f)
					{
						GlobalPosition = NetPosition;
						GlobalBasis = Basis.FromEuler(NetRotation);
					}
					else
					{
						float t = 1f - Mathf.Exp(-18f * dt);
						GlobalPosition = GlobalPosition.Lerp(NetPosition, t);
						GlobalBasis = GlobalBasis.Orthonormalized().Slerp(Basis.FromEuler(NetRotation).Orthonormalized(), t);
					}
				}
			}

			SyncToCarrierHoldPoint();
		}

		private void OnRigidBodyContact(Node body)
		{
			if (_isAirborneThrow && body is not PlayerCharacter)
			{
				_isAirborneThrow = false;
			}

			if (!IsCarried && !IsInTransit && body is not PlayerCharacter && _prevSpeed > 0.85f && _impactSoundCooldown <= 0f)
			{
				_impactSoundCooldown = 0.14f;
				float speed = _prevSpeed;
				if (IsOnlineServer) Rpc(nameof(RpcPlayImpactSfx), speed);
				else PlayImpactSfxLocal(speed);
			}
		}

		[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
		public void RpcPlayImpactSfx(float impactSpeed)
		{
			PlayImpactSfxLocal(impactSpeed);
		}

		private void PlayImpactSfxLocal(float impactSpeed)
		{
			if (_impactAudio == null || _impactClips.Count == 0
				|| string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;

			float t = Mathf.Clamp((impactSpeed - 0.85f) / 10f, 0f, 1f);
			_impactAudio.Stream = _impactClips[_rng.Next(_impactClips.Count)];
			_impactAudio.VolumeDb = Mathf.Lerp(-16f, -5f, t);
			_impactAudio.PitchScale = 1.02f + (float)_rng.NextDouble() * 0.16f;
			_impactAudio.Play();
		}

		private void OnPickupBodyEntered(Node3D body)
		{
			TryAutoPickup(body);
		}

		private void TryAutoPickup(Node3D body)
		{
			if (!Multiplayer.IsServer()) return;
			if (IsCarried || IsInTransit || MatchManager.IsRoundOver || MatchManager.IsInputFrozen) return;
			if (body is not PlayerCharacter player || player.IsDead) return;
			if (player.HasArtifact || player.IsStunned) return;
			if (player == _lastThrower && _throwerGraceTimer > 0f) return;

			if (player.Team == TeamRole.Kid)
			{
				PickUp(player);
			}
			else if (player.Team == TeamRole.Guard)
			{
				if (_isAirborneThrow && player != _lastThrower)
				{
					_isAirborneThrow = false;
					Freeze = true;
					LinearVelocity = Vector3.Zero;
					AngularVelocity = Vector3.Zero;
					BroadcastArtifactState();
					MatchManager.Instance?.OnGuardInterceptedArtifact(player);
				}
				else
				{
					PickUp(player);
				}
			}
		}

		public void PickUp(PlayerCharacter player)
		{
			if (player == null || !IsInstanceValid(player)) return;

			Carrier = player;
			IsCarried = true;
			IsInTransit = false;
			_isAirborneThrow = false;
			_lastThrower = null;
			_throwerGraceTimer = 0f;

			Freeze = true;
			LinearVelocity = Vector3.Zero;
			AngularVelocity = Vector3.Zero;

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);

			player.SetCarriedArtifact(this);
			RefreshVisualAndSyncState();
			SyncToCarrierHoldPoint();
			MatchManager.Instance?.OnArtifactCarrierChanged(player);
			BroadcastArtifactState();
		}

		public void Throw(Vector3 spawnPos, Vector3 launchVelocity, PlayerCharacter thrower)
		{
			Carrier?.SetCarriedArtifact(null);
			Carrier = null;
			IsCarried = false;
			IsInTransit = false;
			_isAirborneThrow = true;

			_lastThrower = thrower;
			_throwerGraceTimer = ThrowerPickupGraceTime;

			GlobalPosition = spawnPos;
			Freeze = false;
			LinearVelocity = launchVelocity;
			AngularVelocity = new Vector3(
				(float)GD.RandRange(-4.0, 4.0),
				(float)GD.RandRange(-2.0, 2.0),
				(float)GD.RandRange(-4.0, 4.0)
			);

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
			RefreshVisualAndSyncState();
			MatchManager.Instance?.OnArtifactCarrierChanged(null);
			BroadcastArtifactState();
		}

		public void Drop(Vector3 dropPos, PlayerCharacter dropper)
		{
			Carrier?.SetCarriedArtifact(null);
			Carrier = null;
			IsCarried = false;
			IsInTransit = false;
			_isAirborneThrow = false;

			_lastThrower = dropper;
			_throwerGraceTimer = 0.6f;

			GlobalPosition = dropPos;
			Freeze = false;
			LinearVelocity = Vector3.Up * 1.5f;
			AngularVelocity = new Vector3(
				(float)GD.RandRange(-2.0, 2.0),
				(float)GD.RandRange(-1.0, 1.0),
				(float)GD.RandRange(-2.0, 2.0)
			);

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
			RefreshVisualAndSyncState();
			MatchManager.Instance?.OnArtifactCarrierChanged(null);
			BroadcastArtifactState();
		}

		public void EnterTransit(Vector3 holdingPos)
		{
			Carrier?.SetCarriedArtifact(null);
			Carrier = null;
			IsCarried = false;
			IsInTransit = true;
			_isAirborneThrow = false;

			Freeze = true;
			LinearVelocity = Vector3.Zero;
			AngularVelocity = Vector3.Zero;
			GlobalPosition = holdingPos;

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, false);
			RefreshVisualAndSyncState();
			MatchManager.Instance?.OnArtifactCarrierChanged(null);
			BroadcastArtifactState();
		}

		public void ExitTransit(Vector3 exitPos, Vector3 launchVelocity)
		{
			IsInTransit = false;
			_isAirborneThrow = true;
			GlobalPosition = exitPos;
			Freeze = false;
			LinearVelocity = launchVelocity;
			AngularVelocity = Vector3.Zero;

			_lastThrower = null;
			_throwerGraceTimer = 0f;

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
			RefreshVisualAndSyncState();
			BroadcastArtifactState();
		}

		public void ResetToSpawn(Vector3 spawnPos)
		{
			Carrier?.SetCarriedArtifact(null);
			Carrier = null;
			IsCarried = false;
			IsInTransit = false;
			_isAirborneThrow = false;
			_lastThrower = null;
			_throwerGraceTimer = 0f;

			GlobalPosition = spawnPos;
			Rotation = Vector3.Zero;
			Freeze = false;
			LinearVelocity = Vector3.Zero;
			AngularVelocity = Vector3.Zero;

			_collisionShape?.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
			_pickupArea?.SetDeferred(Area3D.PropertyName.Monitoring, true);
			RefreshVisualAndSyncState();
			MatchManager.Instance?.OnArtifactCarrierChanged(null);
			BroadcastArtifactState();
		}
	}
}
