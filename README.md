# Drifty

<p align="center">
  <img src="docs/images/banner.png" alt="Drifty — Mobile Arcade Drift Racer" width="100%">
</p>

<p align="center">
  <strong>A portrait-mode mobile arcade drift racing game built with Unity 6 (URP) and C#.</strong><br>
  One-finger steering, auto-accelerating force-based physics, 3-tier drift boosts, sky-road shortcuts, and 10 baked worlds.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Unity-6000.6.6f1-000000?logo=unity" alt="Unity 6">
  <img src="https://img.shields.io/badge/Language-C%23-239120?logo=csharp" alt="C#">
  <img src="https://img.shields.io/badge/Render%20Pipeline-URP-4A90E2" alt="URP">
  <img src="https://img.shields.io/badge/Platform-Android%2011%2B-3DDC84?logo=android" alt="Android 11+">
</p>

---

## Overview

**Drifty** is designed for quick 90–120 second mobile racing sessions played with a single thumb:

- **One-finger portrait controls:** Hold the on-screen steering wheel and slide left or right.
- **Always moving forward:** The car accelerates automatically—your only skill is steering, drifting, and hitting shortcuts.
- **Drift-to-boost (3 tiers):** Hold a drift to charge the boost meter, then release to trigger **BOOST**, **SUPER**, or **ULTRA**—unless you over-steer into a spin-out.
- **10 handcrafted worlds:** 4–6 racers per race, 2–3 laps each, with elevated sky-roads, ramps, jump gaps, and high-risk shortcuts.
- **Fair sky-road falls:** Falling off the track triggers a quick tumble animation and respawns you safely on the centerline with temporary collision ghosting.
- **Progression:** Finish in the **top 3** to unlock the next level (best results saved via `PlayerPrefs`).

---

## Screenshots

### Gameplay
<table>
  <tr>
    <td align="center"><img src="docs/images/gameplay-start.png" width="200" alt="Race Start Countdown"><br><sub><b>Race Start</b> — 3-2-1-GO countdown</sub></td>
    <td align="center"><img src="docs/images/gameplay-drift.png" width="200" alt="Drifting and Charging Boost"><br><sub><b>Drift Charge</b> — Filling the Ultra bar</sub></td>
    <td align="center"><img src="docs/images/gameplay-boost.png" width="200" alt="Drift Boost Banner"><br><sub><b>Boost Release</b> — Triggering speed burst</sub></td>
    <td align="center"><img src="docs/images/gameplay-fall.png" width="200" alt="Sky Road Fall"><br><sub><b>Sky-Road Fall</b> — Tumble &amp; safe respawn</sub></td>
  </tr>
</table>

### Menus & UI
<table>
  <tr>
    <td align="center"><img src="docs/images/ui-main-menu.png" width="230" alt="Main Menu"><br><sub><b>Main Menu</b></sub></td>
    <td align="center"><img src="docs/images/ui-level-select.png" width="230" alt="Level Select"><br><sub><b>Level Select</b> — Baked track minimaps</sub></td>
    <td align="center"><img src="docs/images/ui-results.png" width="230" alt="Race Results"><br><sub><b>Results</b> — Podium &amp; level unlock</sub></td>
  </tr>
</table>

---

## 10 Worlds from Shared Primitives

<p align="center">
  <img src="docs/images/worlds-showcase.png" alt="All 10 Drifty Worlds" width="100%">
</p>

Every world is defined purely as **data** (sky gradient, fog, sun direction, road & curb colors, and prop palette). Low-poly environment props are assembled from a handful of shared primitive meshes (cube, sphere, cone, frustum, faceted rock) with one toon material per color for GPU instancing and static batching. Clearance checks ensure no prop ever blocks a road deck or jump trajectory, and support pillars are automatically omitted where a lower deck passes underneath.

---

## Core Gameplay Systems

### 1. Force-Based Arcade Car Physics
Instead of heavy `WheelColliders`, each car uses a single `Rigidbody` + `BoxCollider` with frozen X/Z rotation and a frictionless physics material so all grip is controlled in code at 50 Hz (`FixedUpdate`):
- **Propulsion:** Pushes the car forward along the road slope up to cruise speed.
- **Yaw Steering:** Direct yaw rate (`95°/s` in Grip, `135°/s` in Drift) rather than wheel angle.
- **Lateral Grip:** Cancels sideways velocity—strong in **Grip**, reduced in **Drifting**, and near-zero in **ZeroDrift (spin-out)**.

| State | Trigger | Behavior |
| :--- | :--- | :--- |
| **Grip** | `steer < 0.55` | Car tracks its nose cleanly |
| **Drifting** | `steer >= 0.55` or `slip >= 14°` | Controlled slide that charges the boost meter |
| **ZeroDrift** | Full lock held too long or rapid left→right snap | Spin-out; resets the drift boost timer to `0` |

### 2. Drift → Boost (Risk vs. Reward)
Holding a grounded drift fills the HUD meter. Releasing it awards a speed boost scaled to the tier reached—and AI bots run on the exact same rule:
- **`0.8 s`** → `BOOST`
- **`1.8 s`** → `SUPER`
- **`3.0 s`** → `ULTRA`

### 3. Fair Falls & Respawns
Because sky-roads have no walls, falls are the primary penalty and are tuned to feel fair and never loop:
- **Doomed check:** Triggered when the car drops more than `2 m` below the nearest road deck.
- **Tumble & Respawn:** `0.85 s` visual tumble, then respawns centered and aligned with the road `12 m` behind the last safe point (`+10 m` per repeated fall).
- **Jump safety:** Never respawns within `45 m` ahead of a jump gap; falling off a shortcut returns you to the shortcut entry.
- **Ghosting & Auto-Recovery:** `1.6 s` of collision-free blinking after respawn, plus automatic recovery if stuck (`2.5 s`) or driving the wrong way (`4 s`).

---

## Data-Driven Level Design & Editor Baker

Tracks are authored as human-readable route recipes (straights, turn angles/radii, jumps, `Keyhole` and `Helix` macros, and `Flex` straights). The one-click **Editor Baker** (`Drifty > Bake All Levels`, ~14 seconds for all 10 levels) compiles every recipe into a standalone playable scene, baked track meshes, minimap PNG, and build settings entry.

<table>
  <tr>
    <td align="center" width="58%"><img src="docs/images/track-coral-coast.png" alt="Level 03 Coral Coast" width="100%"><br><sub><b>Level 03 — Coral Coast</b> (baked 3D track)</sub></td>
    <td align="center" width="42%"><img src="docs/images/track-debug-map.png" alt="Baker Debug Height Map" width="100%"><br><sub><b>Baker Debug Map (Level 06)</b><br>Color = height · Black = jump gap · Green = shortcut · White = AI line · Cyan = boost pad</sub></td>
  </tr>
</table>

### Key Algorithms
- **Automatic Loop Closure:** Two `Flex` straight lengths are solved via a 2×2 linear system to close the track loop exactly (with a Dubins curve fallback).
- **Elastic AI Racing Line:** Starts at the road centerline and iteratively relaxes each point toward its neighbors while clamping inside the road edges (*outside → apex → outside*), pinned within `±1.5 m` of center before jumps for straight takeoffs.
- **Ballistic Shortcuts & Jumps:** Jump kickers launch across `16–20 m` gaps; narrow shortcut branches include guaranteed entry boost strips and map branch progress onto lap distance—saving up to **~240 m** on keyholes and **~314 m** on helix shortcuts.
- **Deck Validation:** Flags any overlapping road decks with less than `6.5 m` vertical clearance.

<table>
  <tr>
    <td align="center" width="58%"><img src="docs/images/track-helix-3d.png" alt="Level 04 Helix Shortcut 3D" width="100%"><br><sub><b>Level 04</b> — 360° downward spiral with overhead shortcut</sub></td>
    <td align="center" width="42%"><img src="docs/images/track-helix-map.png" alt="Level 04 Helix Shortcut Map" width="100%"><br><sub><b>Top-Down View</b> — Green shortcut jumps the entire spiral</sub></td>
  </tr>
</table>

---

## AI Drivers & Automated Tuning

- **Composition over inheritance:** Player and bots share the exact same `CarController`; only the driver component (`PlayerDriver` vs. `BotDriver`) is swapped, so bots obey identical physics.
- **Path tracking:** Combines **feed-forward** (baked racing-line curvature for timely turn-in) and **feedback** (heading + lateral error correction), plus overtaking, speed-limit lift-off in tight corners, human-like noise, and subtle catch-up.
- **Clean pack racing:** Bots ghost through each other (colliding only with the player) to avoid AI pile-ups on wall-less sky-roads.
- **Data-driven tuning:** Automated headless CLI races (autopilot player at `2.5×` time scale) logged every fall's state `0.7 s` beforehand so each AI fix targeted a measured root cause.

---

## Project Architecture

```text
Assets/
├── Scripts/
│   ├── Levels/          # LevelDesign, LevelCatalog, LevelProgress (recipes, themes, unlocks)
│   ├── Track/           # RaceTrack, TrackPath, BoostPad (baked road data & local queries)
│   ├── Car/             # CarController, PlayerDriver, BotDriver, DriftSkidMarks
│   ├── Race/            # RaceManager, Racer (laps, rankings, finish rules)
│   ├── UI/              # MainMenuUI, RaceHUD, SettingsPanel, UIFactory (code-built, event-driven)
│   ├── Core/            # Shared services, quality tiers, haptics, transitions
│   ├── Audio/           # Streaming Vorbis music & synthesized engine/drift SFX
│   └── Camera/          # ChaseCamera & race start swoop
├── Editor/
│   └── Levels/          # LevelBaker, TrackShapeBuilder, TrackMeshBuilder,
│                        # EnvironmentBuilder, MapRenderer, AssetFactory
├── Levels/              # Baked per-level assets (Level01–Level10) & shared toon materials
├── Shaders/             # ArcadeRoad, ArcadeSkybox, ArcadeToon, SkidMark
├── Settings/            # URP Mobile & PC render pipeline assets, build profiles
└── UI/                  # Sprites, app icon, logo, menu artwork
```

All UI screens are built in code through `UIFactory` and decoupled via C# events (Observer pattern): `RaceManager` and `CarController` emit countdown ticks, lap starts, drift boosts, and finish events while `RaceHUD`, audio, and haptics subscribe.

---

## Mobile-First Performance

Built to target **60 fps on Android 11+ devices with 2 GB RAM**:
- **Zero runtime generation:** All meshes, scenes, and minimaps are pre-baked in the Unity Editor.
- **Local track queries:** Each car searches only a sliding window (~40 segments: 12 behind, 30 ahead) with a vertical penalty so multi-deck overlaps resolve cheaply and accurately.
- **RAM-adaptive quality:** Automatically adjusts render scale, shadow distance, and MSAA based on device memory.
- **Lightweight rendering & audio:** Shared prop meshes, one material per color, static batching, no shadows on props, fog with `1400 m` far clip, streaming Vorbis music, and one-time synthesized engine/drift sounds.

---

## Getting Started

### Prerequisites
- **Unity `6000.6.6f1`** (Unity 6) with **Universal Render Pipeline (URP)** and **Android Build Support** (for mobile builds).

### Run Locally
1. Clone the repository:
   ```bash
   git clone https://github.com/OumaimaFdhila/Drifty.git
   ```
2. Open the project folder in **Unity Hub** using Unity `6000.6.6f1`.
3. Open the main menu scene (or any baked level scene) and press **Play**.
4. *(Optional)* If you edit track recipes or themes, regenerate all 10 levels from the Unity menu:
   **`Drifty > Bake All Levels`**

---

## Roadmap

- [ ] Unlockable player cars (20 vehicle models already included in the project)
- [ ] Ghost replays and best lap times per level
- [ ] Tire smoke and drift spark particle effects
- [ ] On-device profiling and play-testing with real players

---

## Authors

- **Asma Trabelsi**
- **Oumaima Fdhila**
