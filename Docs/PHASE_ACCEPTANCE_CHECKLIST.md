# WAR ZONE phase acceptance checklist

Branch: `feature/polish-models`  
Baseline: `006ed54ec6961b411f0e2579f1cea5cbbef28c5d`  
Policy: never modify `main`, force-push, or delete branches. UAV/drone source is protected from changes until its dedicated phase. The final APK is deferred until all development and verification gates pass. The 3 GiB limit is a ceiling, not a target.

Status values: **DONE** requires evidence; **PARTIAL** means inspected or implemented but not fully verified; **NOT DONE** means no acceptance evidence.

| Phase | Acceptance scope | Status |
|---|---|---|
| 0 | Repository baseline, inventory, compile-only CI, source checks, asset/license audit | PARTIAL |
| 1 | Visible third-person player, valid rig/Avatar, first-person arms, hand-locked weapon, animation | PARTIAL |
| 2 | Visible enemies, scale/ground/layers, rigged animation, hitboxes, death and combat | NOT DONE |
| 3 | Eight weapons, per-model transforms/grips/muzzles, firing/reload/hit effects, ammo/progression regression | NOT DONE |
| 4 | Red dot, holo, 2x/4x/8x scopes, ADS and suppressor | NOT DONE |
| 5 | Reference-inspired metallic mobile HUD, clear aim center, safe areas, no overlap, movable/resizable controls, no DEV button | PARTIAL |
| 6 | Island terrain/coast/sea, districts, roads/bridges, enterable buildings/interiors, cover/loot | NOT DONE |
| 7 | Plane/parachute, safe-zone circle, minimap/full map, markers/objectives | NOT DONE |
| 8 | Small and large UAV flight/camera/payload/collision/audio/HUD regression | NOT DONE |
| 9 | Drivable vehicles and supported boat/aircraft classes | NOT DONE |
| 10 | Bot perception, patrol/investigate/chase/cover/flank/retreat/search/death | NOT DONE |
| 11 | URP lighting, PBR materials, sky, vegetation, VFX and environment polish | NOT DONE |
| 12 | LOD, culling, pooling, ASTC, streaming, quality presets, loading, FPS/memory overlay, GC/performance profiling | NOT DONE |
| 13 | Integration, Unity logs, missing-reference scan, gameplay/device/performance verification | NOT DONE |
| 14 | Final Android ARM64 APK and release verification | BLOCKED |

## Evidence recorded

- The branch was compared with baseline `006ed54`; GitHub compare reported `identical` before the first new workflow commit.
- Unity version file reports `2022.3.62f1`.
- Existing project has one runtime-created gameplay scene flow: `GameBootstrap` creates the world, player, weapon system, UI and `EnemyDirector`.
- Existing `CameraRig` defaults to first-person and calls `SoldierModel.SetVisible(false)`; the body renderers are set to `ShadowsOnly`. This explains why the body is intentionally hidden in the screenshots' default view.
- After the successful diagnostic run, the branch changed the default camera to third-person (`firstPerson = false`) so the real player body is visible immediately on spawn; the existing view-toggle path is retained. This source change still needs the new CI compile result and runtime verification on device.
- Existing `WeaponSystem.LateUpdate` places the first-person weapon at a camera-relative offset; there is no dedicated first-person arm rig in that path. This is the confirmed source of the disconnected/floating presentation.
- `EnemyAI.BuildModel` creates fallback character geometry, then hides it only if `Phase1CharacterFactory.Attach` accepts a skinned mesh and a valid Humanoid Avatar/controller. Runtime visibility still requires Unity import/runtime verification.
- `GameBootstrap.BuildWorld` currently builds a 450m x 450m plane and limited placed structures/props. It is not yet the requested complete island.
- `BuildKitCars` creates static display cars; a drivable vehicle controller was not found in the inspected source.
- A compile-only GitHub Actions workflow was added at `.github/workflows/ci-compile-check.yml`. It runs Unity batch import/compilation and does not call `BuildPlayer` or create an APK.
- The Phase 1 character source ZIP release is 83,780,670 bytes with SHA-256 `05c0df622717da82e4f772d04a9242d1869dfb6c2d6b65bfe300e40589a49ae6`; its GitHub release notes explicitly say license verification is pending. The user authorized integrating it for personal, non-commercial use. CI now downloads it by pinned SHA into a temporary working tree, imports it, and validates generated prefabs; the archive and generated binary assets are not committed to this public repository. This does not grant redistribution rights.
- `Assets/WarZoneOutfits/ASSET_SOURCES.md` records that the Tactical and Yellow Mummy models inherit license terms from that pack, while Pharaoh is not yet verified. The possible White Mummy source is declared CC0 by its registry, but its exact file hash is not pinned; it remains excluded from CI.
- Unity compile-only CI passed on `feature/polish-models`: run `48071023149` (job `147493578110`, 9m41s). The Unity 2022.3.62f1 batch import/compile step completed successfully; this did not build an APK or verify runtime visuals, gameplay, device performance, or asset redistribution rights.
- Phase 1 integration pipeline passed compile-only CI in run `48075401320` (commit `467c7a173e8a423cc2c6f54a01b1d7c944b5810d`): pinned release download/SHA verification, FBX staging, `Phase1AssetImporter.Prepare`, and required Player/Enemy prefabs plus Animator Controllers all succeeded. Unity logged `PHASE1_CHARACTER_OK` for Player and Enemy, each with 10 imported clips.
- Outfit import evidence: `YellowMummyOutfit` and `TacticalOutfit` passed with one valid skinned mesh each. `PharaohOutfit_Humanoid.fbx` and `WhiteMummyOutfit_Humanoid.fbx` are missing, so those two real outfits remain unavailable; the runtime fallback/tint is not accepted as a completed outfit.
- Animation FBX imports emitted rig-import warnings for the Player and Enemy animation packs. They did not block prefab generation or Unity compilation, but require investigation before accepting final animation quality.
- The CI run does not prove runtime rendering, correct weapon grip, first-person arms, enemy combat, or on-device performance. A follow-up diagnostic commit now logs mesh names, vertex/submesh counts, skin bone paths, Humanoid bone mappings, and clip names to guide those fixes.
- Latest Phase 1 diagnostic compile-only CI passed on the branch in run `48076998028` (job `147514634462`, commit `d392b50d6193416db13da6a9238aff49063f3190`). All workflow steps completed successfully, including Unity editor compile/import and both artifact uploads; no APK was built.
- Diagnostic evidence from `unity-compile.log`: Player Humanoid Avatar is valid/human with one SkinnedMeshRenderer, 41 skin bones and 28,960 mesh vertices; Enemy Avatar is valid/human with one SkinnedMeshRenderer, 41 skin bones and 31,137 vertices. Both prefabs were prepared successfully with 10 clips each: idle, walk, run, fire, jump, defeat, hit, dive, hurt and fall. This proves editor import/prefab generation, not runtime animation quality or visibility.
- Humanoid mappings include both hands, forearms, upper arms, shoulders, spine, head, hips and legs. These paths are now available for first-person arm extraction and weapon-grip alignment work.
- Yellow Mummy and Tactical outfits each passed with one skinned mesh. Pharaoh and White Mummy FBX files remain missing.
- Player and Enemy CoreAnimations/CombatStates FBX imports still emit Unity rig-import warnings; the log does not expose the detailed Rig Import Tab messages, so their precise cause remains unresolved. Two pre-existing C# warnings remain (`ProximityProp.collider` and `GameUI.light` hiding inherited members). Headless CI also emits URP fallback/terrain shader warnings; device rendering is not yet verified.
- Follow-up animation-state correction passed compile-only CI in run `48085238934` (head `cc811f493dd38826b9d5c8afd0bfae15920b4615`). The importer now gives Fire, Dive, Jump, Hurt, Hit, Dead, and Fall distinct Animator triggers; the Dead state has no transition back to locomotion so its final defeat pose is held. The EnemyAI now requests the imported Dead trigger on death and retains the procedural fall when no valid Dead trigger is available.
- The generated Enemy Animator Controller artifact was inspected: it contains all seven distinct action parameters/states, and the `Armature|defeat_02` state has no outgoing transition. The Player and Enemy prefabs still pass the importer's valid Humanoid/SkinnedMesh checks; both outfit prefabs still pass.
- Run `48085238934` completed all compile/import and artifact-upload steps successfully with no C# compiler errors. The same four generic rig-import warnings remain on the animation FBXs, and the two existing CS0108 member-hiding warnings remain. These are tracked, not treated as runtime animation proof.
- The enemy death animation change is compile/import validated only; actual in-game playback, pose quality, and device behavior remain unverified until runtime testing.
- HUD reference pass committed on `feature/polish-models` through `GameUI.cs`: layered metallic/cyan controls, gold sprint ring, icon glyphs, right-side weapon/menu stack, glass weapon/ammo panel, top compass, tactical minimap with revealed-enemy markers, and preserved callbacks for fire/aim/reload/drone/jump/sprint/crouch/prone/view/map/weapon selection. Source delimiter scan passed. This is PARTIAL only: Unity CI for the latest HUD commits has not yet been observed, the glyphs are font-dependent rather than final custom sprite artwork, no drag/resize editor is implemented, and no Android screenshot/touch/performance test has been run.
- No Android build, on-device test, FPS measurement, or runtime-log validation has been claimed by this checklist.

## Storage policy

- Keep source code and small text metadata in Git.
- Use Git LFS for suitable large binary assets when repository quota and client support are available.
- For individual files that exceed GitHub's normal 100 MB Git limit, use Git LFS or versioned GitHub Release assets; pin immutable versions and verify SHA-256 before importing.
- Record each asset's source, exact license, hash, size, format, import settings, and runtime use before acceptance.
- Never increase the install size with filler content.
