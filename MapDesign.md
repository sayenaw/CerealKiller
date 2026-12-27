# CerealKiller — Map & Lighting Design

## 1. Lighting Progression System (Elapsed Time — No Hard Loss Timer)

Instead of a strict countdown timer that automatically ends the round, **CerealKiller** uses an **elapsed match timer** (`MM:SS`) paired with a **two-phase lighting progression** that dynamically shifts power between Kids and Guards. A clear HUD indicator tracks elapsed time and telegraphs the upcoming power-on transition.

### Phase 1: Blackout Infiltration (Low Light)
- **Atmosphere:** Scarce, dim industrial lighting; deep shadows along corridors; emergency red/yellow door indicator lights and subtle moonlight/skylights.
- **Kids' Advantage:** Enhanced **night vision**, smaller silhouette, and easy concealment in dark corners and vents.
- **Guards' Challenge:** Limited sightlines in the dark; must rely heavily on **footstep/jump audio**, **Security Cameras**, and **Detectors** from the Control Room to track movement.

### Phase 2: Full Factory Illumination (Lights On)
- **Trigger:** Occurs after a set elapsed duration (telegraphed in advance on the HUD lighting gauge, followed by alarm/flicker cues).
- **Atmosphere:** Bright industrial overhead lights power on across hallways and both main rooms.
- **Power Shift:** Kids lose their shadow/night-vision advantage and must rely on **physical Hide Spots**, tight vents, teamwork passes, and Transporters. Guards gain clear long-range sightlines, making open hallway passes much riskier to attempt (and easier to intercept mid-air).
- **Late-Game Balance:** As match elapsed time continues rising, **Guard respawn cooldowns progressively increase**, rewarding Kids who survive and outplay Guards in melee combat.

---

## 2. Spatial Flow (Kids' Perspective)

```
[ Guard Control Room(s) ] ───(Cameras, Detectors, Door Locks)───┐
                                                                ▼
[ Kid Spawn / Cereal Vault ] ─► [ Small Hallways ] ─► [ Main Room A: Divided Machinery ]
                                        │                        ▲  │
                                        │               (Transporter A <-> B)
                                        │                        │  ▼
                                        └──────────► [ Main Room B: Two-Level Stairs ]
                                                                 │
                                                                 ▼
                                                     [ Final Hallways & Doors ]
                                                                 │
                                                                 ▼
                                                             [ EXIT ]
```

---

## 3. Key Map Zones

1. **Security Control Room(s) (Guard Spawn):**
   - 1–2 interconnected security rooms housing the **Control Panel**.
   - Lets Guards cycle **Security Cameras**, monitor **Detectors** (motion/sound alerts), and remotely **close security doors** temporarily.
   - Guards respawn here on an escalating timer when killed.
2. **The Cereal Vault / Packaging Line (Kid Spawn):**
   - Kids spawn directly beside the **CerealKiller** box and pick it up immediately to start their escape.
   - Connects to multiple small hallways and **kid-sized crawlspaces/vents** that Guards cannot fit through.
3. **Connecting Small Hallways (Early & Late):**
   - Tight corridors linking spawns, main rooms, and the Exit.
   - Feature **Controllable Security Doors**, **Hide Spots**, and narrow kid-only bypass gaps.
4. **Main Room A — Divided Machinery Hall:**
   - Split into **two distinct halves** by a central dividing wall / heavy cereal-processing machinery.
   - Strong sightline-breaking layout for juking Guards and setting up blind passes.
   - Houses **Transporter A** (sends the CerealKiller box to Main Room B after a short delay).
5. **Main Room B — Two-Level Atrium:**
   - Features **two vertical levels connected by stairs**.
   - Designed for **Kid Stacking / Boosting**: two Kids can boost onto elevated ledges/balconies to bypass stairs or evade pursuing Guards.
   - Houses **Transporter B** (sends the CerealKiller box to Main Room A after a short delay).
6. **The Exit (Loading Dock / Escape Gate):**
   - Final stretch past the late hallways and lockable choke doors.
   - Reaching the Exit zone while carrying the CerealKiller box immediately wins the round for the Kids.

---

## 4. Map Interactables & Visual Tells

| Interactable | Behavior | Visual / Audio Feedback |
|---|---|---|
| **Controllable Doors** | Closed remotely from Guard Control Panel for a fixed lock duration, followed by a cooldown before they can be closed again. | **Red light** = locked closed; transitions to **Yellow light** when low lock time remains; clear open/cooldown indicator. |
| **Hide Spots** | Completely conceal a Kid inside from Guard vision. Guards must **melee the Hide Spot** to check/hit anyone hiding inside. | Subtle entry/exit cue for Kids; impact hit/flush feedback when a Guard melees an occupied spot. |
| **Cereal Transporters** | Paired chutes/tubes linking Main Room A and Main Room B. Transports the cereal across after a brief transit delay so the other Kid can catch/grab it. | Active transit glow/audio cue while sending; launch sound on arrival at the destination room. |
| **Security Cameras & Detectors** | Cameras let Guards view key rooms/hallways; Detectors ping when Kids move/make noise nearby. | Camera vision cone / indicator LED; Control Panel feed & alert markers. |
| **Kid-Only Shortcuts & Boost Ledges** | Narrow gaps/vents sized exclusively for Kids' smaller hitbox; high ledges reachable only by **stacking** one Kid on top of the other. | Distinct industrial vent grates and reachable ledge markings. |
