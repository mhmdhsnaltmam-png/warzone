# WAR ZONE – LAST SURVIVOR: Repository Audit

Audit date: 2026-12-09
Audited ref: feature/polish-models at 7a3575a788d1e7d5ccb793d3c91419d8363c7d01

## Project identity
- Unity project version file reports 2022.3.62f1.
- Android workflow exists at .github/workflows/build-android.yml.
- Compile/import workflow exists at .github/workflows/ci-compile-check.yml.
- Package and minimum SDK must be confirmed from ProjectSettings/ProjectSettings.asset before release; prior project records state com.warzone.lastsurvivor and min SDK 24.

## Architecture observed
- GameBootstrap builds the runtime world and gameplay objects after scene load.
- PlayerController and SoldierModel provide player movement and character presentation.
- CameraRig supports first-/third-person presentation.
- WeaponSystem and WeaponStats own weapon behavior/configuration; WeaponProgression stores weapon upgrades.
- EnemyAI and EnemyDirector implement AI states, perception, combat and encounter spawning.
- IslandTerrainStreamer and IslandDistrictBuilder generate and stream the island foundation and district content.
- GameUI builds the mobile interface in code.
- AdaptiveGraphics selects device quality/FPS profiles.
- Phase1CharacterFactory and Phase1AssetImporter stage/validate rigged character assets in Unity CI.

## Critical observations
1. Bootstrap spawn is hard-coded at (0, 0.05, -10). This must be reconciled with the sampled terrain height and CharacterController dimensions. The existence of a terrain correction commit does not prove the final spawn is correct in runtime.
2. SoldierModel creates a procedural fallback, then attaches an imported rig. Correct visibility depends on valid skinned mesh, material, humanoid avatar, renderers and animation setup.
3. CameraRig defaults to third person, but actual camera collision, shoulder offset, body clipping and first-person arms require runtime validation.
4. EnemyAI has eight declared states and a procedural fallback. EnemyDirector uses collision-tested encounter point sampling; actual placement on variable terrain and behavior around dense geometry still require runtime testing.
5. The world streamer defines an 8 by 8 grid of 500 m cells (nominal 4 km by 4 km) and keeps a 3 by 3 neighborhood resident. This is a streaming foundation, not proof of a complete dense island.
6. District geometry, roads, vegetation and buildings are generated in code. Verify every district's content, terrain alignment, collision, streaming boundaries and mobile cost in runtime.
7. AdaptiveGraphics estimates a device tier using RAM, CPU count and reported GPU memory and adjusts quality from frame-time samples. No measured phone FPS, memory, thermals or GPU/CPU profile is available in this audit.
8. GameUI is code-built and loads a supplied HUD resource pack. Exact visual matching, safe-area behavior, touch hitboxes and all button actions need device testing.
9. The existing Android workflow can produce an APK, but it needs to be run on the exact final commit and the artifact checked.
10. The CI compile workflow runs Unity batch-mode compilation/import and creates prepared character prefabs; its name and success must not be confused with runtime validation or an APK build.

## Major feature gaps requiring implementation/verification
- Complete coherent battle-royale match loop: lobby, deployment/aircraft, parachute, loot, zone, elimination, winner, results and restart.
- Complete military-survival objectives, wave progression and reward flow.
- Persistent inventory/equipment and robust pickup/drop semantics.
- Fully animated player and enemies, with validated animation retargeting and weapon hand sockets.
- All weapon categories tested individually for model, grip, muzzle, reload, ADS, recoil, damage and audio.
- Complete functional vehicle entry/exit, driving, damage and mobile controls.
- Six identifiable, populated districts and verified collision/streaming transitions.
- Full save migration and corruption handling.
- Audio/effect coverage and pooling validation.
- Measured low-/mid-tier Android performance.
- Main menu/settings/pause/results flow and dead-button checks.
- Multiplayer is not evidenced and should not be claimed.

## Safety requirements
- Do not edit protected UAV/drone files or alter their controls, quantities, damage, radius, modes or integrations.
- Do not modify main.
- Avoid destructive asset replacement and preserve existing user changes.
- Never classify a source-level check as a gameplay test.
