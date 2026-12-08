# WAR ZONE – LAST SURVIVOR: Repository Audit

Audit date: 2026-12-09
Audited source ref: feature/polish-models (execution branch created directly from this ref)

## Project identity and entry points
- Unity project version: 2022.3.62f1.
- URP package: com.unity.render-pipelines.universal 14.0.6.
- Active scene in EditorBuildSettings: Assets/Scenes/Main.unity.
- Android minimum SDK: 24.
- Android build workflow: .github/workflows/build-android.yml.
- Unity compile/import workflow: .github/workflows/ci-compile-check.yml.

## Runtime architecture
- GameBootstrap initializes the runtime scene, quality manager, world, player, camera, weapon system, UI and enemy director.
- PlayerController owns movement, stance, jump and CharacterController state.
- SoldierModel builds a procedural fallback and optionally attaches a prepared Phase 1 Humanoid rig.
- CameraRig supports first-/third-person camera behavior.
- WeaponSystem/WeaponStats/GunModels/WeaponProgression provide weapon data, models, firing, reload, aiming and upgrades.
- EnemyAI/EnemyDirector provide enemy models, states, perception, combat and wave spawning.
- IslandTerrainStreamer and IslandDistrictBuilder generate terrain, water, roads and district content.
- GameUI builds the mobile interface in code.
- AdaptiveGraphics selects quality/FPS profiles.
- Phase1CharacterFactory and Phase1AssetImporter validate and prepare imported characters.

## Critical issues and risks
1. Player spawn is hard-coded at (0, 0.05, -10). The correct Y must be derived from the terrain sampler and verified with the CharacterController, otherwise the player can start below or intersect the ground.
2. EnemyDirector encounter points must use the actual sampled terrain height; flat Y=0 assumptions can bury/floating enemies on variable terrain. The current branch implementation must be checked in the complete EnemyAI source before changing it.
3. Rigged character visibility depends on valid skinned meshes, material slots, Humanoid Avatar, correct renderer bounds, and animation compatibility.
4. CameraRig default third-person is only a code setting; camera collision, body clipping, weapon visibility and first-person arms need runtime validation.
5. The island's 8x8 500 m grid describes a nominal 4 km world; the 3x3 resident neighborhood is a streaming foundation, not evidence of a dense complete map.
6. District generation, roads, buildings, nature and collision need traversal tests at boundaries and across elevation changes.
7. AdaptiveGraphics uses device capability estimates and frame-time sampling. No real phone FPS, CPU/GPU, memory or thermal profile is available.
8. GameUI and supplied HUD sprites exist, but exact reference matching, safe-area behavior, touch targets and every button action need device validation.
9. The Android workflow can build an APK, but it must be run against the exact final commit and the resulting artifact checked.
10. Compile/import CI is not a gameplay test and does not produce an APK.

## Major feature gaps
- Full battle-royale match lifecycle: lobby, deployment/aircraft, parachute, loot, safe zone, elimination, winner, results and restart.
- Full survival mode lifecycle, objectives, rewards and difficulty progression.
- Robust loot/inventory/equipment and pickup/drop handling.
- Fully validated character animation set and weapon hand sockets.
- Per-weapon tests for model, grip, muzzle, reload, ADS, recoil, damage and audio.
- Functional vehicles with entry/exit, steering, braking, health and mobile controls.
- Six distinct populated districts with validated terrain, collision and streaming.
- Reliable save migration and corruption recovery.
- Full audio/effect coverage and pooling checks.
- Measured low-/mid-tier Android performance.
- Main menu/settings/pause/results flow and dead-button checks.
- Multiplayer is not evidenced; do not claim it.

## Non-negotiable safety
- Do not edit protected UAV/drone files or alter controls, quantities, damage, explosion radius, modes or integrations.
- Do not modify main.
- Do not overwrite uncommitted user work.
- Do not replace existing systems with mocks.
- Do not report compile success as runtime success.
