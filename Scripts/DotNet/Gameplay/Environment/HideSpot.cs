using Godot;
using System;
using System.Collections.Generic;
using Gameplay.Characters;
using Gameplay.Combat;
using Gameplay.Multiplayer;
using Gameplay.Teams;
using Gameplay.Testing;

namespace Gameplay.Environment
{
    public partial class HideSpot : Area3D
    {
        [Export] public bool ShowSmoke = true;

        private Label3D _label;
        private AudioStreamPlayer3D _smokeAudio;
        private readonly HashSet<Node3D> _hiddenEntities = new();
        private bool _localPlayerHidden = false;
        private bool _localGuardInside = false;
        private float _flushFeedbackTimer = 0f;

        public override void _Ready()
        {
            BodyEntered += OnBodyEntered;
            BodyExited += OnBodyExited;

            _label = GetNodeOrNull<Label3D>("Label3D");
            if (ShowSmoke)
            {
                SetupSmokeAudio();
            }
            else
            {
                ApplyNoSmokeVisuals();
            }
            UpdateVisuals();
        }

        private void ApplyNoSmokeVisuals()
        {
            string[] hideNodes = { "GroundSmoke", "FloorVent", "RimNorth", "RimSouth", "RimWest", "RimEast", "VentGlow" };
            for (int i = 0; i < hideNodes.Length; i++)
            {
                var n = GetNodeOrNull<Node3D>(hideNodes[i]);
                if (n != null)
                {
                    if (n is CpuParticles3D p) p.Emitting = false;
                    n.Visible = false;
                }
            }
            if (_label != null) _label.Position = new Vector3(0f, 2.2f, 0f);
        }

        private void SetupSmokeAudio()
        {
            if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase)) return;

            AudioStream stream = LoadAudio("res://Assets/Audio/SFX/smoke_hiss_loop");
            if (stream == null) return;

            if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            else if (stream is AudioStreamWav wav) wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            else if (stream is AudioStreamMP3 mp3) mp3.Loop = true;

            _smokeAudio = new AudioStreamPlayer3D
            {
                Name = "SmokeHissAudio",
                Stream = stream,
                Bus = "SFX",
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                MaxDistance = 8.5f,
                UnitSize = 1.6f,
                VolumeDb = -16f,
                Position = new Vector3(0f, 0.5f, 0f)
            };
            AddChild(_smokeAudio);
            _smokeAudio.Play();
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

        public override void _Process(double delta)
        {
            _hiddenEntities.RemoveWhere(entity => !IsInstanceValid(entity));

            if (_flushFeedbackTimer > 0f)
            {
                _flushFeedbackTimer -= (float)delta;
                if (_flushFeedbackTimer <= 0f)
                {
                    UpdateVisuals();
                }
            }
        }

        private void OnBodyEntered(Node3D body)
        {
            if (body is PlayerCharacter player)
            {
                if (player.Team == TeamRole.Kid)
                {
                    if (Multiplayer.IsServer())
                    {
                        _hiddenEntities.Add(player);
                        player.BroadcastHidden(true);
                    }
                    if (player.IsMultiplayerAuthority()) _localPlayerHidden = true;
                }
                else if (player.IsMultiplayerAuthority())
                {
                    _localGuardInside = true;
                }
                UpdateVisuals();
            }
            else if (body is DummyPlayer dummy && dummy.Team == TeamRole.Kid)
            {
                _hiddenEntities.Add(dummy);
                dummy.SetHidden(true);
                UpdateVisuals();
            }
        }

        private void OnBodyExited(Node3D body)
        {
            if (body is PlayerCharacter player)
            {
                if (Multiplayer.IsServer())
                {
                    _hiddenEntities.Remove(player);
                    player.BroadcastHidden(false);
                }
                if (player.IsMultiplayerAuthority())
                {
                    _localPlayerHidden = false;
                    _localGuardInside = false;
                }
                UpdateVisuals();
            }
            else if (body is DummyPlayer dummy)
            {
                _hiddenEntities.Remove(dummy);
                dummy.SetHidden(false);
                UpdateVisuals();
            }
        }

        public bool HitHiddenPlayers(Node3D attacker, float damage, HashSet<Node3D> alreadyProcessed = null)
        {
            if (!Multiplayer.IsServer()) return false;

            bool flushedAny = false;
            ITeamMember attackerTeam = attacker as ITeamMember;

            List<Node3D> snapshot = new(_hiddenEntities);
            for (int i = 0; i < snapshot.Count; i++)
            {
                Node3D entity = snapshot[i];
                if (!IsInstanceValid(entity) || entity == attacker) continue;

                if (attackerTeam != null && entity is ITeamMember targetTeam && attackerTeam.Team == targetTeam.Team)
                {
                    continue;
                }

                if (alreadyProcessed != null && !alreadyProcessed.Add(entity)) continue;

                var health = entity.GetNodeOrNull<HealthSystem>("HealthSystem");
                if (health != null && !health.IsDead)
                {
                    health.TakeDamage(damage);
                    flushedAny = true;
                }

                if (entity is DummyPlayer dummy)
                {
                    dummy.RevealBriefly(1.2f);
                }
            }

            if (flushedAny)
            {
                if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnline)
                {
                    Rpc(nameof(RpcShowFlushedFeedback));
                }
                else
                {
                    RpcShowFlushedFeedback();
                }
            }

            return flushedAny;
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
        public void RpcShowFlushedFeedback()
        {
            GD.Print("[HideSpot] Hidden Kid flushed out by melee attack!");
            if (_label != null)
            {
                _label.Text = "[ FLUSHED OUT! ]";
                _label.Modulate = new Color(1f, 0.25f, 0.2f);
            }
            _flushFeedbackTimer = 1.5f;
        }

        private void UpdateVisuals()
        {
            if (_label == null || _flushFeedbackTimer > 0f) return;

            if (_localPlayerHidden)
            {
                _label.Text = "[ Hiding Inside ]\nGuards must melee to check";
                _label.Modulate = new Color(0.2f, 1f, 0.4f);
            }
            else if (_localGuardInside)
            {
                _label.Text = "[ Hide Spot ]\nGuards cannot hide — Melee smoke to check!";
                _label.Modulate = new Color(0.45f, 0.78f, 1f);
            }
            else
            {
                _label.Text = ShowSmoke
                    ? "[ Hide Spot ]\nKids hide in smoke\n(Guards: melee to check)"
                    : "[ Shadow Hide Spot ]\nKids hide here (no smoke)\n(Guards: melee to check)";
                _label.Modulate = new Color(0.8f, 0.85f, 0.9f);
            }
        }
    }
}
