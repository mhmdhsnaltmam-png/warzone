# WAR ZONE – LAST SURVIVOR
## Next-generation development roadmap

**Target:** High-end mobile shooter presentation close in ambition to leading battle-royale games, with automatic quality reduction on weaker devices.
**Primary rule:** Smooth gameplay and stable controls take priority over expensive visual effects.
**Working branch:** `development/soldier-visual-pass`
**Protected baseline:** `main` remains untouched until a stage is built, played, and reviewed.

## Non-negotiable preservation
- Keep the existing weapon inventory, ammo, M4 Ice, Ice Sniper, five-level progression, scopes, outfits, UAV/drone controls, enemy health/AI, touch controls, and headshot correction.
- Do not remove existing UI actions or rename buttons without a verified replacement.
- Keep all changes staged on development branches. Merge to main only after a successful Android build and in-game checks.

## Stage 1 — Visual/performance foundation
- [x] Add a runtime adaptive graphics controller.
- [x] Detect broad hardware tiers from RAM, CPU count, and graphics memory.
- [x] Provide automatic FPS selection (30/45/60 recommendation) and manual 30/60 options.
- [x] Reduce shadows, LOD detail, anti-aliasing, pixel lights, and render scale after sustained frame-rate drops.
- [x] Restore quality slowly only after sustained stable performance.
- [x] Add tactical vest, pouches, backpack, shoulder/knee protection, helmet trim, and goggles to the default player outfit.
- [ ] Build APK and test on a real Android device; tune thresholds from measured frame pacing.
- [ ] Verify every special outfit and all current weapon/UAV controls after the changes.

## Stage 2 — Character and weapon presentation
- Replace procedural placeholder characters with optimized rigged soldier models where compatible.
- Add proper locomotion, aiming, firing, reload, hit reaction, crouch, prone, and death animations.
- Improve enemy appearance while preserving EnemyAI states, hitboxes, damage, and difficulty.
- Improve weapon meshes/materials, muzzle flash, bullet impacts, reload animation, recoil, and scope presentation.
- Preserve Ice weapon identity and level 1–5 progression.

## Stage 3 — World and map
- Replace the small test arena with a larger island layout.
- Build distinct military base, city, village, forest, mountain, airport, harbor, and beach areas.
- Add terrain elevation, roads, landmarks, cover, interiors, loot locations, and navigation routes.
- Use level-of-detail, occlusion, texture streaming, and distance-based prop activation to control memory and draw calls.

## Stage 4 — Vehicles and traversal
- First make selected cars drivable with stable mobile controls, camera, collision, entry/exit, and damage.
- Then add armored vehicles and boats.
- Add helicopters/aircraft only after flight controls, camera, combat, and performance can be tested reliably.

## Stage 5 — UAV and combat systems
- Improve small-drone and large-UAV handling, camera, scanning, target reveal, and existing payload controls.
- Preserve existing names and functions for missile, bomb, scan, and drone controls.
- Add combat feedback and effects with scalable quality settings.

## Stage 6 — Game modes and progression
- Battle Royale loop: deployment, loot, safe zone, survival, final encounters, results.
- Military Survival loop: escalating enemy waves, objectives, rewards, and extraction/survival outcomes.
- Improve enemy tactics and encounter variety without breaking existing AI states.

## Stage 7 — Optimization and release
- Profile CPU, GPU, memory, thermal behavior, and frame pacing on low/mid/high Android devices.
- Verify 30 FPS fallback and 60 FPS target where hardware supports it.
- Test long sessions, pause/resume, respawn, weapon switching, aiming, headshots, vehicles, UAV, and both game modes.
- Build signed/release APK only after all stage gates pass.

## Current implementation status
- The adaptive graphics controller and automatic FPS setting have been added to the working branch.
- Tactical details have been added to the default player outfit.
- No Unity build or device test has yet been completed for these new changes.
- The large map, drivable vehicles, full character animation set, and complete game modes are roadmap work, not completed features.
