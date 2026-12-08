# WAR ZONE – LAST SURVIVOR: Development Status

Updated: 2026-12-09

## Active branch
- Repository: `mhmdhsnaltmam-png/warzone`
- Base: `feature/polish-models` (branch ref used directly when creating this execution branch)
- Execution branch: `feature/master-execution-2026-12-09b`
- `main` is not modified.
- The earlier exploratory branch `feature/master-execution-2026-12-09` was created from an unrelated recent commit and is not the active execution branch. Do not continue work on it.

## Project baseline
- Unity: 2022.3.62f1
- Render pipeline: URP
- Main scene: Assets/Scenes/Main.unity
- Android package: Project history states com.warzone.lastsurvivor; PlayerSettings asset must be checked for the serialized identifier before release.
- Minimum Android SDK: 24
- Workflows: .github/workflows/build-android.yml and .github/workflows/ci-compile-check.yml

## Protected scope
Do not edit these files or change their behavior:
- Assets/Resources/Real/Prop_UAV.bytes
- Assets/Scripts/Core/MiniDroneProjectile.cs
- Assets/Scripts/Core/MiniDroneSystem.cs
- Assets/Scripts/Core/UavFlight.cs
Also protect related UAV/drone prefabs, assets, controls, quantities, damage values, radii, modes and integrations.

## Verified source observations
- GameBootstrap creates the player at (0, 0.05, -10), then builds SoldierModel, CameraRig, WeaponSystem, GameUI and EnemyDirector.
- CameraRig defaults to third-person.
- EnemyAI declares Patrol/Investigate/Chase/Combat/Cover/Retreat/Search/Dead, has perception/combat code and a procedural fallback.
- EnemyDirector includes FindEncounterPoint/IsEncounterPointClear and configurable 1–40 enemies.
- IslandTerrainStreamer uses an 8x8 grid of 500 m cells, with a 3x3 resident neighborhood.
- AdaptiveGraphics has four quality tiers and 30/45/60 FPS selection logic.
- Android build workflow stages Phase 1 character assets and runs Unity batch mode to create an APK.
- Compile workflow imports/compiles in Unity but explicitly does not build an APK.

## Current verified limitations
- Source inspection is not runtime gameplay validation.
- No APK build has yet been verified for this execution branch.
- No Android installation/launch test has been performed.
- A 4 km terrain foundation does not prove six fully populated districts.
- Enemy classes do not prove correct visual rendering, ground placement, combat behavior or mobile performance.
- Complete battle royale flow, inventory, drivable vehicles and multiplayer are not evidenced as complete.
- Outfit and third-party asset redistribution rights require review before commercial release.

## Execution log
### 2026-12-09 — Baseline and safety
- Created this branch directly from `feature/polish-models`.
- No changes to `main`.
- Documentation baseline added; no gameplay code or protected UAV/drone files changed.
- Next: verify protected-file blob hashes, inspect terrain sampling and Android build settings, then make a scoped gameplay correction and run CI.

## Release gate
Do not label a build final until the APK workflow succeeds for the exact release commit, the APK artifact is verified, and runtime checks are reported separately.
