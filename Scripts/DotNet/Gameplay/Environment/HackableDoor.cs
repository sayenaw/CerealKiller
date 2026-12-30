using Godot;
using System;
using Gameplay.Multiplayer;

namespace Gameplay.Environment
{
    public partial class HackableDoor : Node3D
    {
        public enum DoorState { Ready, CycleActive, Cooldown }

        [Export] public float ActiveWindowDuration = 15.0f;
        [Export] public float WarningThreshold = 5.0f;
        [Export] public float RecloseCooldown = 10.0f;
        [Export] public float MoveDistance = 3.0f;
        [Export] public float DoorSpeed = 4.0f;

        public DoorState CurrentState { get; private set; } = DoorState.Ready;
        public bool IsClosed { get; private set; } = false;
        public float RemainingCycleTime => Mathf.Max(_cycleTimer, 0f);
        public float RemainingCooldownTime => Mathf.Max(_cooldownTimer, 0f);

        private Node3D _doorMesh;
        private Label3D _statusLabel;
        private MeshInstance3D _statusLightMesh;
        private StandardMaterial3D _lightMat;
        private OmniLight3D _omniLight;
        private AudioStreamPlayer3D _doorAudio;
        private AudioStream _doorOpenClip;
        private AudioStream _doorCloseClip;
        private bool _wasClosedAudio = false;

        private Vector3 _closedPos;
        private Vector3 _openPos;

        private float _cycleTimer = 0f;
        private float _cooldownTimer = 0f;

        public override void _Ready()
        {
            AddToGroup("HackableDoors");
            _doorMesh = GetNodeOrNull<Node3D>("DoorMesh");
            _statusLabel = GetNodeOrNull<Label3D>("Label3D");
            _statusLightMesh = GetNodeOrNull<MeshInstance3D>("StatusLightMesh");
            _omniLight = GetNodeOrNull<OmniLight3D>("StatusOmniLight");

            if (_statusLightMesh != null)
            {
                var baseMat = _statusLightMesh.MaterialOverride as StandardMaterial3D ?? new StandardMaterial3D();
                _lightMat = (StandardMaterial3D)baseMat.Duplicate();
                _lightMat.EmissionEnabled = true;
                _statusLightMesh.MaterialOverride = _lightMat;
            }

            if (_doorMesh != null)
            {
                var dupGraffiti = _doorMesh.GetNodeOrNull<Node3D>("ShutterVisual/rollershutter_door_graffiti");
                if (dupGraffiti != null) dupGraffiti.Visible = false;

                _closedPos = _doorMesh.Position;
                _openPos = _closedPos + new Vector3(0, MoveDistance, 0);
                _doorMesh.Position = _openPos;
            }

            SetupDoorAudio();
            UpdateIndicators();
        }

        private void SetupDoorAudio()
        {
            _doorOpenClip = LoadAudio("res://Assets/Audio/SFX/door_open");
            _doorCloseClip = LoadAudio("res://Assets/Audio/SFX/door_close");
            _doorAudio = new AudioStreamPlayer3D
            {
                Name = "DoorAudio3D",
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 22f,
                UnitSize = 4.0f,
                VolumeDb = -4f,
                Position = new Vector3(0f, 1.5f, 0f)
            };
            AddChild(_doorAudio);
        }

        private static AudioStream LoadAudio(string basePath)
        {
            foreach (string ext in new[] { ".ogg", ".wav", ".mp3" })
            {
                string path = basePath + ext;
                if (ResourceLoader.Exists(path)) return ResourceLoader.Load<AudioStream>(path);
            }
            return null;
        }

        private void PlayDoorTransitionIfChanged()
        {
            if (IsClosed == _wasClosedAudio) return;
            _wasClosedAudio = IsClosed;

            if (_doorAudio == null || string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;
            AudioStream clip = IsClosed ? _doorCloseClip : _doorOpenClip;
            if (clip == null) return;
            _doorAudio.Stream = clip;
            _doorAudio.PitchScale = IsClosed ? 0.96f : 1.02f;
            _doorAudio.Play();
        }

        private bool IsOnline => NetworkManager.Instance != null && NetworkManager.Instance.IsOnline;

        private void BroadcastState()
        {
            if (IsOnline && Multiplayer.IsServer())
            {
                Rpc(nameof(RpcSyncDoorState), (int)CurrentState, IsClosed, _cycleTimer, _cooldownTimer);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        public void RpcSyncDoorState(int stateInt, bool isClosed, float cycleTimer, float cooldownTimer)
        {
            CurrentState = (DoorState)stateInt;
            IsClosed = isClosed;
            _cycleTimer = cycleTimer;
            _cooldownTimer = cooldownTimer;
            PlayDoorTransitionIfChanged();
            UpdateIndicators();
        }

        public void RequestToggle()
        {
            if (IsOnline && !Multiplayer.IsServer())
            {
                RpcId(1, nameof(RpcRequestToggle));
            }
            else
            {
                ToggleDoor();
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        public void RpcRequestToggle()
        {
            if (!Multiplayer.IsServer()) return;
            ToggleDoor();
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;

            if (CurrentState == DoorState.CycleActive)
            {
                _cycleTimer -= dt;
                if (_cycleTimer <= 0f)
                {
                    _cycleTimer = 0f;
                    IsClosed = false;
                    CurrentState = DoorState.Cooldown;
                    _cooldownTimer = RecloseCooldown;
                    PlayDoorTransitionIfChanged();
                    if (Multiplayer.IsServer())
                    {
                        GD.Print("[HackableDoor] Countdown expired — door opened and entered cooldown.");
                        BroadcastState();
                    }
                }
            }
            else if (CurrentState == DoorState.Cooldown)
            {
                _cooldownTimer -= dt;
                if (_cooldownTimer <= 0f)
                {
                    _cooldownTimer = 0f;
                    CurrentState = DoorState.Ready;
                    if (Multiplayer.IsServer())
                    {
                        GD.Print("[HackableDoor] Cooldown finished — door ready.");
                        BroadcastState();
                    }
                }
            }

            if (_doorMesh != null)
            {
                Vector3 targetPos = IsClosed ? _closedPos : _openPos;
                _doorMesh.Position = _doorMesh.Position.Lerp(targetPos, DoorSpeed * dt);
            }

            UpdateIndicators();
        }

        public bool ToggleDoor()
        {
            if (!Multiplayer.IsServer()) return false;
            if (CurrentState == DoorState.Cooldown) return false;

            if (CurrentState == DoorState.Ready)
            {
                CurrentState = DoorState.CycleActive;
                _cycleTimer = ActiveWindowDuration;
                IsClosed = true;
                PlayDoorTransitionIfChanged();
                GD.Print("[HackableDoor] Door closed — countdown started!");
                BroadcastState();
                return true;
            }

            IsClosed = !IsClosed;
            PlayDoorTransitionIfChanged();
            GD.Print($"[HackableDoor] Door toggled to {(IsClosed ? "CLOSED" : "OPEN")} (Timer keeps running: {_cycleTimer:F1}s).");
            BroadcastState();
            return true;
        }

        public bool TriggerClose()
        {
            if (!Multiplayer.IsServer()) return false;
            if (CurrentState == DoorState.Cooldown) return false;

            if (CurrentState == DoorState.Ready)
            {
                CurrentState = DoorState.CycleActive;
                _cycleTimer = ActiveWindowDuration;
            }

            IsClosed = true;
            PlayDoorTransitionIfChanged();
            BroadcastState();
            return true;
        }

        public bool TriggerOpen()
        {
            if (!Multiplayer.IsServer()) return false;
            IsClosed = false;
            PlayDoorTransitionIfChanged();
            BroadcastState();
            return true;
        }

        public void ResetDoor()
        {
            CurrentState = DoorState.Ready;
            IsClosed = false;
            _wasClosedAudio = false;
            _cycleTimer = 0f;
            _cooldownTimer = 0f;
            if (_doorMesh != null) _doorMesh.Position = _openPos;
            UpdateIndicators();
            BroadcastState();
        }

        public string GetStatusSummary()
        {
            return CurrentState switch
            {
                DoorState.Ready => "OPEN (READY)",
                DoorState.CycleActive when IsClosed && _cycleTimer <= WarningThreshold => $"CLOSING -> OPEN IN {Mathf.CeilToInt(_cycleTimer)}s",
                DoorState.CycleActive when IsClosed => $"CLOSED ({Mathf.CeilToInt(_cycleTimer)}s)",
                DoorState.CycleActive => $"OPEN (TIMER: {Mathf.CeilToInt(_cycleTimer)}s)",
                DoorState.Cooldown => $"COOLDOWN ({Mathf.CeilToInt(_cooldownTimer)}s)",
                _ => "UNKNOWN"
            };
        }

        private void UpdateIndicators()
        {
            Color color;
            float energy = 1.0f;
            string labelText;

            switch (CurrentState)
            {
                case DoorState.Ready:
                    color = new Color(0.15f, 0.95f, 0.3f);
                    labelText = "[ OPEN - READY ]";
                    break;

                case DoorState.CycleActive when IsClosed && _cycleTimer <= WarningThreshold:
                    color = new Color(1.0f, 0.85f, 0.08f);
                    float pulse = 0.7f + 0.3f * Mathf.Sin(Time.GetTicksMsec() * 0.012f);
                    energy = 1.35f * pulse;
                    labelText = $"[ OPENING SOON: {Mathf.CeilToInt(_cycleTimer)}s ]";
                    break;

                case DoorState.CycleActive when IsClosed:
                    color = new Color(1.0f, 0.12f, 0.1f);
                    labelText = $"[ CLOSED: {Mathf.CeilToInt(_cycleTimer)}s ]";
                    break;

                case DoorState.CycleActive:
                    color = new Color(0.85f, 0.95f, 0.25f);
                    labelText = $"[ OPEN (Timer: {Mathf.CeilToInt(_cycleTimer)}s) ]";
                    break;

                case DoorState.Cooldown:
                default:
                    color = new Color(0.35f, 0.5f, 0.7f);
                    energy = 0.65f;
                    labelText = $"[ OPEN - COOLDOWN: {Mathf.CeilToInt(_cooldownTimer)}s ]";
                    break;
            }

            if (_statusLabel != null)
            {
                _statusLabel.Text = labelText;
                _statusLabel.Modulate = color;
            }

            if (_lightMat != null)
            {
                _lightMat.AlbedoColor = color;
                _lightMat.Emission = color;
                _lightMat.EmissionEnergyMultiplier = energy;
            }

            if (_omniLight != null)
            {
                _omniLight.LightColor = color;
                _omniLight.LightEnergy = energy * 0.22f;
            }
        }
    }
}
