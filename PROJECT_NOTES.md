# CerealKiller — Project Notes & Living Design Reference

> **Engine:** Godot 4.7 (Forward+, D3D12, Jolt Physics) · C# / .NET 10  
> **Networking:** Godot Built-in High-Level Multiplayer (`ENetMultiplayerPeer` + `[Rpc]` + `MultiplayerSynchronizer`)  
> **Genre:** 2v2 Asymmetric Stealth-Action Escape Advergame  
> **Brand / Artifact:** **CerealKiller** (the irresistible cereal box)

---

## 1. High-Concept Premise

**CerealKiller** is an advergame set in a world where *CerealKiller* cereal is so absurdly delicious that kids break into factories to steal the last remaining boxes for themselves—and factory security guards have to catch and stop these little creatures before they escape.

- **Match Format:** **2 Kids vs. 2 Guards**
- **Kids' Goal:** Grab the CerealKiller box at spawn and escape through the **EXIT**.
- **Guards' Goal:** Hunt down and kill the Kid carrying the cereal (killing the carrier immediately transfers/secures the cereal and **ends the round**), or eliminate both Kids.

---

## 2. Asymmetric Roles & Stats

| Attribute | Kids (×2) | Guards (×2) |
|---|---|---|
| **Size / Hitbox** | Smaller (fit through tight vents & shortcuts) | Larger (standard hallway clearance) |
| **Max Health** | Lower (e.g., 80 HP) — no regen, no resistances | Higher (e.g., 140 HP) — no regen, no resistances |
| **Base Move Speed** | Slower than Guards | Faster than Kids |
| **Stamina Pool** | Higher stamina (sprint/jump endurance) | Lower stamina |
| **Heavy Melee Damage** | Lower (e.g., 25 dmg) | Higher (e.g., 45 dmg) |
| **Respawns** | **None** (permadeath for the round) | **Unlimited**, with respawn timer that **grows longer as elapsed match time increases** |
| **Vision (Phase 1 Dark)** | Enhanced **Night Vision** | Low visibility (must rely on audio, cameras & detectors) |
| **Special Advantages** | Hide spots, tight crawlspaces, **player stacking/boosting** to reach high ledges, room-to-room Cereal Transporters | Security Control Room (camera feeds, motion/sound detectors, remote door locks) |

---

## 3. Core Gameplay Mechanics

### 3.1 Movement & Sound Propagation
- **States:** Walk, Run/Sprint (consumes stamina), Crouch, Jump.
- **Layered Sound Levels:** Every movement action emits sound with distinct volume/audible radius (Crouch = quietest/stealthy, Walk = moderate footsteps, Sprint & Jump/Landing = loud and carries far). Sound is a primary tracking tool for Guards during Phase 1 darkness.
- **Kid Stacking / Boosting:** Kids can jump onto and stand on top of each other to reach elevated ledges, upper balconies, or shortcut vents unreachable solo.

### 3.2 Melee & Parry Combat (Deadlock-Inspired)
Researched and modeled directly after *Deadlock*'s high-stakes melee-vs-parry mind games:
- **Heavy Melee Attack:**
  - Initiates a telegraphed **wind-up** before the strike lands.
  - While winding up, the attacker can continuously **aim/rotate**; the active hitbox is a **forward cone** projecting from the attacker's facing direction.
  - Guards deal noticeably higher melee damage than Kids.
  - Guards must also use melee strikes on **Hide Spots** to check for and flush out/hit hidden Kids.
- **Parry System (Both Teams):**
  - Pressing Parry opens a brief active defensive window (~0.8–1.0s).
  - If an enemy's melee cone connects into a facing active parry, damage is completely negated and the attacker is **stunned** (~2.0–3.0s), opening them up for a punish or getaway.
  - **Anti-Spam Asymmetric Cooldown:** Following *Deadlock*'s risk-reward structure, a **whiffed/failed parry incurs a harsh cooldown penalty** (~4.5s) while a successful parry has a short cooldown—making panic parries punishable and preventing spam.
- **Parry Baiting & Feints (Turn-Away / Flick):**
  - Just like *Deadlock*, an attacker can begin a Heavy Melee wind-up staring straight at an opponent to trigger a knee-jerk parry, then **flick/turn their aim away** right before the strike fires so the cone intentionally whiffs past the defender.
  - The defender's parry misses empty air and locks onto the long failed-parry cooldown, leaving them defenseless against the real follow-up strike.
- **Health System:** Simple HP pool with no regeneration and no damage resistances, visible to both teams via clean HUD and/or overhead indicators.

### 3.3 Cereal Throwing, Passing & Interception
- **Hold-to-Charge Analog Throw:** Holding the throw button charges launch power (distance) like cooking/charging a grenade.
- **Power-Coupled Vertical Aiming:** Vertical launch pitch/arc automatically scales with throw charge duration (tap = short low toss/drop; full hold = high, long-distance arc).
- **Live Trajectory UI:** Real-time parabolic trajectory preview + charge meter so passes feel crisp and readable.
- **Tactical Passing & Mid-Air Interception:**
  - Kids can pass the CerealKiller box to a teammate across corridors/levels or drop it on the floor for pickup.
  - Because the box travels as a live physical projectile, a **Guard positioned between two Kids can catch/intercept it mid-air**.
- **Instant Round-End Capture:** If a Guard kills a Kid while that Kid is holding the cereal, the Guard automatically claims it and the round immediately ends in a Guard victory.

---

## 4. Map Layout, Interactables & Lighting Progression

See [MapDesign.md](file:///c:/Advergame/MapDesign.md) for the detailed spatial breakdown.

- **Two Starting Areas:**
  - **Security Control Room (Guards):** 1–2 rooms featuring the Control Panel to cycle **Security Cameras**, monitor **Detectors**, and remotely **Lock Doors**.
  - **Cereal Vault / Line (Kids):** Kids spawn right next to the CerealKiller box and grab it immediately to begin escaping.
- **Kids' Escape Route:** Small hallways → **Main Room A** (split into two halves by a central wall/machinery) & **Main Room B** (two vertical levels connected by stairs + stackable shortcuts) → final hallways → **EXIT**.
- **Interactables:**
  - **Hide Spots:** Conceal Kids completely from sight; Guards must melee them to verify/hit inside.
  - **Cereal Transporters:** One in each main room; placing/throwing the cereal inside sends it to the other main room after a short transit delay for a teammate to grab.
  - **Controllable Doors:** Remotely closed by Guards for a fixed duration, followed by a re-close cooldown. Visual status lights: **Red** while sealed → switches to **Yellow** when close to reopening (plus clear cooldown feedback before it can be closed again).
- **Elapsed-Time Lighting Progression (No Hard Countdown Loss):**
  - Instead of a countdown timer ending the round, an **elapsed time counter** tracks match duration with a clear UI gauge showing the lighting shift:
    - **Phase 1 (Low Light):** Dim, scarce lighting; Kids have night vision advantage while Guards struggle to see.
    - **Phase 2 (Lights On):** Factory lights power on fully, exposing hallways and raising danger for Kids—balanced by Guard respawn timers growing progressively longer as the match continues.

---

## 5. UI Design Goals

Simple, uncluttered HUD that surfaces every critical gameplay state at a glance:
- **Player HUD:** Health bar/numeric readout, Stamina bar, Parry state/cooldown indicator, Heavy Melee charge/wind-up & Stun state cues, Throw charge meter + 3D arc preview.
- **Match HUD:** Elapsed match timer (`MM:SS`) + Lighting Phase progress/warning bar, Team status (Kids alive, Guard respawn timers), Cereal carrier status.
- **World / Diegetic UI:** Overhead health bars (visible to both teams), Door Red/Yellow status lights, Security Terminal camera feed overlay + detector pings + door lock cooldowns.

---

## 6. Scene Audit & Repository Architecture

Cleaned up from the legacy *Blackout / Project Crackheads* template (removed `Nebula`, `BrokenSigil`, `BrokenProjectiles`, `Crosshair`, 24 broken prefabs, 8 broken scenes, gun/character models, and 295 MB of old builds).

### Active Scenes (`Scenes/`)
| Scene | Purpose | Status |
|---|---|---|
| `Scenes/MechanicsTestArena.tscn` | Main single-player sandbox with 3 Dummies, HideSpot, paired Transporters, SecurityCamera → HackableDoor, SecurityTerminal | Verified (`LinkedDoor` wired) |
| `Scenes/PlayerPrefab.tscn` | First-person player controller, HUD, Health, MeleeCombat, ThrowingSystem, `MultiplayerSynchronizer` | Verified (fixed missing `SceneReplicationConfig` & offline authority parsing) |
| `Scenes/DummyPrefab.tscn` | Passive / Aggressive / Defensive AI test dummies with overhead HP & mode labels | Verified |
| `Scenes/CerealArtifact.tscn` | Physics-driven `RigidBody3D` CerealKiller box | Verified |
| `Scenes/HackableDoor.tscn` | Sliding security door triggered by cameras/terminals | Verified (needs Red→Yellow light & cooldown) |
| `Scenes/HideSpot.tscn` | Concealment trigger zone | Verified (needs melee-check flush logic) |
| `Scenes/SecurityCamera.tscn` | Auto-sweeping / manually pannable security camera + vision cone | Verified |
| `Scenes/SecurityTerminal.tscn` | Guard console to view camera feed and trigger doors | Verified |
| `Scenes/Transporter.tscn` | Paired room-to-room cereal chute with transit delay | Verified |
| `Scenes/MultiplayerLobbyUI.tscn` | Prototype ENet Host/Join UI for later multiplayer testing | Verified (WIP) |

### Reusable Utilities Kept from Template
- `Scripts/DotNet/Audio/` (`AudioCategory.cs`, `PlayerAudioController3D.cs`, `UiAudio.cs` — cleaned of Nebula deps)
- `Assets/SoundEffects/` (footstep variants `var1-7.mp3`, `landing.mp3`, `Death.mp3`, `headshot.mp3`, UI alerts/klaxon/stingers)
- `Assets/Materials/Prototype/`, `Assets/Textures/Prototyping/`, `Assets/Textures/UI/LEMONMILK-*.otf`
- `Scripts/Shaders/TeamOutline.gdshader` + `Resources/VFX/TeamOutlineMaterial.tres`, `ToonShader.gdshader`

---

## 7. Next Development Milestones (Iterative Build Plan)

1. **Movement & Audio Polish:** Team stat presets (Kid vs. Guard speed/stamina/size/HP), sound emission radii for crouch/walk/run/jump wired to `PlayerAudioController3D`, and Kid-on-Kid stacking/boosting.
2. **Deadlock-Style Melee & Parry Tuning:** True cone-shaped hitbox aiming during wind-up, asymmetric parry cooldowns (short on success / long penalty on whiff), overhead HP + combat state UI, and HideSpot melee-check interaction.
3. **Cereal Carrying, Throwing & Interception:** Pickup/carry state, mid-air interception hitbox, guard kill-carrier instant round end, and charge HUD indicator.
4. **Security & Lighting Systems:** Door Red→Yellow warning light + re-close cooldown, motion/sound Detectors on the Security Panel, elapsed-time counter + Phase 1 → Phase 2 lighting shift + scaling Guard respawn timer.
5. **Factory Map Blockout & ENet Multiplayer:** Build the full 2-room factory layout with vents/stairs/hide spots/transporters, integrate `SimpleNetworkManager`, and playtest 2v2 over LAN/online.
