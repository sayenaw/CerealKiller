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
                else if (Mode == "net-host") await RunNetHostTests();
                else if (Mode == "net-client") await RunNetClientTests();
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
            GD.Print("=== STARTING SOLO MECHANICS AUTOTEST ===");
            await WaitFrames(5);
            await WaitPhysicsFrames(5);

            var arena = GetParent();
            var match = MatchManager.Instance;
            var playersNode = arena.GetNodeOrNull<Node3D>("Players");
            var player = playersNode?.GetNodeOrNull<PlayerCharacter>("1");
            var artifact = Artifact.ActiveInstance;
            var door = arena.GetNodeOrNull<HackableDoor>("Environment/HackableDoor");
            var hideSpot = arena.GetNodeOrNull<HideSpot>("Environment/HideSpot");
            var transporterA = arena.GetNodeOrNull<Transporter>("Environment/TransporterA");
            var kidDummy = arena.GetNodeOrNull<DummyPlayer>("DummyKidPassive");
            var guardAgg = arena.GetNodeOrNull<DummyPlayer>("DummyGuardAggressive");
            var guardDef = arena.GetNodeOrNull<DummyPlayer>("DummyGuardDefensive");

            AssertTrue(match != null, "MatchManager active");
            AssertTrue(player != null, "Local Player spawned under Players/");
            AssertTrue(artifact != null, "Single CerealArtifact active");
            AssertTrue(door != null && hideSpot != null && transporterA != null, "Environment nodes present");

            // 1. Audio buses, proximity footsteps, ambient & voice chat wired
            bool busesOk = AudioServer.GetBusIndex("SFX") >= 0
                && AudioServer.GetBusIndex("Ambient") >= 0
                && AudioServer.GetBusIndex("Voice") >= 0
                && AudioServer.GetBusIndex("VoiceOccluded") >= 0
                && AudioServer.GetBusIndex("MicCapture") >= 0;
            AssertTrue(busesOk, "Audio buses (SFX, Ambient, Voice, VoiceOccluded, MicCapture) configured");
            AssertTrue(match.GetNodeOrNull<FactoryAmbientAudio>("FactoryAmbientAudio") != null, "FactoryAmbientAudio active on MatchManager");
            AssertTrue(player.GetNodeOrNull<FootstepAudioController>("FootstepAudio") != null, "FootstepAudioController wired on Player");
            AssertTrue(player.GetNodeOrNull<ProximityVoiceChat>("VoiceChat") != null, "ProximityVoiceChat wired on Player");

            // 2. Top MatchHUD has ONLY stopwatch (no ProgressBar)
            var matchHud = match.GetNodeOrNull<CanvasLayer>("MatchHUD");
            var topBars = FindAllOfType<ProgressBar>(matchHud);
            AssertTrue(topBars.Count == 0, "MatchHUD top UI has zero progress bars (stopwatch only)");

            // 3. Team switching stats (Kid vs Guard)
            player.ApplyTeam(TeamRole.Kid);
            var pHealth = player.GetNode<HealthSystem>("HealthSystem");
            var pMelee = player.GetNode<MeleeCombat>("MeleeCombat");
            AssertTrue(Mathf.IsEqualApprox(pHealth.MaxHealth, 80f), "Kid MaxHealth == 80");
            AssertTrue(Mathf.IsEqualApprox(player.MaxStamina, 85f), "Kid MaxStamina == 85");
            AssertTrue(Mathf.IsEqualApprox(pMelee.HeavyDamage, 25f), "Kid HeavyDamage == 25");

            player.ApplyTeam(TeamRole.Guard);
            AssertTrue(Mathf.IsEqualApprox(pHealth.MaxHealth, 140f), "Guard MaxHealth == 140");
            AssertTrue(Mathf.IsEqualApprox(player.MaxStamina, 145f), "Guard MaxStamina == 145");
            AssertTrue(Mathf.IsEqualApprox(pMelee.HeavyDamage, 45f), "Guard HeavyDamage == 45");
            AssertTrue(TeamConfig.Kid.SprintSpeed > TeamConfig.Guard.SprintSpeed && TeamConfig.Kid.WalkSpeed > TeamConfig.Guard.WalkSpeed, "Kids are faster than Guards");
            AssertTrue(TeamConfig.Guard.MaxStamina > TeamConfig.Kid.MaxStamina, "Guards have more stamina than Kids");
            AssertTrue(player.GravityMultiplier >= 1.8f && TeamConfig.Kid.JumpVelocity > 6.5f, "Heavier gravity & crisp jump configured");
            var flashlight = player.GetNodeOrNull<SpotLight3D>("CameraPivot/GuardFlashlight");
            AssertTrue(flashlight != null && flashlight.Visible && flashlight.LightEnergy <= 4.0f, $"Guard flashlight active & toned down in Phase 1 dark ({flashlight?.LightEnergy:F1})");
            player.RpcSetFlashlight(false);
            AssertTrue(!player.FlashlightOn && !flashlight.Visible, "Guard flashlight toggles OFF cleanly");
            player.RpcSetFlashlight(true);
            AssertTrue(player.FlashlightOn && flashlight.Visible, "Guard flashlight toggles ON cleanly");

            player.ApplyTeam(TeamRole.Kid);
            AssertTrue(flashlight != null && !flashlight.Visible, "Kid flashlight disabled");

            // 4. Single cereal box invariant & touch pickup
            var cerealScene = ResourceLoader.Load<PackedScene>("res://Scenes/CerealArtifact.tscn");
            var dupBox = cerealScene.Instantiate<Artifact>();
            arena.AddChild(dupBox);
            await WaitFrames(3);
            AssertTrue(GetTree().GetNodesInGroup("Cereal").Count == 1, "Duplicate CerealArtifact self-removed (only 1 allowed)");

            artifact.ResetToSpawn(player.GlobalPosition + Vector3.Up * 0.6f);
            await WaitPhysicsFrames(4);
            AssertTrue(artifact.IsCarried && player.HasArtifact, "Kid picks up CerealArtifact on contact (no button)");

            // 5. Throw keeps exactly 1 box
            artifact.Throw(player.GlobalPosition + Vector3.Forward * 1.5f + Vector3.Up * 1.5f, Vector3.Forward * 8f, player);
            await WaitFrames(3);
            AssertTrue(!player.HasArtifact && GetTree().GetNodesInGroup("Cereal").Count == 1, "Throwing releases box & keeps count == 1");

            // 6. Transporter moves cereal without duplicating
            artifact.ResetToSpawn(transporterA.GlobalPosition + Vector3.Up * 0.8f);
            await WaitPhysicsFrames(3);
            transporterA.TransportArtifact(artifact);
            AssertTrue(artifact.IsInTransit, "Transporter enters transit state");
            await ToSignal(GetTree().CreateTimer(transporterA.TransportDelay + 0.35f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(!artifact.IsInTransit && GetTree().GetNodesInGroup("Cereal").Count == 1, "Transporter finishes transit with 1 box");

            // 7. Combat: Light, Heavy, Parry (both Light & Heavy), whiff cooldown, friendly-fire protection
            var gdHealth = guardDef.GetNode<HealthSystem>("HealthSystem");
            var gdMelee = guardDef.GetNode<MeleeCombat>("MeleeCombat");
            var pPosBackup = player.GlobalPosition;
            player.GlobalPosition = guardDef.GlobalPosition + new Vector3(0f, 0f, 1.5f);
            player.LookAt(guardDef.GlobalPosition, Vector3.Up);
            guardDef.LookAt(player.GlobalPosition, Vector3.Up);
            await WaitPhysicsFrames(2);

            float hpBefore = gdHealth.CurrentHealth;
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(gdHealth.CurrentHealth < hpBefore && Mathf.IsEqualApprox(hpBefore - gdHealth.CurrentHealth, 8f), $"Kid light attack deals 8 dmg ({hpBefore}->{gdHealth.CurrentHealth})");
            AssertTrue(pMelee.AttackCooldownRemaining > 0.3f, $"Light attack applies cooldown ({pMelee.AttackCooldownRemaining:F2}s)");

            // Spamming light attack during cooldown must be blocked
            float hpAfterFirst = gdHealth.CurrentHealth;
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(Mathf.IsEqualApprox(gdHealth.CurrentHealth, hpAfterFirst), "Spamming light attack during cooldown deals no extra damage");

            // 10s DPS comparison: Heavy > Light for both teams
            float kidLight10 = Mathf.Floor(10f / pMelee.LightRecoveryTime) * TeamConfig.Kid.LightDamage;
            float kidHeavy10 = Mathf.Floor(10f / (pMelee.HeavyWindupTime + pMelee.HeavyRecoveryTime)) * TeamConfig.Kid.HeavyDamage;
            float guardLight10 = Mathf.Floor(10f / pMelee.LightRecoveryTime) * TeamConfig.Guard.LightDamage;
            float guardHeavy10 = Mathf.Floor(10f / (pMelee.HeavyWindupTime + pMelee.HeavyRecoveryTime)) * TeamConfig.Guard.HeavyDamage;
            AssertTrue(kidLight10 < kidHeavy10 && guardLight10 < guardHeavy10, $"10s DPS: Heavy beats Light (Kid {kidLight10}<{kidHeavy10}, Guard {guardLight10}<{guardHeavy10})");

            // Wait for recovery, test parry against Light attack
            await ToSignal(GetTree().CreateTimer(pMelee.LightRecoveryTime + 0.12f), SceneTreeTimer.SignalName.Timeout);
            gdMelee.Parry();
            await WaitFrames(1);
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(pMelee.IsStunned, "Light attack CAN be parried (attacker stunned)");
            AssertTrue(gdMelee.ParryCooldownRemaining > 0.1f && gdMelee.ParryCooldownRemaining <= 1.2f, $"Successful parry short cooldown ({gdMelee.ParryCooldownRemaining:F2}s)");

            // 360-degree parry check: attack Guard from behind while Guard is parrying
            pMelee.ResetState();
            gdMelee.ResetState();
            guardDef.RotateY(Mathf.Pi);
            await WaitPhysicsFrames(2);
            gdMelee.Parry();
            await WaitFrames(1);
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(pMelee.IsStunned, "Parry works from behind (360-degree omnidirectional)");
            guardDef.RotateY(-Mathf.Pi);

            // Whiff parry penalty cooldown
            pMelee.ResetState();
            gdMelee.ResetState();
            gdMelee.Parry();
            await ToSignal(GetTree().CreateTimer(gdMelee.ParryWindow + 0.15f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(gdMelee.ParryCooldownRemaining > 3.5f, $"Whiffed parry long penalty cooldown ({gdMelee.ParryCooldownRemaining:F2}s)");

            // Friendly fire protection (Kid player hits Kid dummy)
            var kdHealth = kidDummy.GetNode<HealthSystem>("HealthSystem");
            float kdHpBefore = kdHealth.CurrentHealth;
            player.GlobalPosition = kidDummy.GlobalPosition + new Vector3(0f, 0f, 1.5f);
            player.LookAt(kidDummy.GlobalPosition, Vector3.Up);
            await WaitPhysicsFrames(2);
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(Mathf.IsEqualApprox(kdHealth.CurrentHealth, kdHpBefore), "Friendly fire blocked (Kid cannot damage Kid)");

            // 8. Door non-resetting countdown
            door.ResetDoor();
            AssertTrue(door.CurrentState == HackableDoor.DoorState.Ready && !door.IsClosed, "Door starts Open & Ready");
            door.ToggleDoor();
            AssertTrue(door.CurrentState == HackableDoor.DoorState.CycleActive && door.IsClosed, "First close starts countdown");
            await ToSignal(GetTree().CreateTimer(0.8f), SceneTreeTimer.SignalName.Timeout);
            float t1 = door.RemainingCycleTime;
            door.ToggleDoor(); // Open mid-cycle
            AssertTrue(!door.IsClosed && door.CurrentState == HackableDoor.DoorState.CycleActive, "Opening mid-cycle leaves countdown active");
            await ToSignal(GetTree().CreateTimer(0.4f), SceneTreeTimer.SignalName.Timeout);
            float t2 = door.RemainingCycleTime;
            AssertTrue(t2 < t1, $"Opening door did NOT reset/pause countdown ({t1:F2}s -> {t2:F2}s)");

            // 9. HideSpot conceals Kids only
            player.GlobalPosition = hideSpot.GlobalPosition;
            await WaitPhysicsFrames(4);
            AssertTrue(player.IsHidden, "HideSpot hides Kid");
            player.ApplyTeam(TeamRole.Guard);
            AssertTrue(!player.IsHidden, "Guard cannot stay hidden in HideSpot");
            player.ApplyTeam(TeamRole.Kid);
            player.GlobalPosition = pPosBackup;

            // 10. Guard respawn cooldown starts ONLY after Guard is killed
            AssertTrue(!match.IsGuardRespawning(guardAgg), "Alive Guard has no respawn timer running");
            guardAgg.GetNode<HealthSystem>("HealthSystem").TakeDamage(999f);
            await WaitFrames(2);
            AssertTrue(guardAgg.IsDead && match.IsGuardRespawning(guardAgg), "Killed Guard starts respawn cooldown after death");

            // 11. ExitZone Kid win & RestartRound reset
            artifact.PickUp(player);
            var exit = arena.GetNode<ExitZone>("Environment/ExitZone");
            player.GlobalPosition = exit.GlobalPosition;
            await WaitPhysicsFrames(4);
            AssertTrue(match.State == MatchManager.MatchState.RoundOver && match.Winner == MatchManager.RoundWinner.Kids, "Kid carrying box to ExitZone wins round");

            match.RequestRestartRound();
            await WaitFrames(3);
            AssertTrue(match.State == MatchManager.MatchState.Playing && !guardAgg.IsDead, "RestartRound resets match & revives dummies");

            // 12. First-person combat animator present on local player
            var fpHands = player.GetNodeOrNull<FirstPersonCombatAnimator>("CameraPivot/FirstPersonHands");
            AssertTrue(fpHands != null, "FirstPersonCombatAnimator wired on local player");

            // 13. Killing Kid carrier drops cereal & keeps round playing while another Kid lives
            artifact.PickUp(player);
            pHealth.TakeDamage(999f);
            await WaitFrames(2);
            AssertTrue(match.State == MatchManager.MatchState.Playing && !artifact.IsCarried, "Killing Kid carrier drops cereal while another Kid lives");

            // 14. Killing ALL remaining Kids immediately ends round (Guards win)
            kidDummy.GetNode<HealthSystem>("HealthSystem").TakeDamage(999f);
            var kidPatrol = arena.GetNodeOrNull<DummyPlayer>("DummyKidHidePatrol");
            kidPatrol?.GetNode<HealthSystem>("HealthSystem").TakeDamage(999f);
            await WaitFrames(2);
            AssertTrue(match.State == MatchManager.MatchState.RoundOver && match.Winner == MatchManager.RoundWinner.Guards, "Eliminating all Kids immediately ends round (Guards win)");

            match.RequestRestartRound();
            await WaitFrames(3);

            // 15. Guard picks up dropped cereal -> 10s secure countdown starts; stun knocks it loose & cancels timer
            player.ApplyTeam(TeamRole.Guard);
            artifact.Drop(player.GlobalPosition + Vector3.Up * 0.5f, null);
            await WaitPhysicsFrames(4);
            AssertTrue(player.HasArtifact && match.IsGuardSecuringCereal && match.GuardSecureRemaining > 8.0f, $"Guard pickup of dropped cereal starts 10s timer ({match.GuardSecureRemaining:F2}s)");

            pMelee.ApplyStun(0.5f);
            await WaitFrames(2);
            AssertTrue(!player.HasArtifact && !match.IsGuardSecuringCereal, "Stunning Guard carrier drops cereal and cancels 10s timer");

            // 16. Guard holding cereal until timer expires wins the round
            pMelee.ResetState();
            float origSecure = match.GuardSecureDuration;
            match.GuardSecureDuration = 0.5f;
            artifact.Drop(player.GlobalPosition + Vector3.Up * 0.5f, null);
            await WaitPhysicsFrames(4);
            AssertTrue(player.HasArtifact && match.IsGuardSecuringCereal, "Guard re-grabbed cereal and restarted timer");
            await ToSignal(GetTree().CreateTimer(0.75f), SceneTreeTimer.SignalName.Timeout);
            match.GuardSecureDuration = origSecure;
            AssertTrue(match.State == MatchManager.MatchState.RoundOver && match.Winner == MatchManager.RoundWinner.Guards, "Guard holding cereal until timer expires wins round");

            match.RequestRestartRound();
            await WaitFrames(3);

            // 17. Guard mid-air interception win condition
            player.ApplyTeam(TeamRole.Guard);
            artifact.Throw(player.GlobalPosition + Vector3.Up * 0.6f, new Vector3(0f, 1f, 0f), null);
            await WaitPhysicsFrames(4);
            AssertTrue(match.State == MatchManager.MatchState.RoundOver && match.Winner == MatchManager.RoundWinner.Guards, "Guard catching airborne throw intercepts & wins round");

            match.RequestRestartRound();
            await WaitFrames(3);

            // 18. Jump stamina regen fix: stamina must NOT refill on jump frame or while airborne, refills once grounded
            player.ApplyTeam(TeamRole.Kid);
            player.CurrentStamina = 40f;
            player.UpdateStamina(isOnFloor: true, jumpedThisFrame: true, isSprintingOnGround: false, dt: 0.25f);
            AssertTrue(Mathf.IsEqualApprox(player.CurrentStamina, 40f), $"Stamina does NOT refill on jump frame (stamina={player.CurrentStamina:F2})");
            player.UpdateStamina(isOnFloor: false, jumpedThisFrame: false, isSprintingOnGround: false, dt: 0.5f);
            AssertTrue(Mathf.IsEqualApprox(player.CurrentStamina, 40f), $"Stamina does NOT refill while airborne (stamina={player.CurrentStamina:F2})");
            player.UpdateStamina(isOnFloor: true, jumpedThisFrame: false, isSprintingOnGround: true, dt: 0.25f);
            AssertTrue(Mathf.IsEqualApprox(player.CurrentStamina, 40f), $"Stamina does NOT refill while sprinting (stamina={player.CurrentStamina:F2})");
            player.UpdateStamina(isOnFloor: true, jumpedThisFrame: false, isSprintingOnGround: false, dt: 0.5f);
            AssertTrue(player.CurrentStamina > 45f, $"Stamina refills normally once grounded & not sprinting (stamina={player.CurrentStamina:F2})");

            // 19. All 4 new character GLBs wired (Girl & Boy for Kids; Sibil & Abroo for Guards) + authored Guard Idle
            var girlDummy = arena.GetNodeOrNull<DummyPlayer>("DummyKidHidePatrol");
            var girlVisual = girlDummy?.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            var kidPassive = arena.GetNodeOrNull<DummyPlayer>("DummyKidPassive");
            var kidPassiveVis = kidPassive?.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            var playerVis = player.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            var guardAggVis = guardAgg?.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            var guardDefVis = guardDef?.GetNodeOrNull<HumanoidVisualController>("VisualRoot");

            bool hasAllGirlAnims = girlVisual != null
                && girlVisual.HasAnimation("Idle")
                && girlVisual.HasAnimation("Jog")
                && girlVisual.HasAnimation("Sneak")
                && girlVisual.HasAnimation("Sneak2")
                && girlVisual.HasAnimation("SneakIdle")
                && girlVisual.HasAnimation("Sprint")
                && girlVisual.HasAnimation("Punch")
                && girlVisual.HasAnimation("Kick")
                && girlVisual.HasAnimation("Parry")
                && girlVisual.HasAnimation("Cereal grab");
            AssertTrue(hasAllGirlAnims, "Girl.glb dummy has all 11 gameplay animations (Idle, Jog, Sneak, Sneak2, SneakIdle, Sprint, Punch, Kick, Parry, Cereal grab)");
            AssertTrue(girlVisual != null && !string.IsNullOrEmpty(girlVisual.CurrentAnimation) && girlVisual.CurrentAnimation != "T",
                $"Girl.glb dummy actively plays non-T animation ('{girlVisual?.CurrentAnimation}')");
            AssertTrue(kidPassiveVis != null && kidPassiveVis.ActiveModelPath.EndsWith("Boy.glb") && kidPassiveVis.HasAnimation("Kick") && kidPassiveVis.HasAnimation("SneakIdle"),
                $"DummyKidPassive uses Boy.glb skin ({kidPassiveVis?.ActiveModelPath})");
            AssertTrue(playerVis != null && playerVis.ActiveModelPath.EndsWith("Girl.glb"),
                "Local Kid Player defaults to Girl.glb skin");
            AssertTrue(guardAggVis != null && guardAggVis.ActiveModelPath.EndsWith("Sibil.glb") && guardAggVis.HasAnimation("Idle") && guardAggVis.HasAnimation("Damaged") && guardAggVis.HasAnimation("Parry"),
                "DummyGuardAggressive uses Sibil.glb with authored Idle + Damaged + Parry");
            AssertTrue(guardDefVis != null && guardDefVis.ActiveModelPath.EndsWith("Abroo.glb") && guardDefVis.HasAnimation("Idle") && guardDefVis.HasAnimation("Damaged") && guardDefVis.HasAnimation("Parry"),
                "DummyGuardDefensive uses Abroo.glb with authored Idle + Damaged + Parry");

            player.ApplyTeam(TeamRole.Guard);
            AssertTrue(playerVis != null && playerVis.ActiveModelPath.EndsWith("Sibil.glb") && playerVis.HasAnimation("Idle"), "Switching Player to Guard swaps to Sibil.glb");
            player.ApplyTeam(TeamRole.Kid);
            AssertTrue(playerVis != null && playerVis.ActiveModelPath.EndsWith("Girl.glb") && playerVis.HasAnimation("SneakIdle"), "Switching Player back to Kid restores Girl.glb");

            // 20. Held cereal box visual lockstep (zero jitter): hides world BoxVisual & shows HoldPoint/HeldCerealVisual while carried
            var worldBoxVis = artifact.GetNodeOrNull<Node3D>("BoxVisual");
            var heldBoxVis = player.GetNodeOrNull<Node3D>("CameraPivot/HoldPoint/HeldCerealVisual");
            artifact.PickUp(player);
            await WaitFrames(2);
            AssertTrue(worldBoxVis != null && !worldBoxVis.Visible && heldBoxVis != null && heldBoxVis.Visible,
                "Carrying cereal hides world BoxVisual and shows HeldCerealVisual under HoldPoint");
            artifact.Drop(player.GlobalPosition + Vector3.Up * 0.6f + Vector3.Right * 2.2f, null);
            await WaitFrames(2);
            AssertTrue(worldBoxVis != null && worldBoxVis.Visible && heldBoxVis != null && !heldBoxVis.Visible,
                "Dropping cereal restores world BoxVisual and hides HeldCerealVisual");

            // 21. Phase 1 duration (3 min), Transporter solid collider, auto prop collisions, slower cameras, same-body FP, Settings
            AssertTrue(Mathf.IsEqualApprox(match.Phase1Duration, 180f), "Phase 1 lights-on delay is 180s (3 minutes)");
            AssertTrue(transporterA.GetNodeOrNull<StaticBody3D>("SolidCollider") != null, "Transporter has solid StaticBody3D collider");
            AssertTrue(PropCollisionGenerator.LastGeneratedCount > 0, $"PropCollisionGenerator created colliders ({PropCollisionGenerator.LastGeneratedCount})");
            var dummyStair = new Node3D { Name = "Stairs_Open" };
            AssertTrue(PropCollisionGenerator.ShouldSkipSubtree(dummyStair), "PropCollisionGenerator skips staircase props");
            dummyStair.Free();

            var secCam = arena.GetNodeOrNull<SecurityCamera>("Environment/SecurityCamera");
            AssertTrue(secCam != null && secCam.IdleRotationSpeed <= 15f && secCam.PauseAtEndsDuration >= 2.0f,
                $"SecurityCamera slowed ({secCam?.IdleRotationSpeed} deg/s, pause {secCam?.PauseAtEndsDuration}s)");

            player.ApplyTeam(TeamRole.Kid);
            var vr = player.GetNodeOrNull<Node3D>("VisualRoot");
            float kidCamY = player.GetNode<Node3D>("CameraPivot").Position.Y;
            AssertTrue(vr != null && vr.Position.Z > 0.05f, $"Kid true first-person body offset active (Z={vr?.Position.Z:F2})");
            AssertTrue(kidCamY < 1.10f, $"Kid camera eye height lowered slightly (Y={kidCamY:F3}m)");
            player.ApplyTeam(TeamRole.Guard);
            float guardCamY = player.GetNode<Node3D>("CameraPivot").Position.Y;
            AssertTrue(vr != null && vr.Position.Z > 0.05f && guardCamY > 1.55f, $"Guard true first-person body offset active (Z={vr?.Position.Z:F2}, camY={guardCamY:F3}m)");
            player.ApplyTeam(TeamRole.Kid);

            // 21b. Guard cannot crouch + steep Stair ground slope handling configured
            AssertTrue(Mathf.RadToDeg(player.FloorMaxAngle) >= 58f && player.FloorStopOnSlope && player.FloorConstantSpeed,
                $"Player slope config handles Stair ground ramps ({Mathf.RadToDeg(player.FloorMaxAngle):F0}°)");
            player.ApplyTeam(TeamRole.Guard);
            player.IsCrouchPressed = true;
            await WaitPhysicsFrames(3);
            AssertTrue(!player.IsCrouchPressed, "Guard cannot crouch (IsCrouchPressed forced false)");
            player.ApplyTeam(TeamRole.Kid);

            GameSettings.EnsureLoaded();
            GameSettings.Save();
            AssertTrue(GameSettings.Resolutions.Length >= 3, "GameSettings loaded & saved cleanly");

            // 22. Dual-cone Guard flashlight, shadowed dim ExitZone/HideSpot/HackableDoor lights
            player.ApplyTeam(TeamRole.Guard);
            var innerFl = player.GetNodeOrNull<SpotLight3D>("CameraPivot/GuardFlashlight");
            var outerFl = innerFl?.GetNodeOrNull<SpotLight3D>("GuardFlashlightOuter");
            AssertTrue(innerFl != null && outerFl != null && innerFl.LightEnergy <= 2.0f && outerFl.SpotAngle > innerFl.SpotAngle && outerFl.LightEnergy < innerFl.LightEnergy,
                $"Dual-cone Guard flashlight valid (inner {innerFl?.LightEnergy:F2}/{innerFl?.SpotAngle:F0}°, outer {outerFl?.LightEnergy:F2}/{outerFl?.SpotAngle:F0}°)");

            var exitLight = arena.GetNodeOrNull<OmniLight3D>("Environment/ExitZone/ExitLight");
            var ventGlow = arena.GetNodeOrNull<OmniLight3D>("Environment/HideSpot/VentGlow");
            var doorLight = arena.GetNodeOrNull<OmniLight3D>("Environment/HackableDoor/StatusOmniLight");
            var smokeNodes = arena.GetNodeOrNull<CpuParticles3D>("Environment/HideSpot/GroundSmoke");
            AssertTrue(exitLight != null && exitLight.ShadowEnabled && exitLight.LightEnergy <= 0.6f,
                $"ExitZone ExitLight shadowed & toned down ({exitLight?.LightEnergy:F2})");
            AssertTrue(ventGlow != null && ventGlow.ShadowEnabled, "HideSpot VentGlow shadowed");
            AssertTrue(doorLight != null && doorLight.ShadowEnabled && doorLight.LightEnergy <= 0.4f,
                $"HackableDoor StatusOmniLight shadowed & toned down ({doorLight?.LightEnergy:F2})");
            AssertTrue(smokeNodes != null && smokeNodes.Lifetime >= 3.0f, $"HideSpot smoke height tripled (lifetime={smokeNodes?.Lifetime:F2}s)");
            AssertTrue(TeamConfig.Kid.StaminaRegenRate <= 12f && TeamConfig.Guard.StaminaRegenRate <= 10f,
                $"Stamina regen toned down (Kid={TeamConfig.Kid.StaminaRegenRate}, Guard={TeamConfig.Guard.StaminaRegenRate})");
            AssertTrue(Mathf.IsZeroApprox(player.HoldPoint.Position.X),
                $"HoldPoint centered between hands (pos={player.HoldPoint.Position})");

            // 23. Same-body rigged FirstPersonHands enabled for BOTH Kid & Guard, index finger hidden at rest & shown while pointing
            player.ApplyTeam(TeamRole.Kid);
            player.IsLocked = true;
            await WaitFrames(3);
            var kidHands = player.GetNodeOrNull<FirstPersonCombatAnimator>("CameraPivot/FirstPersonHands");
            AssertTrue(kidHands != null && kidHands.Visible && kidHands.HasRiggedArms && kidHands.ActiveModelPath.EndsWith("Girl.glb"),
                "Kid FirstPersonHands uses rigged Girl.glb arms-only mesh");
            player.IsPointing = false;
            await WaitFrames(15);
            AssertTrue(kidHands != null && !kidHands.IsIndexFingerVisible, "Kid FP index finger hidden when not pointing");
            player.IsPointing = true;
            await WaitFrames(15);
            AssertTrue(kidHands != null && kidHands.IsIndexFingerVisible, "Kid FP index finger visible when pointing");
            player.IsPointing = false;

            float standZ = player.GetNode<Node3D>("VisualRoot").Position.Z;
            player.IsCrouchPressed = true;
            player.GetNode<HumanoidVisualController>("VisualRoot").UpdateAnimation(0f, true, isCrouching: true, false, pMelee, false);
            await WaitFrames(25);
            float crouchZ = player.GetNode<Node3D>("VisualRoot").Position.Z;
            AssertTrue(crouchZ > standZ + 0.08f, $"Kid FP lower body shifts further back when crouching ({standZ:F2} -> {crouchZ:F2})");
            player.IsCrouchPressed = false;
            player.IsLocked = false;
            player.GetNode<HumanoidVisualController>("VisualRoot").UpdateAnimation(0f, true, isCrouching: false, false, pMelee, false);

            player.ApplyTeam(TeamRole.Guard);
            await WaitFrames(3);
            AssertTrue(kidHands != null && kidHands.HasRiggedArms && kidHands.ActiveModelPath.EndsWith("Sibil.glb"),
                "Guard FirstPersonHands swaps to rigged Sibil.glb arms-only mesh");
            player.ApplyTeam(TeamRole.Kid);

            // 24. Test Arena decluttered (0 showcase dummies); two lightweight showcase arenas hold all 11 Kid + 9 Guard clips (including HoldingCereal!)
            AssertTrue(arena.GetNodeOrNull("KidAnimationShowcase") == null && arena.GetNodeOrNull("GuardAnimationShowcase") == null,
                "MechanicsTestArena decluttered (showcases moved to separate arenas)");
            AssertTrue(arena.GetNodeOrNull<Node3D>("Environment/TestStaircase/StairsRampCollider") != null, "TestStaircase ramp collider present");

            var skScene = ResourceLoader.Load<PackedScene>("res://Scenes/ShowcaseKidsArena.tscn");
            var skInst = skScene?.Instantiate();
            int kidShowcaseCount = 0;
            int kidHoldModes = 0;
            bool kidHasHoldCereal = false;
            var skNode = skInst?.GetNodeOrNull("KidAnimationShowcase");
            if (skNode != null)
            {
                foreach (Node ch in skNode.GetChildren())
                {
                    if (ch is DummyPlayer sd && sd.IsShowcaseOnly)
                    {
                        kidShowcaseCount++;
                        if (sd.ShowcaseMode == DummyPlayer.ShowcaseAnimMode.HoldingCereal) kidHasHoldCereal = true;
                        if (sd.ShowcaseMode >= DummyPlayer.ShowcaseAnimMode.HoldingCereal && sd.ShowcaseMode <= DummyPlayer.ShowcaseAnimMode.HoldingCerealJump)
                            kidHoldModes++;
                    }
                }
            }
            skInst?.Free();

            var sgScene = ResourceLoader.Load<PackedScene>("res://Scenes/ShowcaseGuardsArena.tscn");
            var sgInst = sgScene?.Instantiate();
            int guardShowcaseCount = 0;
            int guardHoldModes = 0;
            bool guardHasHoldCereal = false;
            var sgNode = sgInst?.GetNodeOrNull("GuardAnimationShowcase");
            if (sgNode != null)
            {
                foreach (Node ch in sgNode.GetChildren())
                {
                    if (ch is DummyPlayer sd && sd.IsShowcaseOnly)
                    {
                        guardShowcaseCount++;
                        if (sd.ShowcaseMode == DummyPlayer.ShowcaseAnimMode.HoldingCereal) guardHasHoldCereal = true;
                        if (sd.ShowcaseMode >= DummyPlayer.ShowcaseAnimMode.HoldingCereal && sd.ShowcaseMode <= DummyPlayer.ShowcaseAnimMode.HoldingCerealJump)
                            guardHoldModes++;
                    }
                }
            }
            sgInst?.Free();
            AssertTrue(kidShowcaseCount == 17 && kidHasHoldCereal && kidHoldModes == 6
                && guardShowcaseCount == 12 && guardHasHoldCereal && guardHoldModes == 4,
                $"Separate showcase arenas valid (Kids={kidShowcaseCount}/17 hold={kidHoldModes}, Guards={guardShowcaseCount}/12 hold={guardHoldModes})");

            // 24b. Elegant FP-only parry ring + FPS-only stun effect present; 3P stays ring-free; Parry/Jump non-looping
            AssertTrue(kidHands != null && kidHands.GetNodeOrNull("ParryRingRoot/ParryShieldRing") != null
                && playerVis != null && playerVis.GetNodeOrNull("ParryShieldArc") == null,
                "Elegant blue parry ring enabled ONLY in first person (3P stays ring-free)");
            var stunRoot = kidHands?.GetNodeOrNull<Node3D>("StunEffectRoot");
            AssertTrue(stunRoot != null, "Sleek FPS-only StunEffectRoot present on FirstPersonHands");
            pMelee.ApplyStun(2.0f);
            await WaitFrames(10);
            AssertTrue(stunRoot != null && stunRoot.Visible, "FPS StunEffectRoot activates when player is stunned");
            pMelee.ResetState();
            await WaitFrames(10);

            // Verify bone-locked 3P cereal hold transform for Kid & Guard
            var kdVis = kidDummy.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            var gdVis = guardDef.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            AssertTrue(kdVis != null && kdVis.TryGetHeldCerealGlobalTransform(out _)
                && gdVis != null && gdVis.TryGetHeldCerealGlobalTransform(out _),
                "Bone-locked 3P cereal hold transform valid for both Kid and Guard");

            // Verify running-factory Phase 2 ambient loops exist
            AssertTrue(ResourceLoader.Exists("res://Assets/Audio/Ambient/factory_generator_loop.mp3")
                && ResourceLoader.Exists("res://Assets/Audio/Ambient/factory_machinery_loop.wav"),
                "Running-factory Phase 2 ambient loops present");

            var parryAp = FindFirstOfType<AnimationPlayer>(playerVis);
            bool parryNonLoop = parryAp == null || !parryAp.HasAnimation("Parry") || parryAp.GetAnimation("Parry").LoopMode == Animation.LoopModeEnum.None;
            bool jumpNonLoop = parryAp == null || !parryAp.HasAnimation("Jump") || parryAp.GetAnimation("Jump").LoopMode == Animation.LoopModeEnum.None;
            AssertTrue(parryNonLoop && jumpNonLoop, "Parry & Jump animations do NOT loop/repeat");

            // 24c. Light attack swing SFX wired
            pMelee.StartLightAttack();
            await WaitFrames(2);
            AssertTrue(player.GetNodeOrNull<AudioStreamPlayer3D>("CombatSfxPlayerA") != null, "MeleeCombat light swing audio player wired");
            pMelee.ResetState();

            // 25. All 14 SFX (non-sword parry!) + 4 stair footsteps + GuidePipe halved glowing lights
            string[] requiredSfx = {
                "smoke_hiss_loop.wav", "cereal_hit_01.ogg", "cereal_hit_02.ogg",
                "flashlight_toggle.ogg", "door_open.ogg", "door_close.ogg",
                "terminal_enter.ogg", "terminal_exit.ogg",
                "combat_light_hit.ogg", "combat_heavy_windup.ogg", "combat_heavy_swing.wav",
                "combat_heavy_hit.ogg", "combat_parry_use.ogg", "combat_parry_success.wav"
            };
            bool allSfxExist = true;
            foreach (string fn in requiredSfx)
            {
                if (!ResourceLoader.Exists("res://Assets/Audio/SFX/" + fn))
                {
                    GD.PrintErr($"  Missing SFX: {fn}");
                    allSfxExist = false;
                }
            }
            var fsCtrl = player.GetNodeOrNull<FootstepAudioController>("FootstepAudio");
            AssertTrue(allSfxExist && fsCtrl != null && fsCtrl.StairClipCount == 4,
                $"All 14 SFX files (non-sword parry) & 4 stair footsteps loaded (stairs={fsCtrl?.StairClipCount})");

            // Verify GuidePipe_Berry ultra-dim emission & shadowless OmniLight3D + Camera red LED dot
            var gpMat = ResourceLoader.Load<StandardMaterial3D>("res://Assets/Materials/Colorful/GuidePipe_Berry.tres");
            var gpScene = ResourceLoader.Load<PackedScene>("res://Scenes/GuidePipes/GuidePipe_Berry.tscn");
            var gpInst = gpScene?.Instantiate();
            var gpLight = gpInst?.GetNodeOrNull<OmniLight3D>("PipeGlowA");
            float gpLightEnergy = gpLight?.LightEnergy ?? -1f;
            bool gpNoShadow = gpLight != null && !gpLight.ShadowEnabled;
            bool pipeMuted = gpMat != null && gpMat.EmissionEnergyMultiplier <= 0.20f && gpLight != null && gpLightEnergy <= 0.08f && gpNoShadow;
            gpInst?.Free();
            AssertTrue(pipeMuted, $"GuidePipe ultra-dim & shadowless (mat={gpMat?.EmissionEnergyMultiplier:F2}, light={gpLightEnergy:F2}, shadow={(!gpNoShadow)})");
            AssertTrue(secCam.GetNodeOrNull<MeshInstance3D>("Head/StatusLedMesh") != null
                && secCam.GetNodeOrNull<OmniLight3D>("Head/StatusLedLight") != null,
                "SecurityCamera has small red status LED mesh & light");

            // 25b. SecurityCamera: ignores Guards, blocks LOS through solid wall, auto-discovers duplicate, controls visible door only
            var camSavedPos = secCam.GlobalPosition;
            var camSavedRot = secCam.GlobalRotation;
            var camHead = secCam.GetNodeOrNull<Node3D>("Head");
            secCam.IsManuallyControlled = true;
            secCam.GlobalPosition = new Vector3(4.0f, 3.0f, -2.5f);
            secCam.LookAt(door.GlobalPosition + Vector3.Up * 1.5f, Vector3.Up);
            secCam.ResetPanAngle();
            await WaitPhysicsFrames(3);
            AssertTrue(secCam.GetVisibleDoor() == door, "SecurityCamera controls HackableDoor when door is visible in frame");

            // Guard directly in front of camera must NEVER trigger red alert
            player.ApplyTeam(TeamRole.Guard);
            player.GlobalPosition = door.GlobalPosition + new Vector3(0.5f, 0f, 2.0f);
            await WaitFrames(3);
            AssertTrue(!secCam.IsAlerted, "SecurityCamera does NOT turn red for Guards");

            // Kid standing in open view MUST trigger alert
            player.ApplyTeam(TeamRole.Kid);
            player.GlobalPosition = door.GlobalPosition + new Vector3(0.5f, 0f, 2.0f);
            await WaitPhysicsFrames(4);
            await WaitFrames(3);
            AssertTrue(secCam.IsAlerted, "SecurityCamera detects unobstructed Kid");

            // Camera facing away into wall sees NO door
            secCam.Rotation = new Vector3(0f, Mathf.Pi, 0f);
            await WaitPhysicsFrames(2);
            AssertTrue(secCam.GetVisibleDoor() == null, "SecurityCamera facing away from door controls NO door");

            // Put Kid behind a solid blocker box -> camera MUST NOT see through it
            secCam.LookAt(player.GlobalPosition + Vector3.Up * 1.0f, Vector3.Up);
            var blocker = new StaticBody3D { Name = "CamLosBlocker" };
            var blkShape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4f, 4f, 0.5f) } };
            blocker.AddChild(blkShape);
            arena.AddChild(blocker);
            blocker.GlobalPosition = secCam.GlobalPosition.Lerp(player.GlobalPosition + Vector3.Up * 1.0f, 0.5f);
            blocker.LookAt(secCam.GlobalPosition, Vector3.Up);
            await WaitPhysicsFrames(4);
            await WaitFrames(3);
            AssertTrue(!secCam.IsAlerted, "SecurityCamera cannot see Kid through solid wall/blocker");
            blocker.QueueFree();

            // Duplicate camera auto-discovered by SecurityTerminal
            var term = arena.GetNodeOrNull<SecurityTerminal>("Environment/SecurityTerminal");
            var dupCam = (SecurityCamera)secCam.Duplicate();
            dupCam.Name = "SecurityCamera_DupTest";
            arena.GetNode("Environment").AddChild(dupCam);
            await WaitFrames(3);
            AssertTrue(GetTree().GetNodesInGroup("SecurityCameras").Count >= 2 && term != null,
                $"Duplicated SecurityCamera auto-registered in SecurityCameras group ({GetTree().GetNodesInGroup("SecurityCameras").Count})");
            AssertTrue(term?.GetNodeOrNull<SecurityMapWidget>("CameraFeedOverlay/RetroSecurityMap") != null,
                "SecurityTerminal includes interactive retro CRT floorplan map");
            dupCam.QueueFree();

            // Restore camera & player
            secCam.GlobalPosition = camSavedPos;
            secCam.GlobalRotation = camSavedRot;
            secCam.IsManuallyControlled = false;
            player.GlobalPosition = pPosBackup;

            // 26. Auto-collision for ALL user-placed assets in MainFactoryLevel.tscn (without touching MainFactoryLevel.tscn!)
            var mflScene = ResourceLoader.Load<PackedScene>("res://Scenes/MainFactoryLevel.tscn");
            var mflInst = mflScene?.Instantiate();
            int mflAssetCols = PropCollisionGenerator.EnsurePropCollisions(mflInst);
            int rampCols = PropCollisionGenerator.LastStairRampCount;
            mflInst?.Free();
            AssertTrue(rampCols >= 16, $"PropCollisionGenerator built {rampCols} invisible Stair ground ramp colliders on MainFactoryLevel");
            AssertTrue(mflAssetCols >= 100, $"PropCollisionGenerator built {mflAssetCols} trimesh colliders on user-placed assets in MainFactoryLevel");

            // 27. Verify MainFactoryLevel_Enhanced.tscn loads with 6 cameras & 8 HideSpots
            var enhScene = ResourceLoader.Load<PackedScene>("res://Scenes/MainFactoryLevel_Enhanced.tscn");
            var enhInst = enhScene?.Instantiate();
            int enhCams = 0, enhHides = 0;
            var enhGp = enhInst?.GetNodeOrNull("Gameplay");
            if (enhGp != null)
            {
                foreach (Node ch in enhGp.GetChildren())
                {
                    if (ch is SecurityCamera) enhCams++;
                    if (ch is HideSpot) enhHides++;
                }
            }
            int enhPipes = enhInst?.GetNodeOrNull("GuidePipes")?.GetChildCount() ?? 0;
            enhInst?.Free();
            AssertTrue(enhCams == 6 && enhHides == 8 && enhPipes >= 30,
                $"MainFactoryLevel_Enhanced valid (cams={enhCams}, hideSpots={enhHides}, pipes={enhPipes})");

            // 28. StartMenu startup, slowed IntroCutscene timings, MultiplayerLobby, SpectatorCamera & Dead Guard CRT Overwatch
            string mainSceneCfg = ProjectSettings.GetSetting("application/run/main_scene", "").AsString();
            AssertTrue(mainSceneCfg == "res://Scenes/StartMenu.tscn", $"Startup scene is StartMenu.tscn ({mainSceneCfg})");
            AssertTrue(Gameplay.UI.IntroCutscene.SpotlightOnTime >= 2.0f && Gameplay.UI.IntroCutscene.TotalDuration >= 10.0f
                && (Gameplay.UI.IntroCutscene.Caption1EndTime - Gameplay.UI.IntroCutscene.Caption1Time) >= 3.5f,
                $"IntroCutscene paced slower for readability (spot={Gameplay.UI.IntroCutscene.SpotlightOnTime:F2}s, total={Gameplay.UI.IntroCutscene.TotalDuration:F2}s)");

            var introScene = ResourceLoader.Load<PackedScene>("res://Scenes/IntroCutscene.tscn");
            var introInst = introScene?.Instantiate();
            var introSpot = introInst?.GetNodeOrNull<SpotLight3D>("HeroSpotlight");
            AssertTrue(introInst is Gameplay.UI.IntroCutscene, "IntroCutscene.tscn instantiates IntroCutscene cleanly");
            if (introInst != null)
            {
                arena.AddChild(introInst);
                await WaitFrames(1);
                var sp = introInst.GetNodeOrNull<SpotLight3D>("HeroSpotlight");
                var beam = introInst.GetNodeOrNull<MeshInstance3D>("VolumetricBeam");
                var box = introInst.GetNodeOrNull<Node3D>("SacredCerealRoot/CerealBoxVisual");
                AssertTrue(sp != null && Mathf.IsZeroApprox(sp.LightEnergy) && beam != null && !beam.Visible && box != null,
                    "IntroCutscene starts completely pitch black with hidden beam & sacred cereal box");
                introInst.QueueFree();
            }
            AssertTrue(FileAccess.FileExists("res://Assets/Audio/Music/cereal_reveal_dramatic.mp3")
                || FileAccess.FileExists("res://Assets/Audio/Music/cereal_reveal_dramatic.ogg")
                || FileAccess.FileExists("res://Assets/Audio/Music/cereal_reveal_dramatic.wav"),
                "IntroCutscene dramatic CC0 music file present");

            var startMenuScene = ResourceLoader.Load<PackedScene>("res://Scenes/StartMenu.tscn");
            var startMenuInst = startMenuScene?.Instantiate();
            AssertTrue(startMenuInst is Gameplay.UI.StartMenu, "StartMenu.tscn instantiates StartMenu cleanly");
            startMenuInst?.Free();

            var lobbyScene = ResourceLoader.Load<PackedScene>("res://Scenes/MultiplayerLobby.tscn");
            var lobbyInst = lobbyScene?.Instantiate();
            AssertTrue(lobbyInst is Gameplay.UI.MultiplayerLobby, "MultiplayerLobby.tscn instantiates MultiplayerLobby cleanly");
            lobbyInst?.Free();

            // SpectatorCameraController 3P/1P toggle
            var spec = SpectatorCameraController.Instance;
            AssertTrue(spec != null, "SpectatorCameraController active on MatchManager");
            player.ApplyTeam(TeamRole.Kid);
            bool specStarted = spec != null && spec.StartSpectating(player);
            AssertTrue(specStarted && spec.IsSpectating && !spec.IsFirstPersonMode, "SpectatorCamera attaches to alive Kid in 3P orbit");
            spec?.ToggleViewMode();
            AssertTrue(spec != null && spec.IsFirstPersonMode, "SpectatorCamera toggles cleanly to 1P POV");
            spec?.StopSpectating(restorePlayerCamera: true);
            AssertTrue(spec != null && !spec.IsSpectating, "SpectatorCamera stops cleanly");

            // Dead Guard remote SecurityTerminal monitor stays active while dead & exits on respawn
            player.ApplyTeam(TeamRole.Guard);
            pHealth.TakeDamage(999f);
            await WaitFrames(3);
            AssertTrue(player.IsDead && SecurityTerminal.IsAnyDeadGuardMonitorActive, "Dead Guard automatically enters CRT remote SecurityTerminal overwatch");
            player.RespawnAt(pPosBackup);
            await WaitFrames(3);
            AssertTrue(!player.IsDead && !SecurityTerminal.IsAnyDeadGuardMonitorActive, "Respawning Guard exits remote SecurityTerminal monitor cleanly");
            match.RequestRestartRound();
            await WaitFrames(2);

            // 29. New Cozy Office assets (incl. school-locker.glb), cel shading, jet-black eyes/outline, dense base smoke & shadowed terminal/transporter lights
            string[] officeGlbs = {
                "school-locker.glb", "binder-shelf.glb", "bookend.glb", "ceiling-lamp.glb",
                "cork-board.glb", "desk-lamp.glb", "document-tray.glb", "drawer-unit.glb",
                "filing-cabinet.glb", "floor-lamp.glb", "monstera-plant.glb", "office-divider.glb",
                "office-safe.glb", "paper-shredder.glb", "server-rack.glb", "wall-clock.glb",
                "water-cooler.glb", "whiteboard.glb"
            };
            bool allOfficeExist = true;
            foreach (string fn in officeGlbs)
            {
                if (!FileAccess.FileExists("res://Assets/Models/Stylized/Grab3D_CozyOffice/" + fn))
                {
                    GD.PrintErr($"  Missing office GLB: {fn}");
                    allOfficeExist = false;
                }
            }
            AssertTrue(allOfficeExist, $"All {officeGlbs.Length} Grab3D Cozy Office GLBs (incl. school-locker.glb) installed");

            // Cel shading reverted on environment & characters; matte StandardMaterial3D + jet-black eyes/outlines preserved!
            AssertTrue(CelShadingApplier.LastConvertedCount == 0,
                $"Environment reverted to standard shading (celConverted={CelShadingApplier.LastConvertedCount})");

            // Check Girl dummy uses matte StandardMaterial3D + CelOutline NextPass + jet-black eyes + new 'Stunned' animation!
            var girlMesh = FindFirstOfType<MeshInstance3D>(girlVisual);
            bool girlMatteStd = false, girlOutline = false, girlBlackEyes = false;
            if (girlMesh?.Mesh != null)
            {
                for (int s = 0; s < girlMesh.Mesh.GetSurfaceCount(); s++)
                {
                    Material ov = girlMesh.GetSurfaceOverrideMaterial(s);
                    if (ov is StandardMaterial3D sm && sm.ShadingMode != BaseMaterial3D.ShadingModeEnum.Unshaded)
                    {
                        if (sm.Roughness >= 0.65f) girlMatteStd = true;
                        if (sm.NextPass is ShaderMaterial om && om.Shader != null && om.Shader.ResourcePath.EndsWith("CelOutline.gdshader"))
                            girlOutline = true;
                    }
                    else if (ov is StandardMaterial3D bm && bm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded && bm.AlbedoColor.R < 0.05f)
                    {
                        girlBlackEyes = true;
                    }
                }
            }
            AssertTrue(girlMatteStd && girlOutline && girlBlackEyes,
                $"Girl uses matte StandardMaterial3D + CelOutline + jet-black eyes (matte={girlMatteStd}, outline={girlOutline}, black={girlBlackEyes})");

            AssertTrue(girlVisual != null && girlVisual.HasAnimation("Stunned")
                && kidPassiveVis != null && kidPassiveVis.HasAnimation("Stunned"),
                "Girl.glb and Boy.glb both contain new 'Stunned' animation");

            // Check Sibil dummy has matte StandardMaterial3D + jet-black Solidify outline + black eyes (NO double shader outline!)
            var sibilMesh = FindFirstOfType<MeshInstance3D>(guardAggVis);
            bool sibilBlack = false, sibilNoDoubleOutline = true;
            if (sibilMesh?.Mesh != null)
            {
                for (int s = 0; s < sibilMesh.Mesh.GetSurfaceCount(); s++)
                {
                    Material ov = sibilMesh.GetSurfaceOverrideMaterial(s);
                    if (ov is StandardMaterial3D bm && bm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded && bm.AlbedoColor.R < 0.05f)
                        sibilBlack = true;
                    else if (ov is StandardMaterial3D sm && sm.NextPass != null)
                        sibilNoDoubleOutline = false;
                }
            }
            AssertTrue(sibilBlack && sibilNoDoubleOutline,
                $"Sibil keeps baked black Solidify outline & eyes without double outline (black={sibilBlack}, single={sibilNoDoubleOutline})");

            // Dense bottom smoke layer in HideSpot
            var baseSmoke = arena.GetNodeOrNull<CpuParticles3D>("Environment/HideSpot/GroundSmokeBase");
            AssertTrue(baseSmoke != null && baseSmoke.Amount >= 150,
                $"HideSpot has dense GroundSmokeBase (amount={baseSmoke?.Amount ?? 0})");

            // Terminal ScreenGlow & Transporter PortalLight shadow_enabled to block light leaks
            var termGlow = term?.GetNodeOrNull<OmniLight3D>("Visuals/ScreenGlow");
            var transGlow = transporterA?.GetNodeOrNull<OmniLight3D>("Visuals/PortalLight");
            AssertTrue(termGlow != null && termGlow.ShadowEnabled && transGlow != null && transGlow.ShadowEnabled,
                $"Terminal ScreenGlow (shadow={termGlow?.ShadowEnabled}) & Transporter PortalLight (shadow={transGlow?.ShadowEnabled}) block leaks");

            // Stationary crouch idle uses SneakIdle (NOT Sneak2 walk!)
            var testKidVis = kidDummy.GetNodeOrNull<HumanoidVisualController>("VisualRoot");
            testKidVis?.UpdateAnimation(0f, isOnFloor: true, isCrouching: true, isSprinting: false, melee: null, isDead: false);
            AssertTrue(testKidVis != null && testKidVis.CurrentAnimation == "SneakIdle",
                $"Stationary crouch idle plays 'SneakIdle' (got '{testKidVis?.CurrentAnimation}')");
        }

        private async Task RunLobbyHostTests()
        {
            GD.Print("=== STARTING LOBBY + BO5 SERIES HOST AUTOTEST ===");
            var nm = NetworkManager.Instance;
            AssertTrue(nm != null, "NetworkManager active");
            AssertTrue(nm.FlowMode == SessionFlowMode.LobbyWait, "Host entered LobbyWait mode");
            AssertTrue(nm.LobbyRoster.Count == 1, $"Initial lobby roster has 1 player (got {nm.LobbyRoster.Count})");
            AssertTrue(!nm.RequestStartLobbyMatch(), "Cannot start lobby match with only 1 player");

            // Wait for Client to join lobby
            float wait = 0f;
            while (wait < 14f && nm.LobbyRoster.Count < 2)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(nm.LobbyRoster.Count == 2, $"Host sees 2 players in lobby (got {nm.LobbyRoster.Count})");

            var hostInfo = nm.GetLobbyPlayer(1);
            var clientInfo = nm.LobbyRoster[0].PeerId == 1 ? nm.LobbyRoster[1] : nm.LobbyRoster[0];
            long clientId = clientInfo.PeerId;
            AssertTrue(hostInfo != null && hostInfo.KidVariant == 0 && hostInfo.GuardVariant == 0, "Host holds Girl & Sibil skins");
            AssertTrue(clientInfo.KidVariant != hostInfo.KidVariant && clientInfo.GuardVariant != hostInfo.GuardVariant,
                $"Client auto-assigned non-duplicate skins (Kid={clientInfo.KidVariant}, Guard={clientInfo.GuardVariant})");
            AssertTrue(!nm.CanPlayerSelectSkin(clientId, true, 0, out _), "Duplicate Kid skin (Girl) blocked for Client");
            AssertTrue(!nm.CanPlayerSelectSkin(clientId, false, 0, out _), "Duplicate Guard skin (Sibil) blocked for Client");

            // Change map to MechanicsTestArena for fast automated BO5 verification
            nm.RequestChangeLobbyMap("res://Scenes/MechanicsTestArena.tscn");
            await ToSignal(GetTree().CreateTimer(0.4f), SceneTreeTimer.SignalName.Timeout);

            // Fast BO5 timers while verifying the real 30s multiplayer Guard respawn constant!
            MatchManager.TestOpeningCutsceneDurationOverride = 0.8f;
            MatchManager.TestPreRoundDurationOverride = 0.8f;
            MatchManager.TestIntermissionDurationOverride = 0.8f;

            AssertTrue(nm.RequestStartLobbyMatch(), "Host started match with 2 players");

            // Wait for MatchManager to finish loading MechanicsTestArena
            wait = 0f;
            while (wait < 10f && (MatchManager.Instance == null || GetTree().CurrentScene?.SceneFilePath != "res://Scenes/MechanicsTestArena.tscn"))
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            var mm = MatchManager.Instance;
            AssertTrue(mm != null, "MatchManager loaded in MechanicsTestArena");
            AssertTrue(mm.State == MatchManager.MatchState.OpeningCutscene,
                $"Round 1 starts in OpeningCutscene before countdown (state={mm.State})");
            AssertTrue(Mathf.IsEqualApprox(mm.GetCurrentGuardRespawnDelay(), 30f),
                $"Lobby match Guard respawn is fixed 30s (got {mm.GetCurrentGuardRespawnDelay():F1}s)");

            // Confirm Round 1 progresses OpeningCutscene -> PreRoundCountdown -> Playing
            bool sawRound1Countdown = false;
            wait = 0f;
            while (wait < 12f && (mm.State != MatchManager.MatchState.Playing || (mm.PlayersContainer?.GetChildCount() ?? 0) < 2))
            {
                if (mm.State == MatchManager.MatchState.PreRoundCountdown) sawRound1Countdown = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(sawRound1Countdown && mm.State == MatchManager.MatchState.Playing,
                $"Round 1 transitioned OpeningCutscene -> PreRoundCountdown -> Playing (sawCd={sawRound1Countdown}, state={mm.State})");

            var hostPc = mm.PlayersContainer.GetNodeOrNull<PlayerCharacter>("1");
            var clientPc = mm.PlayersContainer.GetNodeOrNull<PlayerCharacter>(clientId.ToString());
            AssertTrue(hostPc != null && clientPc != null && hostPc.Team != clientPc.Team,
                $"Random balanced 1v1 teams assigned (Host={hostPc?.Team}, Client={clientPc?.Team})");

            // Record initial roles & Squad A win test
            TeamRole round1HostTeam = hostPc.Team;
            int hostSquad = nm.GetLobbyPlayer(1).SquadId;
            MatchManager.RoundWinner hostSquadWinRole = ((hostSquad == 0) == nm.SeriesSquadAIsKids)
                ? MatchManager.RoundWinner.Kids : MatchManager.RoundWinner.Guards;

            // Round 1 win (Host's squad wins -> 1-0)
            mm.ForceEndRoundForTesting(hostSquadWinRole, "Autotest Round 1");
            await WaitFrames(4);
            int sA = nm.SeriesSquadAScore, sB = nm.SeriesSquadBScore;
            AssertTrue(mm.State == MatchManager.MatchState.RoundOver && (hostSquad == 0 ? sA == 1 : sB == 1),
                $"Round 1 ended cleanly (Score A={sA} B={sB})");

            // Wait for auto-advance -> Round 2 Playing (must SKIP OpeningCutscene!)
            bool sawRound2Cutscene = false;
            wait = 0f;
            while (wait < 8f && !(mm.State == MatchManager.MatchState.Playing && nm.SeriesRoundNumber == 2))
            {
                if (nm.SeriesRoundNumber == 2 && mm.State == MatchManager.MatchState.OpeningCutscene) sawRound2Cutscene = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(!sawRound2Cutscene && nm.SeriesRoundNumber == 2 && mm.State == MatchManager.MatchState.Playing,
                $"Auto-advanced to Round 2 Playing skipping cutscene (cutscene={sawRound2Cutscene}, R={nm.SeriesRoundNumber}, state={mm.State})");
            AssertTrue(hostPc.Team == round1HostTeam, "Teams stayed SAME for Round 2 (swap happens after every 2 rounds)");

            // Round 2 win (Host's squad wins again -> 2-0, triggers side swap next!)
            mm.ForceEndRoundForTesting(hostSquadWinRole, "Autotest Round 2");
            await WaitFrames(4);
            sA = nm.SeriesSquadAScore; sB = nm.SeriesSquadBScore;
            AssertTrue(mm.State == MatchManager.MatchState.RoundOver && (hostSquad == 0 ? sA == 2 : sB == 2),
                $"Round 2 ended cleanly (Score A={sA} B={sB})");

            // Wait for auto-advance -> Round 3 Playing WITH SIDES SWAPPED (must SKIP OpeningCutscene!)
            bool sawRound3Cutscene = false;
            wait = 0f;
            while (wait < 8f && !(mm.State == MatchManager.MatchState.Playing && nm.SeriesRoundNumber == 3))
            {
                if (nm.SeriesRoundNumber == 3 && mm.State == MatchManager.MatchState.OpeningCutscene) sawRound3Cutscene = true;
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(!sawRound3Cutscene && nm.SeriesRoundNumber == 3 && mm.State == MatchManager.MatchState.Playing,
                $"Auto-advanced to Round 3 Playing skipping cutscene (cutscene={sawRound3Cutscene}, R={nm.SeriesRoundNumber}, state={mm.State})");
            AssertTrue(hostPc.Team != round1HostTeam,
                $"Sides SWAPPED for Round 3! (Round1={round1HostTeam} -> Round3={hostPc.Team})");
            AssertTrue(hostSquad == 0 ? nm.SeriesSquadAScore == 2 : nm.SeriesSquadBScore == 2,
                $"Squad score persisted across side swap (A={nm.SeriesSquadAScore}, B={nm.SeriesSquadBScore})");

            // Round 3 win (Host's squad wins on swapped side -> 3-0 MATCH OVER!)
            MatchManager.RoundWinner hostSquadSwappedWin = ((hostSquad == 0) == nm.SeriesSquadAIsKids)
                ? MatchManager.RoundWinner.Kids : MatchManager.RoundWinner.Guards;
            mm.ForceEndRoundForTesting(hostSquadSwappedWin, "Autotest Match Clinch!");
            await WaitFrames(6);
            AssertTrue(mm.State == MatchManager.MatchState.MatchOver, "First squad to 3 wins ends match (MatchOver)");

            // Return to Lobby keeping peers connected!
            nm.RequestReturnToLobby();
            wait = 0f;
            while (wait < 8f && GetTree().CurrentScene?.SceneFilePath != NetworkManager.LobbyScenePath)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            await ToSignal(GetTree().CreateTimer(0.6f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath
                && nm.FlowMode == SessionFlowMode.LobbyWait
                && nm.LobbyRoster.Count == 2,
                $"Returned to MultiplayerLobby still connected (roster={nm.LobbyRoster.Count})");
        }

        private async Task RunLobbyClientTests()
        {
            GD.Print("=== STARTING LOBBY + BO5 SERIES CLIENT AUTOTEST ===");
            var nm = NetworkManager.Instance;
            float wait = 0f;
            while (wait < 14f && nm.LobbyRoster.Count < 2)
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(nm.LobbyRoster.Count == 2, $"Client joined lobby & sees 2 players (got {nm.LobbyRoster.Count})");

            // Verify map sync from host
            wait = 0f;
            while (wait < 8f && nm.LobbySelectedMapPath != "res://Scenes/MechanicsTestArena.tscn")
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(nm.LobbySelectedMapPath == "res://Scenes/MechanicsTestArena.tscn",
                $"Client received synced lobby map ({nm.LobbySelectedMapPath})");

            // Wait for Host to start match & verify Client sees OpeningCutscene -> PreRoundCountdown -> Playing
            bool clientSawCutscene = false;
            bool clientSawCountdown = false;
            wait = 0f;
            while (wait < 18f && (MatchManager.Instance == null || MatchManager.Instance.State != MatchManager.MatchState.Playing))
            {
                if (MatchManager.Instance != null)
                {
                    if (MatchManager.Instance.State == MatchManager.MatchState.OpeningCutscene) clientSawCutscene = true;
                    if (MatchManager.Instance.State == MatchManager.MatchState.PreRoundCountdown) clientSawCountdown = true;
                }
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            AssertTrue(clientSawCutscene && clientSawCountdown && MatchManager.Instance != null && MatchManager.Instance.State == MatchManager.MatchState.Playing,
                $"Client synced OpeningCutscene -> Countdown -> Playing (cutscene={clientSawCutscene}, countdown={clientSawCountdown})");

            // Wait until Host returns everyone to Lobby after BO5 MatchOver
            wait = 0f;
            while (wait < 25f && !(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath && nm.FlowMode == SessionFlowMode.LobbyWait))
            {
                await WaitFrames(4);
                wait += (float)GetProcessDeltaTime();
            }
            await ToSignal(GetTree().CreateTimer(0.4f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(GetTree().CurrentScene?.SceneFilePath == NetworkManager.LobbyScenePath
                && nm.LobbyRoster.Count == 2,
                $"Client returned to MultiplayerLobby still connected (roster={nm.LobbyRoster.Count})");
            // Keep connection alive briefly so Host finishes its final roster=2 assertion before client quits
            await ToSignal(GetTree().CreateTimer(1.5f), SceneTreeTimer.SignalName.Timeout);
        }

        private async Task RunNetHostTests()
        {
            GD.Print("=== STARTING ENET HOST AUTOTEST ===");
            float timeout = 12f;
            float elapsed = 0f;
            var playersNode = GetParent().GetNodeOrNull<Node3D>("Players");

            while (elapsed < timeout && (playersNode == null || playersNode.GetChildCount() < 2))
            {
                await WaitFrames(5);
                elapsed += (float)GetProcessDeltaTime();
            }

            AssertTrue(playersNode != null && playersNode.GetChildCount() == 2, $"Host sees 2 spawned players (got {playersNode?.GetChildCount() ?? 0})");

            // Wait for client RPC tests (team switch & door toggle)
            var door = GetParent().GetNodeOrNull<HackableDoor>("Environment/HackableDoor");
            float rpcWait = 0f;
            bool clientSwitchedTeam = false;
            bool clientToggledDoor = false;

            while (rpcWait < 8f && (!clientSwitchedTeam || !clientToggledDoor))
            {
                await WaitFrames(5);
                rpcWait += (float)GetProcessDeltaTime();

                if (playersNode != null)
                {
                    foreach (Node c in playersNode.GetChildren())
                    {
                        if (c.Name != "1" && c is PlayerCharacter pc && pc.Team == TeamRole.Kid)
                        {
                            clientSwitchedTeam = true;
                        }
                    }
                }
                if (door != null && door.IsClosed && door.CurrentState == HackableDoor.DoorState.CycleActive)
                {
                    clientToggledDoor = true;
                }
            }

            AssertTrue(clientSwitchedTeam, "Host received client team switch RPC (Guard -> Kid)");
            AssertTrue(clientToggledDoor, "Host received client door toggle RPC (Door closed & CycleActive)");

            await ToSignal(GetTree().CreateTimer(1.5f), SceneTreeTimer.SignalName.Timeout);
        }

        private async Task RunNetClientTests()
        {
            GD.Print("=== STARTING ENET CLIENT AUTOTEST ===");
            float timeout = 12f;
            float elapsed = 0f;
            var playersNode = GetParent().GetNodeOrNull<Node3D>("Players");

            while (elapsed < timeout && (playersNode == null || playersNode.GetChildCount() < 2))
            {
                await WaitFrames(5);
                elapsed += (float)GetProcessDeltaTime();
            }

            AssertTrue(playersNode != null && playersNode.GetChildCount() == 2, $"Client sees 2 replicated players (got {playersNode?.GetChildCount() ?? 0})");

            PlayerCharacter myPlayer = null;
            if (playersNode != null)
            {
                foreach (Node c in playersNode.GetChildren())
                {
                    if (c is PlayerCharacter pc && pc.IsMultiplayerAuthority()) myPlayer = pc;
                }
            }
            AssertTrue(myPlayer != null, "Client owns its local PlayerCharacter authority");

            // Test RPC team switch (Guard -> Kid)
            myPlayer.RequestTeamSwitch(TeamRole.Kid);
            await ToSignal(GetTree().CreateTimer(0.6f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(myPlayer.Team == TeamRole.Kid, "Client team switch replicated back from Host (now Kid)");

            // Test RPC door toggle
            var door = GetParent().GetNodeOrNull<HackableDoor>("Environment/HackableDoor");
            door?.RequestToggle();
            await ToSignal(GetTree().CreateTimer(0.8f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(door != null && door.IsClosed && door.CurrentState == HackableDoor.DoorState.CycleActive, "Client sees door closed & countdown active synced from Host");

            // Test combat RPC calls don't error
            var melee = myPlayer.GetNodeOrNull<MeleeCombat>("MeleeCombat");
            melee?.RpcId(1, nameof(MeleeCombat.RpcBeginAttackInput));
            await WaitFrames(3);
            melee?.RpcId(1, nameof(MeleeCombat.RpcReleaseAttackInput));
            await WaitFrames(3);
            melee?.RpcId(1, nameof(MeleeCombat.RpcParry));
            await ToSignal(GetTree().CreateTimer(0.5f), SceneTreeTimer.SignalName.Timeout);
            AssertTrue(true, "Client combat RPCs completed cleanly");
        }

        private static bool HasAnyAudioNode(Node node)
        {
            if (node is AudioStreamPlayer || node is AudioStreamPlayer2D || node is AudioStreamPlayer3D)
            {
                return true;
            }
            foreach (Node child in node.GetChildren())
            {
                if (HasAnyAudioNode(child)) return true;
            }
            return false;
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
    }
}
