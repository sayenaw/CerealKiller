# CerealKiller — Main Level Building Guide

Open **`res://Scenes/MainFactoryLevel.tscn`** in Godot 4.7 to design the full CerealKiller factory map. Everything is pre-wired with **no Global Illumination** (`SDFGI`, `SSIL`, `SSAO`, and `Glow` are all off) so lighting is fast, predictable, and easy to tune.

---

## 1. Test Your Map Immediately
1. Run the game (F5).
2. On the Main Menu, click **Main Factory** under **Pick your map**.
3. Click **Play Solo** (or **Co-op / Online Play** — clients automatically load the host's chosen map).
4. Press **Esc** anytime to switch between **Kids** and **Guards**, **Toggle Lights** (Phase 1 Dark ↔ Phase 2 Lights On), or **Restart Round**.

*(You can also press **F6** in Godot while `MainFactoryLevel.tscn` is open to run it directly.)*

---

## 2. Building Floors, Walls, Ceilings & Cutouts (`Geometry/LevelCSG`)
All structural geometry sits inside **`Geometry/LevelCSG`** (`CSGCombiner3D` with `use_collision = true` — Godot automatically builds collisions for everything inside it!).

- **Top surface of `Floor_Main`** is **`Y = 0.5`**. Place floor-standing objects, spawns, doors, and props at **`Y = 0.5`**.
- **Adding a wall:** Select any wall → press **Ctrl+D** → drag/resize with Godot's gizmos.
- **Cutting a doorway or Kid-only vent:**
  - Duplicate `DoorCutout_Example` (for a `4.2 × 3.2` security door) or `KidVentCutout_Example` (`1.2 × 1.55` — Kids at `1.45 m` fit through, Guards at `2.05 m` cannot!).
  - Make sure **`Operation = Subtraction`** in the Inspector.
  - Keep cutout boxes **below** the walls they cut in the Scene tree.
- **Ceiling shadow rule:** Keep **`Cast Shadow = Off`** on `Ceiling_Main` so `DirectionalLight3D` illuminates the factory cleanly without global illumination.
- **Materials:** Drag any `.tres` from `res://Assets/Materials/Colorful/` (or `Factory/`) straight onto any CSG box's **Material** slot.

---

## 3. Lighting (No Global Illumination)
All lights live under **`Lights/`**:
- **`Lights/DirectionalLight3D`** — overall twilight/daylight mood (automatically adjusted by `MatchManager`).
- **`Lights/Phase2FactoryLights`** — put all bright overhead factory `OmniLight3D` / `SpotLight3D` nodes here! `MatchManager` automatically keeps them **OFF (energy 0)** during Phase 1 Dark and smoothly fades them **ON** to your authored `Light Energy` when Phase 2 starts.
- **`Lights/NightAccentLights`** — stays ON during both phases (great for exit glows, guard desk lamps, and landmarks).

Tip: Use **Ctrl+D** on an existing `OmniLight3D`, position it under the ceiling, and tweak `Light Energy`, `Omni Range`, and `Light Color`. No lightmap baking required.

---

## 4. Spawn Points (`Spawns/`)
- Add as many **`KidSpawn1`, `KidSpawn2`, ...** and **`GuardSpawn1`, `GuardSpawn2`, ...** `Marker3D` nodes under `Spawns/` as you want — `MatchManager` automatically discovers every `KidSpawn*` and `GuardSpawn*` marker and distributes players across them!
- Move **`ArtifactSpawn`** to set where the single CerealKiller box starts each round (also update `CerealArtifact` to match if desired).

---

## 5. Doors, Multi-Camera Terminals, Transporters, Hide Spots & Exit (`Gameplay/`)
- **Hackable Doors:** Duplicate `HackableDoor1` (`res://Scenes/HackableDoor.tscn`), place at `Y = 0.5` inside a CSG doorway cutout.
- **Security Cameras:** Duplicate `SecurityCamera1` (`res://Scenes/SecurityCamera.tscn`), rotate to face the room, and assign **`Linked Door`** in the Inspector.
- **Multi-Camera Terminal:** Select `SecurityTerminal1` → assign **`Target Camera`** (Cam 1) and add more cameras into **`Extra Cameras`**!
  - In-game, Guards press **`[Tab]`** or **`[1]`–`[9]`** to cycle through all linked cameras.
  - Pressing **`[Q]`** or **`[LMB]`** toggles whichever door is linked to the **currently viewed** camera.
- **Transporters:** Place `TransporterA` and `TransporterB` (`res://Scenes/Transporter.tscn`), link each one's **`Target Transporter`** to the other.
- **Hide Spots:** Duplicate `HideSpot1` (`res://Scenes/HideSpot.tscn`) at `Y = 0.5` — Kids fade smoothly inside the smoke; melee flushes them out!
- **Exit Zone:** Move `ExitZone` (`res://Scenes/ExitZone.tscn`) to where Kids escape.

---

## 6. Decorating with Assets (`Props/` & `AssetPalette_CopyFromHere`)
- **Quick copy:** Outside the east wall (`X = 36`), **`AssetPalette_CopyFromHere`** has pre-scaled copies of popular stylized assets (conveyor, hopper, robot arm, kitchen table, fridge, crate, couch, shelf, barrel, box). Select one → **Ctrl+D** → move it into `Props/`.
- **Full library:** Drag any `.gltf` / `.glb` from `res://Assets/Models/Stylized/` (colorful Kenney & KayKit packs) or `res://Assets/Models/Factory/` (toys, retro TV, laptop, cameras, wet floor sign, fire extinguisher) straight into `Props/`.
- **Adding collisions to solid props:** Add a `StaticBody3D` + `CollisionShape3D` child under any big table, fridge, couch, or conveyor you want players to collide with (the `FactoryConveyorSegment.tscn` prefab already includes one).
- Remember to delete or hide `AssetPalette_CopyFromHere` whenever you finish decorating!

---

## 7. Quick Mechanics Recap (Match Rules)
- **Single Cereal Box:** Touching the box picks it up automatically.
- **Guard Pickup (10s Secure Timer):** If a Guard grabs a **dropped** box, a **10-second** countdown starts — shown cleanly below the stopwatch. If it hits `0`, **Guards win**!
  - Catching a **mid-air throw** is still an instant Guard interception win.
  - A Kid can knock the box loose from a Guard using a **Heavy Attack** or **Parry stun** (or by killing the Guard).
- **Elimination:** If **no Kids are alive**, the round ends immediately (**Guards win**). Killing the Kid carrying the box drops it so surviving Kids can still grab it!
