using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gameplay.Audio;
using Gameplay.Characters;
using Gameplay.Combat;
using Gameplay.Environment;
using Gameplay.Items;
using Gameplay.Match;
using Gameplay.Multiplayer;
using Gameplay.Settings;
using Gameplay.Teams;
using Gameplay.UI;

namespace Gameplay.Testing
{
    public partial class MechanicsAutoTest : Node
    {
        public string Mode = "solo";

        private int _passed = 0;
        private int _failed = 0;
        private bool _started = false;

        public override void _Ready()
        {
            if (!_started)
            {
                _started = true;
                CallDeferred(nameof(StartAsync));
            }
        }

        private void StartAsync()
        {
            _ = RunAsync();
        }

        private async Task RunAsync()
        {
            try
            {
                if (Mode == "solo") await RunSoloTests();
                else if (Mode == "lobby-host") await RunLobbyHostTests();
                else if (Mode == "lobby-client") await RunLobbyClientTests();
                else Fail($"Unknown autotest mode: {Mode}");
            }
            catch (Exception ex)
            {
                Fail($"Unhandled exception: {ex}");
            }

            string tag = Mode.ToUpperInvariant().Replace('-', '_');
            if (_failed == 0)
            {
                GD.Print($"AUTOTEST_{tag}: ALL_PASSED ({_passed} assertions)");
                GetTree().Quit(0);
            }
            else
            {
                GD.PrintErr($"AUTOTEST_{tag}: FAILED ({_passed} passed, {_failed} failed)");
                GetTree().Quit(1);
            }
        }

        private void AssertTrue(bool condition, string label)
        {
            if (condition)
            {
                _passed++;
                GD.Print($"  [PASS] {label}");
            }
            else
            {
                _failed++;
                GD.PrintErr($"  [FAIL] {label}");
            }
        }

        private void Fail(string label)
        {
            _failed++;
            GD.PrintErr($"  [FAIL] {label}");
        }

        private async Task WaitFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        private async Task WaitPhysicsFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
        }

        private async Task RunSoloTests()
        {
            GD.Print("=== STARTING FINAL BUILD SOLO AUTOTEST (MainFactoryLevel) ===");
            await WaitFrames(5);
            await WaitPhysicsFrames(5);

            var level = GetParent();
            var match = MatchManager.Instance;
            var playersNode = level.GetNodeOrNull<Node3D>("Players");
            var player = playersNode?.GetNodeOrNull<PlayerCharacter>("1");
            var artifact = Artifact.ActiveInstance;
            var gameplay = level.GetNodeOrNull<Node3D>("Gameplay");
            var door = gameplay?.GetNodeOrNull<HackableDoor>("HackableDoor1");
            var hideSpot = gameplay?.GetNodeOrNull<HideSpot>("HideSpot1");
            var transporterA = gameplay?.GetNodeOrNull<Transporter>("TransporterA");
            var transporterB = gameplay?.GetNodeOrNull<Transporter>("TransporterB");
            var exitZone = gameplay?.GetNodeOrNull<ExitZone>("ExitZone");
            var secTerm = gameplay?.GetNodeOrNull<SecurityTerminal>("SecurityTerminal1");
            var secCam = gameplay?.GetNodeOrNull<SecurityCamera>("SecurityCamera1");
            var artifactSpawn = level.GetNodeOrNull<Marker3D>("Spawns/ArtifactSpawn");
            var spot = level.GetNodeOrNull<SpotLight3D>("Lights/NightAccentLights/CerealSpawnSpotlight");
            var beam = level.GetNodeOrNull<MeshInstance3D>("Lights/NightAccentLights/CerealSpotlightBeam");

            AssertTrue(level.Name == "MainFactoryLevel", $"Loaded MainFactoryLevel (got {level.Name})");
            AssertTrue(match != null && player != null && artifact != null, "MatchManager, local Player & CerealArtifact active");
            AssertTrue(door != null && hideSpot != null && transporterA != null && transporterB != null && exitZone != null && secTerm != null && secCam != null,
                "All core gameplay props present in MainFactoryLevel");

            // 1. Only final maps remain in Scenes/
            AssertTrue(!FileAccess.FileExists("res://Scenes/MechanicsTestArena.tscn")
                && !FileAccess.FileExists("res://Scenes/MainFactoryLevel_Enhanced.tscn")
                && !FileAccess.FileExists("res://Scenes/MainMenu.tscn")
                && !FileAccess.FileExists("res://Scenes/ShowcaseKidsArena.tscn")
                && !FileAccess.FileExists("res://Scenes/ShowcaseGuardsArena.tscn"),
                "Old test/backup maps & legacy MainMenu cleanly removed");

            // 2. Cereal starting spotlight & spawn alignment
            AssertTrue(spot != null && spot.LightEnergy >= 4.0f && spot.ShadowEnabled && beam != null,
                $"Ceiling spotlight & volumetric beam mounted over cereal start (energy={spot?.LightEnergy:F1})");
            float spawnDist = (artifactSpawn != null && artifact != null)
                ? artifactSpawn.GlobalPosition.DistanceTo(artifact.GlobalPosition) : 999f;
            AssertTrue(spawnDist <= 0.1f, $"ArtifactSpawn aligned with CerealArtifact (dist={spawnDist:F3}m)");
            AssertTrue(level.GetNodeOrNull("AssetPalette_CopyFromHere/PaletteLabel") == null,
                "Leftover editor PaletteLabel removed");

            // 3. Cameras, terminals, hide spots & doors count + unique camera names
            int cams = 0, terms = 0, hides = 0, doors = 0;
            var camNames = new HashSet<string>();
            if (gameplay != null)
            {
                foreach (Node ch in gameplay.GetChildren())
                {
                    if (ch is SecurityCamera sc) { cams++; camNames.Add(sc.CameraName); }
                    if (ch is SecurityTerminal) terms++;
                    if (ch is HideSpot) hides++;
                    if (ch is HackableDoor) doors++;
                }
            }
            AssertTrue(cams == 5 && camNames.Count == 5 && terms == 3 && hides == 7 && doors == 2,
                $"MainFactoryLevel entities valid (cams={cams}/unique={camNames.Count}, terms={terms}, hides={hides}, doors={doors})");

            // 4. Audio buses incl. Voice Room/Hall Reverb + Occlusion LPF + MicCapture
            int voiceIdx = AudioServer.GetBusIndex("Voice");
            int occIdx = AudioServer.GetBusIndex("VoiceOccluded");
            int micIdx = AudioServer.GetBusIndex("MicCapture");
            bool busesOk = AudioServer.GetBusIndex("SFX") >= 0
                && AudioServer.GetBusIndex("Ambient") >= 0
                && voiceIdx >= 0 && occIdx >= 0 && micIdx >= 0;
            AssertTrue(busesOk, "All 5 audio buses (SFX, Ambient, Voice, VoiceOccluded, MicCapture) present");

            AudioEffectReverb voiceReverb = null;
            if (voiceIdx >= 0 && AudioServer.GetBusEffectCount(voiceIdx) > 0 && AudioServer.IsBusEffectEnabled(voiceIdx, 0))
            {
                voiceReverb = AudioServer.GetBusEffect(voiceIdx, 0) as AudioEffectReverb;
            }
            AssertTrue(voiceReverb != null && voiceReverb.RoomSize >= 0.4f && voiceReverb.Wet > 0.1f,
                $"Voice bus has enabled room/hall reverb (room={voiceReverb?.RoomSize:F2}, wet={voiceReverb?.Wet:F2})");
            bool occLpf = occIdx >= 0 && AudioServer.GetBusEffectCount(occIdx) > 0
                && AudioServer.GetBusEffect(occIdx, 0) is AudioEffectLowPassFilter;
            AssertTrue(occLpf, "VoiceOccluded bus keeps LowPassFilter for wall muffling");

            AssertTrue(match.GetNodeOrNull<FactoryAmbientAudio>("FactoryAmbientAudio") != null, "FactoryAmbientAudio active");
            AssertTrue(player.GetNodeOrNull<FootstepAudioController>("FootstepAudio") != null, "FootstepAudioController wired");
            AssertTrue(player.GetNodeOrNull<ProximityVoiceChat>("VoiceChat") != null, "ProximityVoiceChat wired");

            // 5. All remaining audio files exist (no broken references after pruning)
            string[] keptAudio = {
                "Assets/Audio/Music/cereal_reveal_dramatic.mp3",
                "Assets/Audio/Ambient/factory_shutdown.wav",
                "Assets/Audio/Ambient/factory_generator_loop.mp3",
                "Assets/Audio/Ambient/factory_machinery_loop.wav",
                "Assets/Audio/Footsteps/walk_01.ogg", "Assets/Audio/Footsteps/walk_02.ogg",
                "Assets/Audio/Footsteps/walk_03.ogg", "Assets/Audio/Footsteps/walk_04.ogg",
                "Assets/Audio/Footsteps/run_01.ogg", "Assets/Audio/Footsteps/run_02.ogg",
                "Assets/Audio/Footsteps/run_03.ogg", "Assets/Audio/Footsteps/run_04.ogg",
                "Assets/Audio/Footsteps/crouch_01.ogg", "Assets/Audio/Footsteps/crouch_02.ogg",
                "Assets/Audio/Footsteps/stair_01.ogg", "Assets/Audio/Footsteps/stair_02.ogg",
                "Assets/Audio/Footsteps/stair_03.ogg", "Assets/Audio/Footsteps/stair_04.ogg",
                "Assets/Audio/Footsteps/jump.ogg", "Assets/Audio/Footsteps/land.ogg",
                "Assets/Audio/SFX/cereal_hit_01.ogg", "Assets/Audio/SFX/cereal_hit_02.ogg",
                "Assets/Audio/SFX/flashlight_toggle.ogg", "Assets/Audio/SFX/door_open.ogg",
                "Assets/Audio/SFX/door_close.ogg", "Assets/Audio/SFX/smoke_hiss_loop.wav",
                "Assets/Audio/SFX/terminal_enter.ogg", "Assets/Audio/SFX/terminal_exit.ogg",
                "Assets/Audio/SFX/combat_light_hit.ogg", "Assets/Audio/SFX/combat_heavy_windup.ogg",
                "Assets/Audio/SFX/combat_heavy_swing.wav", "Assets/Audio/SFX/combat_heavy_hit.ogg",
                "Assets/Audio/SFX/combat_parry_use.ogg", "Assets/Audio/SFX/combat_parry_success.wav"
            };
            bool allAudioOk = true;
            foreach (string fn in keptAudio)
            {
                if (!ResourceLoader.Exists("res://" + fn))
                {
                    GD.PrintErr($"  Missing audio: {fn}");
                    allAudioOk = false;
                }
            }
            AssertTrue(allAudioOk, $"All {keptAudio.Length} final audio assets loadable");

            // 6. Auto-collisions on MainFactoryLevel + 16 stair ramps
            AssertTrue(PropCollisionGenerator.LastStairRampCount >= 16,
                $"Invisible stair ramp colliders active ({PropCollisionGenerator.LastStairRampCount})");

            // 7. MatchHUD top UI has zero progress bars
            var matchHud = match.GetNodeOrNull<CanvasLayer>("MatchHUD");
            AssertTrue(FindAllOfType<ProgressBar>(matchHud).Count == 0, "MatchHUD top UI is stopwatch only (0 bars)");

            // 8. Team stats, dual-cone flashlight, Kid/Guard model variants & SneakIdle
            player.ApplyTeam(TeamRole.Kid);
            var pHealth = player.GetNode<HealthSystem>("HealthSystem");
            var pMelee = player.GetNode<MeleeCombat>("MeleeCombat");
            var pVis = player.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            AssertTrue(Mathf.IsEqualApprox(pHealth.MaxHealth, 80f) && Mathf.IsEqualApprox(player.MaxStamina, 85f)
                && Mathf.IsEqualApprox(pMelee.HeavyDamage, 25f), "Kid stats valid (80 HP / 85 Stam / 25 Heavy)");
            AssertTrue(pVis != null && pVis.HasAnimation("Stunned"), "Kid model includes Stunned animation");

            var flashlight = player.GetNodeOrNull<SpotLight3D>("CameraPivot/GuardFlashlight");
            AssertTrue(flashlight != null && !flashlight.Visible, "Kid flashlight hidden");
            pVis?.UpdateAnimation(0f, isOnFloor: true, isCrouching: true, isSprinting: false, melee: null, isDead: false);
            AssertTrue(pVis != null && pVis.CurrentAnimation == "SneakIdle",
                $"Stationary Kid crouch idle plays SneakIdle (got '{pVis?.CurrentAnimation}')");

            player.ApplyTeam(TeamRole.Guard);
            AssertTrue(Mathf.IsEqualApprox(pHealth.MaxHealth, 140f) && Mathf.IsEqualApprox(player.MaxStamina, 145f)
                && Mathf.IsEqualApprox(pMelee.HeavyDamage, 45f), "Guard stats valid (140 HP / 145 Stam / 45 Heavy)");
            AssertTrue(flashlight != null && flashlight.Visible && flashlight.GetNodeOrNull<SpotLight3D>("GuardFlashlightOuter") != null,
                "Guard dual-cone flashlight active in Phase 1 dark");
            player.RpcSetFlashlight(false);
            AssertTrue(!player.FlashlightOn && !flashlight.Visible, "Guard flashlight toggles OFF");
            player.RpcSetFlashlight(true);
            AssertTrue(player.FlashlightOn && flashlight.Visible, "Guard flashlight toggles ON");
            AssertTrue(pVis != null && pVis.ActiveModelPath.EndsWith("Sibil.glb"), "Guard model switches to Sibil.glb");

            // 9. Single cereal invariant, touch pickup & throw
            player.ApplyTeam(TeamRole.Kid);
            var cerealScene = ResourceLoader.Load<PackedScene>("res://Scenes/CerealArtifact.tscn");
            var dupBox = cerealScene.Instantiate<Artifact>();
            level.AddChild(dupBox);
            await WaitFrames(3);
            AssertTrue(GetTree().GetNodesInGroup("Cereal").Count == 1, "Single CerealArtifact invariant enforced");

            Vector3 savedPos = player.GlobalPosition;
            artifact.ResetToSpawn(player.GlobalPosition + Vector3.Up * 0.6f);
            await WaitPhysicsFrames(4);
            AssertTrue(artifact.IsCarried && player.HasArtifact, "Kid picks up cereal box on contact");

            artifact.Throw(player.GlobalPosition + Vector3.Forward * 1.2f + Vector3.Up * 1.5f, Vector3.Forward * 7f, player);
            await WaitFrames(3);
            AssertTrue(!player.HasArtifact && GetTree().GetNodesInGroup("Cereal").Count == 1, "Throw releases single box");

            // 10. Transporter moves cereal without duplicating
            artifact.ResetToSpawn(transporterA.GlobalPosition + Vector3.Up * 0.8f);
            await WaitPhysicsFrames(3);
            transporterA.TransportArtifact(artifact);
            AssertTrue(artifact.IsInTransit, "Transporter enters transit state");
            await ToSignal(GetTree().CreateTimer(transporterA.TransportDelay + 0.35f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(!artifact.IsInTransit && GetTree().GetNodesInGroup("Cereal").Count == 1, "Transporter completes transit with 1 box");

            // 11. HideSpot dense smoke base & SecurityTerminal CRT map widget
            var baseSmoke = hideSpot.GetNodeOrNull<CpuParticles3D>("GroundSmokeBase");
            AssertTrue(baseSmoke != null && baseSmoke.Amount >= 150, $"HideSpot has dense GroundSmokeBase ({baseSmoke?.Amount})");
            AssertTrue(secTerm.GetNodeOrNull<SecurityMapWidget>("CameraFeedOverlay/RetroSecurityMap") != null,
                "SecurityTerminal includes retro CRT floorplan map");

            // 12. SecurityCamera ignores Guards & detects unobstructed Kid
            var camSavedPos = secCam.GlobalPosition;
            var camSavedRot = secCam.GlobalRotation;
            secCam.IsManuallyControlled = true;
            secCam.GlobalPosition = door.GlobalPosition + new Vector3(0f, 3.0f, 4.5f);
            secCam.LookAt(door.GlobalPosition + Vector3.Up * 1.2f, Vector3.Up);
            secCam.ResetPanAngle();
            await WaitPhysicsFrames(3);

            player.ApplyTeam(TeamRole.Guard);
            player.GlobalPosition = door.GlobalPosition + new Vector3(0f, 0.2f, 2.0f);
            await WaitPhysicsFrames(4);
            await WaitFrames(2);
            AssertTrue(!secCam.IsAlerted, "SecurityCamera ignores Guards (does not turn red)");

            player.ApplyTeam(TeamRole.Kid);
            player.GlobalPosition = door.GlobalPosition + new Vector3(0f, 0.2f, 2.0f);
            await WaitPhysicsFrames(4);
            await WaitFrames(2);
            AssertTrue(secCam.IsAlerted, "SecurityCamera detects unobstructed Kid");

            secCam.GlobalPosition = camSavedPos;
            secCam.GlobalRotation = camSavedRot;
            secCam.IsManuallyControlled = false;
            player.GlobalPosition = savedPos;

            // 13. StartMenu (candy backdrop + Credits), MultiplayerLobby (candy backdrop), IntroCutscene
            string mainSceneCfg = ProjectSettings.GetSetting("application/run/main_scene", "").AsString();
            AssertTrue(mainSceneCfg == "res://Scenes/StartMenu.tscn", $"Startup scene is StartMenu.tscn ({mainSceneCfg})");
            AssertTrue(IntroCutscene.SpotlightOnTime >= 2.0f && IntroCutscene.TotalDuration >= 10.0f,
                $"Opening cutscene paced slowly (spot={IntroCutscene.SpotlightOnTime:F2}s, total={IntroCutscene.TotalDuration:F2}s)");

            var smScene = ResourceLoader.Load<PackedScene>("res://Scenes/StartMenu.tscn");
            var smInst = smScene?.Instantiate<Control>();
            level.AddChild(smInst);
            await WaitFrames(2);
            bool hasCandySm = FindFirstOfType<CerealCandyBackdrop>(smInst) != null;
            bool hasCreditsBtn = FindButtonWithText(smInst, "Credits") != null;
            smInst?.QueueFree();
            AssertTrue(hasCandySm && hasCreditsBtn, $"StartMenu has CerealCandyBackdrop & Credits button (candy={hasCandySm}, credits={hasCreditsBtn})");

            var lbScene = ResourceLoader.Load<PackedScene>("res://Scenes/MultiplayerLobby.tscn");
            var lbInst = lbScene?.Instantiate<Control>();
            level.AddChild(lbInst);
            await WaitFrames(2);
            bool hasCandyLb = FindFirstOfType<CerealCandyBackdrop>(lbInst) != null;
            bool hasInvitePopup = FindFirstOfType<SteamInvitePopup>(lbInst) != null;
            lbInst?.QueueFree();
            AssertTrue(hasCandyLb && hasInvitePopup, $"MultiplayerLobby has CerealCandyBackdrop & SteamInvitePopup (candy={hasCandyLb}, invite={hasInvitePopup})");

            // 13b. SteamWireCodec round-trip (Hello, Ack & GodotData across channels & transfer modes)
            byte[] helloFrame = Gameplay.Multiplayer.Steam.SteamWireCodec.EncodeClientHello(123456);
            bool helloOk = Gameplay.Multiplayer.Steam.SteamWireCodec.TryDecodeControl(helloFrame, out var hKind, out int hId)
                && hKind == Gameplay.Multiplayer.Steam.SteamFrameKind.ClientHello && hId == 123456;
            byte[] ackFrame = Gameplay.Multiplayer.Steam.SteamWireCodec.EncodeServerAck(1);
            bool ackOk = Gameplay.Multiplayer.Steam.SteamWireCodec.TryDecodeControl(ackFrame, out var aKind, out int aId)
                && aKind == Gameplay.Multiplayer.Steam.SteamFrameKind.ServerAck && aId == 1;
            bool dataOk = true;
            byte[] samplePayload = { 10, 20, 30, 40, 255 };
            foreach (int ch in new[] { 0, 1, 2, 15 })
            {
                foreach (MultiplayerPeer.TransferModeEnum mode in new[] {
                    MultiplayerPeer.TransferModeEnum.Reliable,
                    MultiplayerPeer.TransferModeEnum.Unreliable,
                    MultiplayerPeer.TransferModeEnum.UnreliableOrdered })
                {
                    byte[] df = Gameplay.Multiplayer.Steam.SteamWireCodec.EncodeData(ch, mode, samplePayload);
                    if (!Gameplay.Multiplayer.Steam.SteamWireCodec.TryDecodeData(df, out int outCh, out var outMode, out byte[] outData)
                        || outCh != ch || outMode != mode || outData.Length != samplePayload.Length || outData[4] != 255)
                    {
                        dataOk = false;
                    }
                }
            }
            AssertTrue(helloOk && ackOk && dataOk, $"SteamWireCodec round-trip valid (hello={helloOk}, ack={ackOk}, data={dataOk})");

            // 13c. Responsive fullscreen UI stretch configuration
            string stretchMode = ProjectSettings.GetSetting("display/window/stretch/mode", "").AsString();
            string stretchAspect = ProjectSettings.GetSetting("display/window/stretch/aspect", "").AsString();
            AssertTrue(stretchMode == "canvas_items" && stretchAspect == "expand",
                $"Fullscreen stretch config responsive (mode={stretchMode}, aspect={stretchAspect})");

            // 14. SpectatorCamera & Dead Guard CRT overwatch
            var spec = SpectatorCameraController.Instance;
            player.ApplyTeam(TeamRole.Kid);
            bool specStarted = spec != null && spec.StartSpectating(null);
            AssertTrue(specStarted && spec.IsSpectating && !spec.IsFirstPersonMode, "SpectatorCamera attaches in 3P orbit");
            spec?.ToggleViewMode();
            AssertTrue(spec != null && spec.IsFirstPersonMode, "SpectatorCamera toggles to 1P POV");
            spec?.StopSpectating(restorePlayerCamera: true);

            player.ApplyTeam(TeamRole.Guard);
            pHealth.TakeDamage(999f);
            await WaitFrames(3);
            AssertTrue(player.IsDead && SecurityTerminal.IsAnyDeadGuardMonitorActive, "Dead Guard auto-enters CRT overwatch");
            player.RespawnAt(savedPos);
            await WaitFrames(3);
            AssertTrue(!player.IsDead && !SecurityTerminal.IsAnyDeadGuardMonitorActive, "Respawning Guard exits CRT overwatch");
            AssertTrue(GameSettings.MasterVolume >= 0f, "GameSettings accessible");

            match.RequestRestartRound();
            await WaitFrames(2);
        }

        private async Task RunLobbyHostTests()
        {
            GD.Print("=== STARTING FINAL LOBBY + BO5 HOST AUTOTEST (MainFactoryLevel) ===");
            var nm = NetworkManager.Instance;
            AssertTrue(nm != null && nm.FlowMode == SessionFlowMode.LobbyWait, "Host entered LobbyWait");
            AssertTrue(!nm.RequestStartLobbyMatch(), "Cannot start with 1 player");

            float wait = 0f;
            while (wait < 14f && nm.LobbyRoster.Count < 2)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(nm.LobbyRoster.Count == 2, $"Host sees 2 players in lobby (got {nm.LobbyRoster.Count})");

            var clientInfo = nm.LobbyRoster[0].PeerId == 1 ? nm.LobbyRoster[1] : nm.LobbyRoster[0];
            long clientId = clientInfo.PeerId;
            AssertTrue(!nm.CanPlayerSelectSkin(clientId, true, 0, out _), "Duplicate Kid skin blocked");
            AssertTrue(!nm.CanPlayerSelectSkin(clientId, false, 0, out _), "Duplicate Guard skin blocked");

            MatchManager.TestOpeningCutsceneDurationOverride = 0.8f;
            MatchManager.TestPreRoundDurationOverride = 0.8f;
            MatchManager.TestIntermissionDurationOverride = 0.8f;

            AssertTrue(nm.RequestStartLobbyMatch(), "Host started MainFactoryLevel match");

            wait = 0f;
            while (wait < 12f && (MatchManager.Instance == null || GetTree().CurrentScene?.SceneFilePath != "res://Scenes/MainFactoryLevel.tscn"))
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            var mm = MatchManager.Instance;
            AssertTrue(mm != null, "MatchManager loaded in MainFactoryLevel");
            AssertTrue(mm.State == MatchManager.MatchState.OpeningCutscene, $"Round 1 starts in OpeningCutscene (state={mm.State})");
            AssertTrue(Mathf.IsEqualApprox(mm.GetCurrentGuardRespawnDelay(), 30f), "Lobby Guard respawn == 30s");

            bool sawCd = false;
            wait = 0f;
            while (wait < 12f && (mm.State != MatchManager.MatchState.Playing || (mm.PlayersContainer?.GetChildCount() ?? 0) < 2))
            {
                if (mm.State == MatchManager.MatchState.PreRoundCountdown) sawCd = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(sawCd && mm.State == MatchManager.MatchState.Playing, "Round 1 ran OpeningCutscene -> Countdown -> Playing");

            var hostPc = mm.PlayersContainer.GetNodeOrNull<PlayerCharacter>("1");
            var clientPc = mm.PlayersContainer.GetNodeOrNull<PlayerCharacter>(clientId.ToString());
            AssertTrue(hostPc != null && clientPc != null && hostPc.Team != clientPc.Team,
                $"Balanced teams assigned (Host={hostPc?.Team}, Client={clientPc?.Team})");

            TeamRole r1Team = hostPc.Team;
            int hostSquad = nm.GetLobbyPlayer(1).SquadId;
            MatchManager.RoundWinner winRole = ((hostSquad == 0) == nm.SeriesSquadAIsKids)
                ? MatchManager.RoundWinner.Kids : MatchManager.RoundWinner.Guards;

            mm.ForceEndRoundForTesting(winRole, "Round 1");
            bool r2Cutscene = false;
            wait = 0f;
            while (wait < 8f && !(mm.State == MatchManager.MatchState.Playing && nm.SeriesRoundNumber == 2))
            {
                if (nm.SeriesRoundNumber == 2 && mm.State == MatchManager.MatchState.OpeningCutscene) r2Cutscene = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(!r2Cutscene && nm.SeriesRoundNumber == 2 && hostPc.Team == r1Team, "Round 2 skipped cutscene & kept sides");

            mm.ForceEndRoundForTesting(winRole, "Round 2");
            bool r3Cutscene = false;
            wait = 0f;
            while (wait < 8f && !(mm.State == MatchManager.MatchState.Playing && nm.SeriesRoundNumber == 3))
            {
                if (nm.SeriesRoundNumber == 3 && mm.State == MatchManager.MatchState.OpeningCutscene) r3Cutscene = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(!r3Cutscene && nm.SeriesRoundNumber == 3 && hostPc.Team != r1Team, "Round 3 skipped cutscene & SWAPPED sides");

            MatchManager.RoundWinner swappedWin = ((hostSquad == 0) == nm.SeriesSquadAIsKids)
                ? MatchManager.RoundWinner.Kids : MatchManager.RoundWinner.Guards;
            mm.ForceEndRoundForTesting(swappedWin, "Clinch!");
            await WaitFrames(6);
            AssertTrue(mm.State == MatchManager.MatchState.MatchOver, "First to 3 triggers MatchOver");

            nm.RequestReturnToLobby();
            wait = 0f;
            while (wait < 8f && GetTree().CurrentScene?.SceneFilePath != NetworkManager.LobbyScenePath)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            await ToSignal(GetTree().CreateTimer(0.6f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath && nm.LobbyRoster.Count == 2,
                $"Returned to MultiplayerLobby connected (roster={nm.LobbyRoster.Count})");
        }

        private async Task RunLobbyClientTests()
        {
            GD.Print("=== STARTING FINAL LOBBY + BO5 CLIENT AUTOTEST (MainFactoryLevel) ===");
            var nm = NetworkManager.Instance;
            float wait = 0f;
            while (wait < 14f && nm.LobbyRoster.Count < 2)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(nm.LobbyRoster.Count == 2, $"Client joined lobby (roster={nm.LobbyRoster.Count})");

            bool sawCut = false, sawCd = false;
            wait = 0f;
            while (wait < 20f && (MatchManager.Instance == null || MatchManager.Instance.State != MatchManager.MatchState.Playing))
            {
                if (MatchManager.Instance != null)
                {
                    if (MatchManager.Instance.State == MatchManager.MatchState.OpeningCutscene) sawCut = true;
                    if (MatchManager.Instance.State == MatchManager.MatchState.PreRoundCountdown) sawCd = true;
                }
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(sawCut && sawCd && MatchManager.Instance != null && MatchManager.Instance.State == MatchManager.MatchState.Playing,
                $"Client synced OpeningCutscene -> Countdown -> Playing (cut={sawCut}, cd={sawCd})");

            wait = 0f;
            while (wait < 25f && !(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath && nm.FlowMode == SessionFlowMode.LobbyWait))
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            await ToSignal(GetTree().CreateTimer(0.4f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath && nm.LobbyRoster.Count == 2,
                $"Client returned to MultiplayerLobby connected (roster={nm.LobbyRoster.Count})");
            await ToSignal(GetTree().CreateTimer(1.5f), SceneTreeTimer.SignalName.Timeout);
        }

        private static T FindFirstOfType<T>(Node root) where T : Node
        {
            if (root == null) return null;
            if (root is T match) return match;
            foreach (Node child in root.GetChildren())
            {
                var found = FindFirstOfType<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        private static List<T> FindAllOfType<T>(Node root) where T : Node
        {
            var list = new List<T>();
            if (root == null) return list;
            if (root is T match) list.Add(match);
            foreach (Node child in root.GetChildren())
            {
                list.AddRange(FindAllOfType<T>(child));
            }
            return list;
        }

        private static Button FindButtonWithText(Node root, string text)
        {
            if (root == null) return null;
            if (root is Button b && b.Text == text) return b;
            foreach (Node child in root.GetChildren())
            {
                var found = FindButtonWithText(child, text);
                if (found != null) return found;
            }
            return null;
        }
    }
}
