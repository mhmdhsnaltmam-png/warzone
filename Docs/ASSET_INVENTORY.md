# WAR ZONE asset inventory and 3 GiB gate

Branch: `feature/polish-models`
Last inventory: 2026-12-08
Rule (latest user instruction, 2026-12-08): 3 GiB is a maximum content budget, NOT a target. Never add filler assets. Do not start the final Android APK build until all major development and verification gates are complete. A separate compile-only CI workflow is permitted between phases.

## Current tracked binary game assets

The current Git tree contains 37 files matching common 3D model, texture, audio and animation extensions. Their combined size is **26,060,991 bytes (about 24.85 MiB)**. Four CC0 Poly Haven Asphalt 02 maps plus four maps each for forest ground, coastal sand/rocks, worn concrete, aerial rocks and rusty metal were imported.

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
| `Assets/WarZoneWorld/Materials/Forest_Ground_01/forrest_ground_01_diff_1k.jpg` | 833,711 | CC0 Forest ground diffuse (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Forest_Ground_01/forrest_ground_01_rough_1k.jpg` | 257,165 | CC0 Forest ground roughness (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Forest_Ground_01/forrest_ground_01_nor_gl_1k.jpg` | 1,428,763 | CC0 Forest ground normal (OpenGL) (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Forest_Ground_01/forrest_ground_01_arm_1k.jpg` | 296,969 | CC0 Forest ground packed ARM (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Coast_Sand_Rocks_02/coast_sand_rocks_02_diff_1k.jpg` | 839,184 | CC0 Coastal sand/rocks diffuse (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Coast_Sand_Rocks_02/coast_sand_rocks_02_rough_1k.jpg` | 627,223 | CC0 Coastal sand/rocks roughness (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Coast_Sand_Rocks_02/coast_sand_rocks_02_nor_gl_1k.jpg` | 1,265,458 | CC0 Coastal sand/rocks normal (OpenGL) (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Coast_Sand_Rocks_02/coast_sand_rocks_02_arm_1k.jpg` | 867,333 | CC0 Coastal sand/rocks packed ARM (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Concrete_Floor_Worn_001/concrete_floor_worn_001_diff_1k.jpg` | 118,806 | CC0 Worn concrete diffuse (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Concrete_Floor_Worn_001/concrete_floor_worn_001_rough_1k.jpg` | 181,942 | CC0 Worn concrete roughness (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Concrete_Floor_Worn_001/concrete_floor_worn_001_nor_gl_1k.jpg` | 110,906 | CC0 Worn concrete normal (OpenGL) (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Concrete_Floor_Worn_001/concrete_floor_worn_001_arm_1k.jpg` | 152,919 | CC0 Worn concrete packed ARM (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Aerial_Rocks_02/aerial_rocks_02_diff_1k.jpg` | 785,923 | CC0 Aerial rocks diffuse (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Aerial_Rocks_02/aerial_rocks_02_rough_1k.jpg` | 381,745 | CC0 Aerial rocks roughness (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Aerial_Rocks_02/aerial_rocks_02_nor_gl_1k.jpg` | 1,177,932 | CC0 Aerial rocks normal (OpenGL) (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Aerial_Rocks_02/aerial_rocks_02_arm_1k.jpg` | 211,113 | CC0 Aerial rocks packed ARM (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Green_Metal_Rust/green_metal_rust_diff_1k.jpg` | 212,088 | CC0 Rusty metal diffuse (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Green_Metal_Rust/green_metal_rust_rough_1k.jpg` | 124,360 | CC0 Rusty metal roughness (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Green_Metal_Rust/green_metal_rust_nor_gl_1k.jpg` | 121,379 | CC0 Rusty metal normal (OpenGL) (Poly Haven) |
| `Assets/WarZoneWorld/Materials/Green_Metal_Rust/green_metal_rust_arm_1k.jpg` | 108,674 | CC0 Rusty metal packed ARM (Poly Haven) |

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

- Tracked repository tree at this audit: 245 files, 237,868,524 bytes (about 226.85 MiB / 0.221 GiB total tracked repository content).
- Counted binary game assets above: about 24.85 MiB.
- Required threshold: 3 GiB of useful, real game assets.
- No build has been run. No Unity compilation or target-device profiling has been performed.
