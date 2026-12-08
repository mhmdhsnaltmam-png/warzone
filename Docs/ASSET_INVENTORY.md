# WAR ZONE asset inventory and 3 GiB gate

Branch: `feature/polish-models`
Last inventory: 2026-12-08
Rule: no Unity/Android build or Actions build workflow until development is complete and at least 3 GiB of useful, real assets are verified.

## Current tracked binary game assets

The current Git tree contains 17 files matching common 3D model, texture, audio and animation extensions. Their combined size is **15,957,398 bytes (about 15.22 MiB)**. Four CC0 Poly Haven Asphalt 02 PBR maps were imported in this continuation.

| Asset | Bytes | Purpose |
|---|---:|---|
| `Assets/WarZoneOutfits/YellowMummyOutfit_Humanoid.fbx` | 6,611,660 | Yellow mummy outfit model |
| `Assets/WarZoneOutfits/TacticalOutfit_Humanoid.fbx` | 5,706,812 | Tactical outfit model |
| `Assets/Resources/Tex/road.jpg` | 338,104 | Road texture |
| `Assets/Resources/Tex/ground.jpg` | 160,653 | Ground texture |
| `Assets/Resources/Guns/AssaultRifle2_1.fbx` | 52,108 | Weapon model |
| `Assets/Resources/Guns/Bullpup_1.fbx` | 48,748 | Weapon model |
| `Assets/Resources/Guns/SniperRifle_1.fbx` | 40,332 | Weapon model |
| `Assets/Resources/Guns/Shotgun_1.fbx` | 36,876 | Weapon model |
| `Assets/Resources/Guns/AssaultRifle_1.fbx` | 36,748 | Weapon model |
| `Assets/Resources/Guns/Pistol_1.fbx` | 36,428 | Weapon model |
| `Assets/Resources/Guns/Revolver_1.fbx` | 32,700 | Weapon model |
| `Assets/Resources/Guns/SubmachineGun_1.fbx` | 31,964 | Weapon model |
| `Assets/Resources/Kit/cars_tex.png` | 11,634 | Vehicle-kit texture |
| `Assets/WarZoneWorld/Materials/Asphalt_02/asphalt_02_diff_1k.jpg` | 731,707 | CC0 road diffuse/albedo map (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Asphalt_02/asphalt_02_rough_1k.jpg` | 544,032 | CC0 road roughness map (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Asphalt_02/asphalt_02_nor_gl_1k.jpg` | 1,240,122 | CC0 road normal map, OpenGL orientation (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Asphalt_02/asphalt_02_arm_1k.jpg` | 296,770 | CC0 packed AO/roughness/metallic map (Poly Haven) |

This extension-based inventory is not a complete Unity project-size report. Procedural meshes, source scripts and non-matching file types are not counted as binary assets here. Re-run the inventory after every asset import.

## Remaining production asset groups

- [ ] Full island terrain: heightmaps, terrain layers, coast, water and biome masks.
- [ ] Modular city/village/airport/harbor/military-base buildings, interiors, collision and LOD variants.
- [ ] Vegetation, rocks, roads, decals and environmental props.
- [ ] Rigged player/enemy character meshes, validated Humanoid avatars and animation sets.
- [ ] Drivable cars, armored vehicles, boats and selected aircraft with optimized meshes.
- [ ] Large UAV and quadcopter production models, rotor details, materials and effects.
- [ ] Weapon meshes, attachments, scopes, reload/inspect animations and materials.
- [ ] Audio: engines, rotor loops, weapons, footsteps, ambience and impacts.
- [ ] VFX: muzzle flashes, impact effects, explosions, smoke, dust and weather.
- [ ] Full-island overview map artwork and landmark/road metadata.

## Asset acceptance rules

For each imported package record: source URL, creator, license, download date, original package name, imported files, total bytes, texture dimensions/formats, polygon counts, LODs, rig/animation validation, collider setup and Android import/compression settings.

Do not count duplicate copies, empty files, padding, arbitrary archives, cache files, generated Library data, or unrelated files toward the 3 GiB target. Prefer licensed or original assets; never use ripped PUBG assets.

## Current verified progress

- Tracked repository tree at this audit: 220 files, 227,755,616 bytes (about 217.06 MiB / 0.212 GiB total tracked repository content).
- Counted binary game assets above: about 15.22 MiB.
- Required threshold: 3 GiB of useful, real game assets.
- No build has been run. No Unity compilation or target-device profiling has been performed.
