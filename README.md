# CerealKiller

A **2v2 asymmetric stealth-action escape advergame** built in **Godot 4.7 (C# / .NET 10)**, advertising **CerealKiller**—a cereal so impossibly good that kids break into the factory to steal the last remaining boxes while security guards try to stop them.

## Core Pillars
- **2v2 Asymmetric Roles:** Nimble, smaller Kids (higher stamina, night vision in Phase 1, tight vents, hide spots, teammate stacking, permadeath) vs. stronger, faster Guards (higher HP & melee damage, unlimited respawns with scaling cooldown, security control room).
- **Deadlock-Style Melee & Parry Combat:** Telegraphed heavy melee wind-ups with aimable cone hitboxes, timed parries with stun punishes, asymmetric whiff-cooldown penalties, and flick/turn-away feints to bait enemy parries.
- **Analog Cereal Passing & Interception:** Hold-to-charge grenade-style throwing where vertical aim/arc scales with throw power, complete with trajectory preview and live mid-air interception by Guards.
- **Dynamic Lighting Progression:** Matches start in low-light (favoring Kids' night vision) and transition to full factory illumination over elapsed time (favoring Guards), paired with remotely lockable doors (Red → Yellow warning lights), security cameras, detectors, and room-to-room cereal transporters.

## Repository Structure
- `Scenes/` — Core Godot scenes (`MechanicsTestArena.tscn` is the main single-player sandbox with Passive, Aggressive, and Defensive dummies)
- `Scripts/DotNet/` — C# gameplay, combat, environment, audio, and ENet multiplayer scripts
- `Assets/` — Prototype textures/materials, placeholder models, sound effects, and UI fonts
- `GDD.pdf` — Game Design Document
- `PitchDeck.pdf` — Game Pitch Deck
- `PROJECT_NOTES.md` — Living architecture & design reference
- `MapDesign.md` — Factory layout, interactables & lighting phase spec
- `Project_Tracker.md` — Milestone checklist

## Getting Started
1. Open `project.godot` in **Godot 4.7 (.NET)**.
2. Build the C# solution (`dotnet build CerealKiller.csproj` or via Godot's Build button).
3. Run the main scene (`Scenes/MechanicsTestArena.tscn`) to test movement, melee/parry dummies, charged cereal throwing, hide spots, transporters, cameras, terminals, and lockable doors.

### Default Controls (Sandbox)
- `WASD` — Move | `Shift` — Sprint | `Ctrl` — Crouch | `Space` — Jump
- `Left Click` — Heavy Melee (wind-up + flick/turn to feint) | `F` — Parry
- `Right Click (Hold & Release)` — Charge & Throw Cereal Box
- `E` — Interact (Transporters / Security Terminal)
