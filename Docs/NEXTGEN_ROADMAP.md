# WAR ZONE — NEXTGEN Development Plan

## Branch and safety
- Development branch: `development/nextgen-3gb`
- Baseline: clean `main` commit `cf225a1687ab081e5ab6ce940f6b901a78a8356e`
- `main` is not modified by this work.
- Android builds run only for this branch and newer runs supersede older runs on this branch.

## Product target
Build a substantially upgraded mobile battle-survival shooter. A package size around 3 GB is acceptable when the installed content genuinely benefits from higher-quality assets. Size is a budget, not a quality metric; avoid redundant or unused files.

## Non-negotiable preservation
Keep the current Android entry point, Arabic touch UI, player movement, weapon progression and ammunition, M4 Ice and Ice Sniper upgrades, outfits, enemy AI, mini-drone and large UAV controls, and existing save keys unless a migration is explicitly added.

## Quality tiers
- Ultra: high-resolution textures, high-detail meshes, advanced shadows and effects for flagship devices such as Galaxy S24 Ultra.
- High: balanced detail and effects.
- Balanced: reduced render scale, shadows, particles and view distance.
- Performance: stable frame pacing and lower memory use.
The runtime must choose safe defaults and allow manual selection. Adaptive changes must not unexpectedly change gameplay or controls.

## Development stages
1. **Asset and rendering foundation:** audit existing GLB/FBX assets, shaders, materials, texture formats, import settings, URP renderer and memory budget. Add a real character animation/rig path before replacing the procedural fallback.
2. **Soldier presentation:** rigged animated player/enemy models, readable silhouettes, outfit integration, LODs, correct materials and animation states.
3. **Weapon presentation:** detailed weapon meshes/materials, correct hand/weapon alignment, optics, ADS camera behavior, recoil and reload animation. Preserve stats and progression.
4. **World/map:** replace the small prototype arena progressively with modular military island regions, terrain, roads, buildings, foliage, airport/port/base and occlusion/LOD strategy.
5. **Vehicles and combat:** implement drivable vehicles only with validated physics, controls, camera and mobile UI; prioritize cars first, then other vehicle classes.
6. **Effects/audio/UI:** scalable muzzle flashes, impacts, explosions, smoke, ambient audio, clear HUD and match flow.
7. **Performance and validation:** profile CPU/GPU/memory, verify thermal behavior and frame pacing on target devices, test low and high tiers, run Android builds and inspect logs before publishing.

## Asset intake rules
- Use assets with clear redistribution/commercial-use rights and retain their licenses/attributions.
- Prefer optimized PBR textures, atlases, mesh LODs, ASTC texture compression where supported, and Addressables or downloadable content for optional high-resolution packs.
- Do not inflate the base APK with unused assets. A 3 GB installed footprint can be reached through useful high-quality content and optional packs, not padding.
- Every added asset must have a clear in-game use and a tested import/runtime cost.

## Acceptance gates
- No stage is considered complete from source edits alone.
- Build must succeed; inspect Unity logs and artifact.
- Verify no missing shaders/materials, broken player controls, missing UI buttons, weapon progression resets, outfit regressions or UAV regressions.
- Compare performance at each quality tier and confirm fallback behavior.
- Keep changes isolated on this branch until tested and reviewed.
