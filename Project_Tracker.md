# CerealKiller — Project Tracker

## Project Overview
- **Title / Advertised Brand:** **CerealKiller**
- **Genre:** 2v2 Asymmetric Multiplayer Stealth-Action Escape Advergame
- **Engine:** Godot 4.7 (C# / .NET 10, Built-in ENet Multiplayer)
- **Premise:** Two Kids break into a cereal factory to escape with the last remaining box of **CerealKiller** cereal while two Security Guards hunt them down.

## Completed Milestones
- [x] Full Game Design Capture & Deadlock Melee/Parry Mechanics Research
- [x] Template Cleanup (removed legacy Blackout assets, broken scenes/prefabs, and Nebula/BrokenSigil/BrokenProjectiles/Crosshair addons)
- [x] Rename & Configure Godot/.NET Project (`CerealKiller`) & Fix Scene/Script Audit Bugs
- [x] Updated Living Markdown Docs (`PROJECT_NOTES.md`, `MapDesign.md`, `Project_Tracker.md`, `README.md`)
- [x] Game Design Document (`GDD.pdf`) & Pitch Deck (`PitchDeck.pdf`)
- [x] Initial Prototype Sandbox (`MechanicsTestArena.tscn` with Passive/Aggressive/Defensive Dummies, Movement, Basic Melee/Parry, Charged Throw Arc, Transporter, HideSpot, SecurityCamera, SecurityTerminal, HackableDoor)

## Next Mechanics Milestones (Single-Player Dummy Testing First)
- [ ] **Role Presets & Movement Audio:** Kid vs. Guard stats (size, HP, speed, stamina, melee dmg), sound levels for crouch/walk/run/jump, and Kid-on-Kid stacking/boosting
- [ ] **Deadlock-Style Combat Refinement:** Aimable cone hitbox during wind-up, asymmetric parry cooldowns (short on success / long penalty on whiff), overhead health/state UI, HideSpot melee-check flush
- [ ] **Cereal Pickup, Carry & Interception:** Carrying state, ground pickup, mid-air Guard interception, Guard kill-carrier instant round end
- [ ] **Security & Lighting Systems:** Door Red→Yellow warning lights + re-close cooldown, Detectors on Security Panel, elapsed-time HUD counter + Phase 1/Phase 2 lighting switch + escalating Guard respawn cooldown
- [ ] **Full Factory Map Blockout & Animations:** Control Room, Cereal Vault, Small Hallways, Divided Machinery Room, Two-Level Room, Exit
- [ ] **ENet 2v2 Multiplayer Integration & Playtesting:** Sync all mechanics, lobby/team assignment, and online playtests
