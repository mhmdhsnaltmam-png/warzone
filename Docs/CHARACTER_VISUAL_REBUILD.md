# WAR ZONE — Full Game Rebuild Scope

**Branch:** `development/soldier-visual-pass`  
**Decision:** user-approved full rebuild of the game's presentation and gameplay content.  
**Protected exception:** the existing large UAV and small drone systems must remain intact.

## User's direction

Replace the old/primitive game content throughout the project with a substantially more realistic, polished, modern mobile shooter experience. The user accepts an install size of up to approximately 3 GB if justified by quality. This is a ceiling, not a target, and does not waive Android optimization.

## Protected systems — do not redesign, remove, rename, or regress

1. **Large UAV:** preserve its existing aircraft/drone model, flight/piloting behavior, FPV/chase cameras, controls, engine audio, scan/reveal, weapons/payloads, missiles and bombs, charges/ammunition, and every existing button name and function.
2. **Small UAV/drone:** preserve its existing model, movement/piloting behavior, camera, controls, motor audio, detonation behavior, charges and damage.
3. Keep both UAV systems working with the rebuilt world and player. Only make the minimum compatibility changes required by a new world/character interface. Any such change requires regression tests proving the same controls and behavior remain available.

The UAV exception is explicit: do not replace these systems as part of the visual rebuild.

## Rebuild scope — everything else is eligible for replacement

- Player and enemy character meshes, rigs, materials, outfits and animation.
- Weapons and attachments, scopes, effects, reload/aim presentation and combat feedback, while retaining the intended weapon inventory/progression and verified combat functionality.
- Environment, terrain, island layout, cities, villages, military base, airport, harbor, beach, forests, mountains, roads, buildings, interiors, props and lighting.
- Vehicles and traversal systems, including drivable cars first, then other vehicle classes where feasible.
- HUD, menus, touch controls, map/radar, inventory, loot, lobby, results and other UI.
- Game mode flow, missions, loot/economy, safe zone, waves, progression and encounter design.
- Audio, ambience, animation, visual effects, materials and presentation.
- Architecture and supporting code where replacement is needed to achieve the new design.

## Character production requirements

- Realistic human-proportioned 3D player and enemy characters, not primitive cube/sphere placeholder bodies.
- Proper humanoid skeletons, validated bone hierarchy, hand/weapon sockets and retargetable animation sets.
- PBR materials and suitable normal/roughness/metallic maps.
- Tactical operator outfit plus purpose-built Pharaoh, white mummy and yellow mummy costumes.
- Animation coverage: idle, walk, sprint, start/stop, turn, jump/land, crouch, prone, aim, fire, reload, hit reaction and death.
- Keep gameplay hitboxes/colliders independent from render meshes unless a tested replacement is provided.

## World and gameplay quality

- Build a coherent, explorable island with recognizable districts and landmarks.
- Use production-quality environment assets with documented licenses.
- Add vehicle interaction and driving with mobile-friendly controls.
- Deliver both Battle Royale and Military Survival as coherent playable modes, not just menu labels.
- Improve sound, weapon feel, hit feedback, animation blending and UI consistency.

## Technical and asset rules

- Inspect existing assets before reuse; a file's presence does not prove it is rigged, animated, licensed or usable in a player build.
- Use original or properly licensed assets only. Do not package ripped PUBG Mobile assets.
- Record each asset's source/license, size, texture resolution, polygon count, rig/animation contents and Android import settings.
- Use LODs, texture compression, shared materials, culling and distance-based activation.
- Keep the project buildable in Unity 2022.3.62f1 and target Android.
- Profile CPU/GPU frame time, memory and thermal behavior on real devices. Adaptive quality must lower cost gracefully on weaker hardware.

## Migration and deletion policy

Do not mass-delete old code/assets before replacement paths compile and work. Replace systems in controlled slices; run source checks and Android builds; test the new path; then remove obsolete implementation and unused assets. Keep the protected UAV systems out of destructive cleanup. Preserve a working rollback point on the development branch. Do not merge to `main` until the user has tested and approved the build.

## Acceptance gates

1. Asset and license inventory completed for new production content.
2. New player/enemy characters, outfits and animation render correctly.
3. New map, world, UI and core gameplay are playable on Android.
4. Weapons, combat, health, AI and progression pass regression tests.
5. Large UAV and small drone pass dedicated regression tests with their controls and functions unchanged.
6. Android build succeeds; source smoke checks pass; performance and memory are measured.
7. User tests the APK on the target Itel device and approves before merge.

**Truthful status:** this document records the approved scope. It is not evidence that the full rebuild has already been implemented. The current audited project still contains primitive-built player/enemy visuals, a limited arena and static display cars.
