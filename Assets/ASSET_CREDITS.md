# CerealKiller — Curated CC0 Asset Credits

All 3D models, character animations, and PBR textures in `Assets/Models/`, `Assets/Textures/`, and `Assets/Materials/` are **CC0 1.0 Universal (Public Domain)** — free for commercial and non-commercial use with no attribution required (credited below for transparency and good hygiene).

**Zero audio assets** are included in this project.

---

## 1. Rigged Humanoid Character Dummy & 46 Animations (Blender-Editable, Ragdoll-Ready)

| File | Source | License | Details |
|------|--------|---------|---------|
| `res://Assets/Models/Characters/Humanoid/AnimationLibrary_Godot_Standard.gltf` (+ `.bin`, `LICENSE_CC0.txt`) | [Quaternius Universal Animation Library](https://quaternius.itch.io/universal-animation-library) via [J-Ponzo/gltf-universal-animation-library](https://github.com/J-Ponzo/gltf-universal-animation-library) | **CC0 1.0** | Anatomically proportioned faceless mannequin mesh (`Mannequin`) with **53-bone humanoid skeleton** (head, neck, shoulders, arms, hands, all 5 fingers, spine, hips, legs, feet, toes) and **46 built-in animations**. |

- **Guard scale:** `~1.12` (≈2.05 m)  |  **Kid scale:** `~0.79` (≈1.45 m)
- **Godot 4.7 ragdoll:** Select `Skeleton3D` → **Create Physical Skeleton** to add a `PhysicalBoneSimulator3D`.

---

## 2. Colorful Stylized Factory & Prop Packs (Active In-Game Theme — CC0 1.0)

### Kenney Conveyor Kit (`res://Assets/Models/Stylized/Conveyor/`)
- Source: [Kenney Conveyor Kit](https://kenney.nl/assets/conveyor-kit) (GLB mirror: [BloggingWithJan/3D-Task-Factory](https://github.com/BloggingWithJan/3D-Task-Factory)) — **CC0 1.0**
- 17 modular factory production line GLBs: `conveyor-long-stripe-sides`, `conveyor-bars-stripe-side`, `cover-stripe-hopper`, `cover-stripe-window`, `robot-arm-a`, `robot-arm-b`, `scanner-high`, `scanner-low`, `door-wide-closed`, `structure-doorway-wide`, `structure-yellow-tall`, `structure-yellow-high`, `structure-window-wide`, `box-large`, `box-wide`, `box-small`, `arrow`.

### KayKit Stylized CC0 Packs (`res://Assets/Models/Stylized/`)
- **Restaurant Bits** ([GitHub](https://github.com/KayKit-Game-Assets/KayKit-Restaurant-Bits-1.0)) — `kitchentable_A_large_decorated`, `kitchencounter_straight_A_decorated`, `fridge_A_decorated`, `oven`, `extractorhood`, `pot_large`, `bowl`, `bowl_small`, `jar_A/B/C_large`, `crate`, `crate_lid`, `shelf_papertowel_decorated`, `table_round_A_decorated`, `chair_stool`
- **Furniture Bits** ([GitHub](https://github.com/KayKit-Game-Assets/KayKit-Furniture-Bits-1.0)) — `table_medium_long`, `cabinet_medium_decorated`, `shelf_B_large_decorated`, `chair_A`, `chair_C`, `couch_pillows`, `rug_rectangle_stripes_A`, `rug_oval_A`, `lamp_standing`, `lamp_table`, `cactus_medium_A`, `cactus_small_A`, `pictureframe_large_A/B`, `book_set`
- **Prototype Bits** ([GitHub](https://github.com/KayKit-Game-Assets/KayKit-Prototype-Bits-1.0)) — `Barrel_A/B`, `Box_A/B`, `Pallet_Small_Decorated_A/B`, `target_stand_A_Decorated`, `target_wall_large_A`, `Coin_A`
- **Space Base Bits** ([GitHub](https://github.com/KayKit-Game-Assets/KayKit-Space-Base-Bits-1.0)) — `cargo_A/B_stacked`, `containers_A/B`, `lights`

### ambientCG Vibrant PBR Materials (`res://Assets/Textures/Colorful/` & `res://Assets/Materials/Colorful/`)
- Source: [ambientCG](https://ambientcg.com/) — **CC0 1.0** (1K JPG maps)
- `Terrazzo013` → `ColorfulFloor_CerealTerrazzo.tres`
- `Tiles139` → `ColorfulFloor_CheckeredGuard.tres`
- `Tiles132A` → `ColorfulWall_SkyTiles.tres`
- `PaintedPlaster017` → `ColorfulWall_ButterCream.tres`, `ColorfulWall_MintPop.tres`, `ColorfulWall_CoralStripe.tres`, `ColorfulCeiling_SkyCream.tres`
- `Sign031A` → `ColorfulTrim_HazardYellow.tres`
- `Plastic015A` → `ColorfulPlastic_Blue.tres`
- `Plastic017A` → `ColorfulPlastic_Mint.tres`
- `Plastic013A` → `ColorfulPlastic_Yellow.tres`, `ColorfulPlastic_Berry.tres`

---

## 3. Earlier Realistic Factory Library (Retained — Poly Haven CC0 1.0)
All 39 Poly Haven 1K glTF props remain in `res://Assets/Models/Factory/` (several such as `security_camera_01`, `television_02`, `classic_laptop`, `WetFloorSign_01`, `korean_fire_extinguisher_01`, `fire_alarm`, `rubber_duck_toy`, `gamepad`, `football`, `baseball_01`, `baseball_bat` are actively used in-game!) and the 8 industrial PBR sets remain in `res://Assets/Textures/Factory/` & `res://Assets/Materials/Factory/`.
Open `res://Scenes/AssetShowcase.tscn` to browse the Poly Haven library.

---

## 4. Additional Stylized Packs & Character Model (Added 2026-12-28)

### Custom Character Model (`res://Assets/Models/Characters/Girl.glb`)
- Provided directly by the team animator with embedded animations: `Jog`, `Sneak`, `Sneak2`, `Sprint` (plus bind pose `T`).
- Wired into `res://Scenes/DummyGirlPrefab.tscn` (`DummyKidHidePatrol` in `MechanicsTestArena.tscn`) cycling through all four locomotion clips.

### Mint.gg (`res://Assets/Models/Stylized/MintGG/`)
- Source: [Mint.gg — Tall Wooden Side Table](https://mint.gg/free-3d-models/tall-wooden-side-table)
- `tall-wooden-side-table.glb`

### Grab3D — Cozy Factory Automation Kit (`res://Assets/Models/Stylized/Grab3D_CozyFactory/`)
- Source: [Grab3D Cozy Factory Automation](https://grab3d.com/kits/cozy-factory-automation/)
- 30 stylized factory automation GLBs (packers, sorters, conveyors, silos, robot arms, status light towers, pallets, tanks, booths).

### Grab3D — Cozy Industrial Kit (`res://Assets/Models/Stylized/Grab3D_CozyIndustrial/`)
- Source: [Grab3D Cozy Industrial](https://grab3d.com/kits/cozy-industrial/)
- 37 stylized industrial GLBs (control panels, boilers, barrels, storage boxes, pipes, cranes, electrical cabinets, catwalks, stairs).

### Poly.pizza — Building Kit (`res://Assets/Models/Stylized/PolyPizza_BuildingKit/`)
- Source: [Poly.pizza Building Kit](https://poly.pizza/bundle/Building-Kit-HMVCsp80XU) by **Kenney** — **CC0 1.0**
- 79 modular low-poly building GLBs (walls, roofs, windows, doors, overhangs, gutters).

### Sketchfab Cereal Boxes (Manual Download — Login Required)
- `res://Assets/Models/Stylized/CerealBoxes/README.txt` lists the two CC Attribution Sketchfab cereal box links for manual download (Sketchfab anonymous API returns HTTP 401):
  - [Cornflakes](https://sketchfab.com/3d-models/cornflakes-0c30ec1902474589a486c2826f6773b2) (CC BY 4.0)
  - [Cereal Box Game Prop](https://sketchfab.com/3d-models/cereal-box-game-prop-6067b40cce464a149cf80ab695287a21) (CC BY 4.0)

---

## 5. Additional Props & Audio (Added 2026-12-29)

### Mint.gg — Cafe Bistro Table
- `res://Assets/Models/Stylized/MintGG/cafe-bistro-table.glb` — [Mint.gg Cafe Bistro Table](https://mint.gg/free-3d-models/cafe-bistro-table)

### Active Cereal Box Prop
- `res://Assets/Models/Stylized/CerealBoxes/cereal_box_game_prop.glb` — Sketchfab [Cereal Box Game Prop](https://sketchfab.com/3d-models/cereal-box-game-prop-6067b40cce464a149cf80ab695287a21) (**CC BY 4.0** — credit original author)

### Footsteps & Jump/Land Audio (`res://Assets/Audio/Footsteps/`)
- **CC0 1.0** — [OpenGameArt: Footsteps (Leather, Cloth, Armor)](https://opengameart.org/content/footsteps-leather-cloth-armor) (`step_lth*` → `walk_01..04.ogg` & `land.ogg`, `step_metal*` → `run_01..04.ogg`, `step_cloth*` → `crouch_01..02.ogg` & `jump.ogg`).

### Factory Ambient Audio (`res://Assets/Audio/Ambient/`)
- `factory_generator_loop.mp3` — **CC0 1.0** — [OpenGameArt: Generator (loop)](https://opengameart.org/content/generator-loop)
- `factory_machinery_loop.wav` — **CC0 1.0** — [OpenGameArt: Steamboat Engine Sound](https://opengameart.org/content/steamboat-engine-sound)
- `factory_phase2.ogg` — **CC0 1.0** — [OpenGameArt: Factory Ambiance](https://opengameart.org/content/factory-ambiance)
- `factory_shutdown.wav` & `Candidates/ambient_machine1.wav`, `ambient_machine2.wav`, `fan_1.wav`, `Electric noise.wav` — **CC-BY** — [OpenGameArt: 12 Ambient Machine Sounds](https://opengameart.org/content/12-ambient-machine-sounds) (credit original author)
- `Candidates/dark_factory.ogg` — **CC-BY** — [OpenGameArt: Dark Factory](https://opengameart.org/content/dark-factory) (credit original author)

---

## 6. Gameplay SFX & Staircase Footsteps (Added 2026-12-29)

All gameplay SFX are **free CC0 / CC-BY** assets (no copyrighted Valve/Deadlock files).

| File | Purpose | Source | License |
|------|---------|--------|---------|
| `Assets/Audio/SFX/smoke_hiss_loop.wav` | HideSpot looping steam/smoke hiss | [OpenGameArt: Steam Release Sounds](https://opengameart.org/content/steam-release-sounds) | **CC0 1.0** |
| `Assets/Audio/SFX/cereal_hit_01..02.ogg` | Lightweight cardboard cereal box impact | [OpenGameArt: Kenney 50 RPG Sound Effects](https://opengameart.org/content/50-rpg-sound-effects) (`bookPlace1`, `bookPlace2`) | **CC0 1.0** |
| `Assets/Audio/SFX/flashlight_toggle.ogg` | Guard flashlight `[T]` click | [OpenGameArt: 100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) (`switch_01`) | **CC0 1.0** |
| `Assets/Audio/SFX/door_open.ogg`, `door_close.ogg` | Big factory door open/close | [OpenGameArt: 100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) | **CC0 1.0** |
| `Assets/Audio/SFX/terminal_enter.ogg`, `terminal_exit.ogg` | Security terminal enter/exit | [OpenGameArt: 50 CC0 Sci-Fi SFX](https://opengameart.org/content/50-cc0-sci-fi-sfx) | **CC0 1.0** |
| `Assets/Audio/Footsteps/stair_01..04.ogg` | Staircase footsteps | [OpenGameArt: Footsteps on Different Surfaces](https://opengameart.org/content/footsteps-on-different-surfaces) (`wood/0..3`) | **CC-BY 3.0** |
| `Assets/Audio/SFX/combat_light_hit.ogg` | Light melee hit | [OpenGameArt: Punch, Slap, n' Kick](https://opengameart.org/content/punch-slap-n-kick) (CGEffex, Freesound #98341) | **CC-BY 3.0** |
| `Assets/Audio/SFX/combat_heavy_windup.ogg` | Heavy attack wind-up charge | [OpenGameArt: 50 CC0 Sci-Fi SFX](https://opengameart.org/content/50-cc0-sci-fi-sfx) (`misc_05`) | **CC0 1.0** |
| `Assets/Audio/SFX/combat_heavy_swing.wav` | Heavy attack whoosh | [OpenGameArt: Swishes Sound Pack](https://opengameart.org/content/swishes-sound-pack) (`swish-9`) | **CC0 1.0** |
| `Assets/Audio/SFX/combat_heavy_hit.ogg` | Heavy melee hit | [OpenGameArt: 100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) (`slam_01`) | **CC0 1.0** |
| `Assets/Audio/SFX/combat_parry_use.ogg` | Parry stance activation `[F]` (non-sword shield thump) | [OpenGameArt: 10 Impact/Shield Blocks](https://opengameart.org/content/10-impactshield-blocks) (`impact.2`) | **CC0 1.0** |
| `Assets/Audio/SFX/combat_parry_success.wav` | Successful parry bell chime (non-sword) | [OpenGameArt: Bell Dings/Chimes](https://opengameart.org/content/bell-dingschimes) (`bell_ding1`) | **CC0 1.0** |

---

## 7. Team Character Models (Added 2026-12-30)

Provided directly by the team artist in `res://Assets/Models/Characters/`:
- `Girl.glb` (updated from `Girl (2).glb`) — 12 clips: `Idle`, `Jog`, `Sprint`, `Jump`, `Sneak`, `Sneak2`, `SneakIdle`, `Punch`, `Kick`, `Parry`, `Cereal grab`, `T`
- `Boy.glb` — 12 clips: `Idle`, `Jog`, `Sprint`, `Jump`, `Sneak`, `Sneak2`, `SneakIdle`, `Punch`, `Kick`, `Parry`, `Cereal grab`, `T`
- `Sibil.glb` — 7 clips: `Damaged`, `Jog`, `Jump`, `Parry`, `Punch`, `Sprint`, `T` (+ procedural relaxed Guard `Idle`)
- `Abroo.glb` — 7 clips: `Damaged`, `Jog`, `Jump`, `Parry`, `Punch`, `Sprint`, `T` (+ procedural relaxed Guard `Idle`)
