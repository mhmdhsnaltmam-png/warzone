# Phase 0 — Repository and runtime audit
**Audit date:** 2026-12-07  
**Branch:** `development/soldier-visual-pass`  
**Audited commit:** `4b9a9fb2851830995cc81ee4ae438efd0a807ee9`  
**Baseline policy:** `main` is not modified by this audit.

## Repository inventory
- The Unity project is on Unity 2022.3.62f1 and uses a runtime bootstrap rather than relying on a conventional authored gameplay scene.
- The audited tree contains 26 C# gameplay/editor scripts.
- Weapon resources include eight FBX models under `Assets/Resources/Guns`.
- The Kit resource set includes 21 building OBJ/MTL text pairs, tree models, 14 car OBJ/MTL pairs, and a shared car texture.
- The Real resource set contains 21 GLB binary assets stored as `.bytes`, including factory/garage/street buildings, a Bugatti car, two enemy soldier models, weapons, UAV and props.
- `GlbLoader` parses the GLB resources at runtime; `KitModels` builds meshes from the Kit OBJ/MTL text resources.

## Verified current runtime behavior
- `GameBootstrap` creates the player, camera rig, weapon system, touch UI and enemy director at runtime.
- The playable ground is currently a 450m × 450m plane with roads, a limited set of placed buildings/props, trees, and static display cars.
- The world uses the Kit city path when `Buildings/house_type01` is available; otherwise it falls back to procedural cube buildings.
- The current city layout includes factory/garage/street/bathroom locations and a few landmark props. It is not yet a full island with the requested airport, harbor, beach, mountain and village districts.
- Cars created by `BuildKitCars` are explicitly static decorative objects. No drivable vehicle controller exists in the audited script set.
- `SoldierModel` and `EnemyAI.BuildModel` currently construct characters from primitive shapes. The GLB enemy soldier assets are present, but are not yet integrated into an animated character rig.
- Enemy AI and health are implemented in `Assets/Scripts/Enemy/EnemyAI.cs`; the current director supports configurable enemy counts and escalating waves.
- The existing weapon, UAV/drone and touch UI systems are present and must be regression-tested rather than replaced wholesale.

## Adaptive graphics findings
- `AdaptiveGraphics` is already attached by `GameBootstrap`.
- It requests the Ultra tier by default, then caps the active tier using detected RAM, CPU count and graphics memory.
- It recommends 30/45/60 FPS according to the detected hardware tier, and allows manual 30/60 FPS selection through the pause UI.
- Sustained frame-time drops lower shadows, shadow distance/resolution, pixel lights, anti-aliasing, LOD bias and Android render scale. Stable performance restores quality gradually.
- The quality selector stores the requested tier; the active tier may be lower due to the hardware ceiling or runtime adaptation.
- The code has not yet been profiled on-device after the latest changes. Hardware thresholds and frame pacing must be validated on the target Itel device before claiming a measured FPS result.

## Confirmed gaps and implementation order
1. **Stage 1 gate — performance validation:** build the current branch; verify startup, pause/resume, adaptive quality selection, 30/45/60 FPS behavior, memory use and long-session stability on the target phone. Tune only from measured results.
2. **Stage 2 — character pipeline:** inspect the two GLB soldier assets for scale, materials, orientation and hierarchy; choose a compatible rig/animation path. Keep current hitboxes, enemy state machine, outfit selection and weapon attachment points stable during migration.
3. **Stage 3 — environment pipeline:** integrate existing GLB/Kit buildings as reusable district prefabs, then add terrain elevation and the missing island districts. Add LOD, distance activation and occlusion only with measured draw-call/memory benefit.
4. **Stage 4 — vehicles:** convert a selected sedan/SUV from static decoration into a controlled vehicle with entry/exit, collision, camera and mobile controls before adding more vehicle classes.
5. **Stage 5–7:** expand UAV/combat feedback, complete the Battle Royale and Military Survival loops, then run a device matrix and release checks.

## Safety and regression gates
- Do not merge to `main` until an Android build succeeds and the user has verified the APK in-game.
- Preserve M4 Ice/Ice Sniper progression, ammo, scopes, outfits, headshot correction, enemy health/AI, UAV/missile/bomb controls and touch controls.
- A resource file being present is not proof that it is correctly imported, rendered, animated or performant in a player build.
- No claim of PUBG-equivalent quality, completed vehicles, full animation, or measured 60 FPS is justified until those features are implemented and tested.
