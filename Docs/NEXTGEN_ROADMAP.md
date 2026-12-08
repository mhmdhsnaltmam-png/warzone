# WAR ZONE – LAST SURVIVOR
## Full rebuild roadmap

**Target:** A polished, realistic, high-quality Android shooter with a broad battle-royale/survival experience and adaptive graphics.
**Priority:** Stable controls and smooth performance first; visual fidelity scaled to device capability.
**Working branch:** `feature/polish-models`
**Protected baseline:** `main` remains untouched until the user tests and approves a build.
**User-approved exception:** preserve the existing large UAV and small drone systems; do not redesign or remove them.

## Protected UAV systems

- Large UAV: preserve model, piloting/flight, FPV/chase camera, controls, audio, scan/reveal and all existing weapon/payload actions (including missile and bomb controls).
- Small drone: preserve model, piloting, camera, controls, audio, charges and detonation behavior.
- Any unavoidable integration change must be minimal and regression-tested. Do not rename or remove buttons or alter behavior.

## Rebuild everything else

### Stage 0 — Inventory and safe migration
- [ ] Inventory all current systems, assets, scene/bootstrap dependencies and save keys.
- [ ] Mark large/small UAV code, assets, UI controls and dependencies as protected.
- [ ] Establish rollback commit and automated source/build checks.
- [ ] Create an asset/license manifest and identify missing production assets.

### Stage 1 — Character pipeline
- [ ] Replace primitive player and enemy bodies with realistic, rigged 3D characters.
- [ ] Deliver tactical operator, Pharaoh, white mummy and yellow mummy outfits as proper meshes/materials.
- [ ] Add and validate locomotion, sprint, jump, crouch, prone, aim, fire, reload, hit and death animation sets.
- [ ] Preserve combat hitboxes, health, enemy AI and weapon sockets through migration.

### Stage 2 — Weapons and combat presentation
- [ ] Replace placeholder weapon visuals with high-quality optimized meshes/materials.
- [ ] Improve attachments, scopes, aim alignment, recoil, muzzle flash, impacts, reload and hit feedback.
- [ ] Preserve inventory, ammunition, M4 Ice, Ice Sniper and level 1–5 progression.
- [ ] Regression-test headshots, body damage, reload, switching and all weapon UI actions.

### Stage 3 — World and island
- [ ] Replace the small test arena with a coherent explorable island.
- [ ] Build military base, city, village, forests, mountains, airport, harbor and beach districts.
- [ ] Add terrain elevation, roads, landmarks, cover, interiors, loot zones and navigation.
- [ ] Use LOD, occlusion, texture streaming and distance activation.

### Stage 4 — Vehicles
- [ ] Implement drivable cars with mobile controls, camera, collision, entry/exit and damage.
- [ ] Add selected armored vehicles and boats after car handling is stable.
- [ ] Add helicopters/aircraft only when control, camera, combat and performance are validated.
- [ ] Keep the protected UAV/drone systems separate from new vehicle work.

### Stage 5 — UI, audio and game feel
- [ ] Rebuild HUD, menus, full island map/radar, inventory, loot, lobby and results presentation.
- [x] Add edge-anchored tactical minimap with player heading and nearby enemy pings; keep the center clear for aiming.
- [x] Feed radar contacts from the existing EnemyAI registry instead of repeatedly searching the scene, avoiding periodic array allocations.
- [ ] Replace/extend the tactical radar with a proper explored-island map texture, landmarks, roads, safe-zone ring and player markers.
- [ ] Improve touch controls without losing essential actions.
- [ ] Add coherent weapon audio, ambience, footsteps, impacts and scalable effects.

### Stage 6 — Playable modes and progression
- [ ] Build a complete Battle Royale loop: deployment, loot, safe zone, survival and results.
- [ ] Build a complete Military Survival loop: waves, objectives, rewards and extraction/survival results.
- [ ] Improve enemy tactics and encounter variety while preserving tested health/damage behavior.
- [ ] Regression-test both UAV systems in both modes wherever they are available.

### Stage 7 — Android optimization and release
- [ ] Configure scalable quality tiers, resolution, shadows, LOD and effects.
- [ ] Measure CPU/GPU frame time, memory, thermal behavior and stability on target hardware.
- [ ] Verify 30 FPS fallback and higher frame rates only where measured hardware permits.
- [ ] Test long sessions, pause/resume, respawn, combat, vehicles, both UAVs and both modes.
- [ ] Build and publish a release only after successful Android build and user approval.

## Asset and package policy

The user explicitly requires development to continue until the project contains at least 3 GB of useful, real game assets before any Android/Unity build is started. Never pad the repository with dummy data. Keep mobile performance first and use original or properly licensed assets only; track licenses, asset sizes, texture resolutions, polygon counts, rig/animation contents and Android import settings. Use original or properly licensed assets only; do not use ripped PUBG assets. Track licenses, asset sizes, texture resolutions, polygon counts, rig/animation contents and Android import settings. Compress and optimize assets for Android.

## Current verified state

The repository audit found a runtime-bootstrap Unity project, primitive player/enemy construction, a limited 450m arena, static display cars and existing weapon/UAV systems. Existing adaptive graphics code is present but still requires real-device profiling. The full rebuild above is approved scope, not completed work. Each stage must be implemented, built and tested before claiming completion.


## 2026-12-08 continuation notes
- Current work remains isolated on `feature/polish-models`; do not modify `main`.
- Added a tactical minimap HUD anchored at the upper-left edge, with a player marker, rotating north indicator, and nearby enemy pings. The minimap is hidden while piloting the large UAV so flight controls/HUD remain clear.
- Added the minimap as a first implementation only: it is a live tactical radar, not yet the final island cartographic map. Terrain/road/landmark/safe-zone map artwork and map interaction remain outstanding.
- Do not dispatch or run a workflow, Unity build, or Android build until the user-approved content is complete and verified useful asset payload reaches 3 GB.
- Source edits have not been Unity-compiled or device-tested; verify before claiming runtime correctness.

- Follow-up: minimap contact updates now read `EnemyAI.All` directly and skip dead enemies; no scene-wide `FindObjectsOfType` call or recurring enemy-array allocation remains in the radar update path.


- Full island map production specification added at `Docs/ISLAND_MAP_SPEC.md`. This is a design/acceptance document, not a claim that the full island map has been built.

- Current follow-up: added an edge-anchored map button and a separate schematic map overlay for the existing 450m test arena. It shows the existing road grid, a few known test-scene landmarks, the player and nearby enemy contacts, and supports touch-drag pan plus pinch zoom. It is explicitly NOT the final island map; zoom/pan, real district cartography, coast/terrain, and safe-zone integration remain outstanding.
- Mini-drone follow-up: added dual-blade rotor visuals and joystick-proportional forward/reverse throttle so the quadcopter hovers when the movement stick is released, plus edge-mounted rise/lower controls with smooth altitude hold. This source change has not been Unity-compiled or device-tested.

## Additional source review — 2026-12-08

- Follow-up source correction: fixed undeclared screen-size/gap references in the mini-drone altitude-control layout. This was found by source inspection; Unity compilation is still pending.
- Tactical contact fairness: enemies appear on the radar/test-map only while they have line of sight to the player or while the large-UAV scan's 20-second reveal is active. The large-UAV scan now sets that timed reveal state. Both radar and field-map now use the same reveal filter, preventing free wall-penetrating pings.
- Mini-drone altitude controls are positioned in the upper-left safe strip above the movement joystick hit zone, avoiding touch overlap with movement input.
- The field-map entry has a larger edge-anchored touch target below the radar.
- Added `Docs/UI_CONTROL_LAYOUT.md` to record the edge-based control layout and accurately distinguish layered 3D-like UI buttons from true 3D mesh buttons. True mesh button replacement and aspect-ratio/device validation remain outstanding.
- Large-UAV missiles now reuse up to 24 projectile objects with cleared trails and shared materials, reducing repeated primitive/material/trail creation during repeated launches. Runtime profiling remains pending.


- Combat HUD action buttons now use distinct role-based face/rim colors (fire, jump, mini-drone, aim, reload, movement stances, settings and view) while retaining the light layered bevel treatment. This is still 3D-like UI, not true mesh buttons.
- Mini-drone altitude hold input now uses a short unscaled-time latch so repeated IMGUI events do not immediately clear a held lift command; the controls sit above the joystick's touch zone.
- Large-UAV nearby-enemy count now follows the same revealed-contact rule as the map/radar rather than disclosing every enemy through walls.
- Asset sourcing research: added `Docs/ASSET_SOURCES.md` with CC0 candidate packs for modular city/industrial buildings, roads, rural structures, vegetation, coastal/PBR ground, cars and boats. This is a shortlist only; none of these binary packs have been imported or counted toward the 3 GiB gate. Stylized packs are explicitly reserved for blockout/secondary props, not misrepresented as photorealistic hero assets.
- Imported the first licensed world-material asset set: four 1K Poly Haven Asphalt 02 PBR maps (diffuse, roughness, OpenGL normal, packed ARM), with source/license record and an Editor import rule that keeps data maps linear and uses compressed mipmapped textures. This is a road-surface material set only; it is not yet connected to a production island terrain/road mesh and has not been Unity-import-tested.
- Expanded the licensed world-material library: imported 20 additional 1K CC0 Poly Haven maps (forest ground, coastal sand/rocks, worn concrete, aerial rocks and weathered metal) with per-pack license records. Together with Asphalt 02, the project now contains 24 imported PBR maps across six material sets (12,916,224 bytes of source textures). An Editor-only texture postprocessor marks normal/roughness/ARM maps linear and applies mipmaps/compression. The sets are not yet assigned to production terrain/road meshes and have not been Unity-import-tested.
- UAV audio pass: large-UAV engine and mini-drone motor now use spatial audio falloff/Doppler settings; the quadcopter motor pitch/volume load also responds to altitude thrust. This is a source-level tuning change only; sound balance must be checked in Unity on the target phone.
- Adaptive graphics safety: an Android device that reports 0 MB GPU memory is no longer classified as flagship solely from RAM/core count; it remains at the balanced ceiling and its automatic FPS recommendation is capped at 45. This avoids overestimating unknown mobile GPUs; actual FPS/thermal performance still requires device profiling.
