# Approved candidate asset sources — 2026-12-08

This document records both a research shortlist and import status. The Poly Haven Asphalt 02, Forest Ground 01, Coast Sand Rocks 02, Concrete Floor Worn 001, Aerial Rocks 02 and Green Metal Rust 1K PBR texture sets have now been copied into WAR ZONE; the modular model packs remain candidates only. Before importing any pack, verify the upstream file list, exact per-pack license evidence, Unity compatibility, scale, materials, polygon counts, LODs, colliders and Android memory cost.

## Curated 3D source library

- Index: https://github.com/hakyong-tae/game-asset-library
- 3D files: https://github.com/hakyong-tae/game-asset-library-3d
- Source index snapshot used for this import: `hakyong-tae/game-asset-library-3d` commit `c60ded91ffc2df3bf6c5f1f6c8694505c9a7828d`.
- 3D source README: https://github.com/hakyong-tae/game-asset-library-3d
- License manifest: https://github.com/hakyong-tae/game-asset-library-3d/blob/main/LICENSES.md
- The library states that Kenney, Quaternius/KayKit, Poly Haven and selected OpenGameArt entries are CC0; only import entries whose `packs.json` record says CC0 and has source/license evidence. Do not import CC-BY icons without attribution or any non-CC0 pack.

## Candidate packs by gameplay role

| Role | Pack | License evidence / source | Approx. pack bytes | Notes |
|---|---|---|---:|---|
| City buildings | Kenney City Kit Commercial | CC0 — https://kenney.nl/assets/city-kit-commercial | 5,258,273 | Stylized modular city; suitable for blockout/prototype, not photoreal hero buildings |
| Industrial/harbor | Kenney City Kit Industrial | CC0 — https://kenney.nl/assets/city-kit-industrial | 5,764,654 | Warehouses/factory-style props for industrial district blockout |
| Roads | Kenney City Kit Roads | CC0 — https://kenney.nl/assets/city-kit-roads | 2,698,581 | Modular road layout and junction blockout |
| Modular buildings | Kenney Modular Buildings | CC0 — https://kenney.nl/assets/modular-buildings | 1,430,711 | Reusable modular structures |
| Rural buildings | Quaternius LowPoly Farm Buildings | CC0 — https://quaternius.itch.io/lowpoly-farm-buildings | 1,974,988 | Village/farm blockout |
| Nature | Kenney Nature Kit | CC0 — https://kenney.nl/assets/nature-kit | 7,813,612 | Trees, rocks and foliage; use instancing/LOD |
| Nature | Quaternius 150+ LowPoly Nature Models | CC0 — https://quaternius.itch.io/150-lowpoly-nature-models | 6,558,135 | Stylized trees/plants/rocks |
| Coast | Poly Haven Coast Sand Rocks 02 | CC0 — https://polyhaven.com/a/coast_sand_rocks_02 | 3,617,432 | PBR coastal ground material |
| Ground | Poly Haven Asphalt 02 | CC0 — https://polyhaven.com/a/asphalt_02 | 2,812,631 imported bytes | 1K PBR diffuse/roughness/normal/ARM set imported |
| Ground | Poly Haven Concrete Floor Worn 001 | CC0 — https://polyhaven.com/a/concrete_floor_worn_001 | 564,573 imported bytes | 1K PBR concrete surface |
| Rocks | Poly Haven Aerial Rocks 02 | CC0 — https://polyhaven.com/a/aerial_rocks_02 | 2,556,713 imported bytes | 1K PBR rocky terrain surface |
| Industrial | Poly Haven Green Metal Rust | CC0 — https://polyhaven.com/a/green_metal_rust | 566,501 imported bytes | 1K PBR weathered metal surface |
| Ground | Poly Haven Forest Ground 01 | CC0 — https://polyhaven.com/a/forrest_ground_01 | 2,816,608 imported bytes | 1K PBR diffuse/roughness/normal/ARM set imported |
| Vehicles | Kenney Car Kit | CC0 — https://kenney.nl/assets/car-kit | 5,936,362 | Stylized vehicles; handling and scale must be rebuilt |
| Boats | Kenney Watercraft Kit | CC0 — https://kenney.nl/assets/watercraft-kit | 2,194,150 | Watercraft prototype assets |
| Vehicles | OpenGameArt Vehicles Assets pt1 | CC0-listed entry — https://opengameart.org/content/vehicles-assets-pt1 | 5,783,587 | Inspect every file and source license evidence before use |

## Realism and mobile-performance policy

- Kenney/Quaternius packs are generally stylized or low-poly. They can fill out blockout and secondary props but must not be represented as PUBG-level realistic hero assets.
- Prefer Poly Haven PBR materials and suitably licensed realistic environment assets for ground, rocks, concrete, metal, vegetation and shoreline where file size and shader cost are acceptable.
- The island should use a restrained set of shared materials, compressed Android textures, LODs, instancing, distance streaming and simple collision meshes.
- Do not import every format of the same model. Prefer one Unity-supported format per asset to avoid duplicate payload.
- No asset pack contributes to the 3 GiB gate until its files are actually present in this repository, counted by bytes, and validated as useful and legally redistributable.

## Current status

- Research shortlist created; Six Poly Haven PBR material sets imported (24 1K maps, 12,916,224 bytes total) with per-pack CC0 records and Unity Editor texture-import settings. These cover asphalt, forest ground, coast sand/rocks, worn concrete, aerial rocks and rusty metal.
- All other candidate packs remain unimported and do not count toward the project inventory.
- Current project inventory is 37 binary asset files totaling 26,060,991 bytes (about 24.85 MiB).
- The 3 GiB target is not met. No Unity/Android build or Actions build workflow may be started before the user's gate is satisfied.
