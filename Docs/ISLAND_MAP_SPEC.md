# WAR ZONE — Island map production specification

Status: design specification only. The final island map is NOT implemented yet.
Working branch: `feature/polish-models`.

## Design target

Create a coherent, navigable battle-royale island with recognizable districts and a readable tactical map. The current 450m test arena and circular enemy radar are prototypes, not the final island.

Proposed world footprint: 4km × 4km, split into 500m streaming cells. Keep the final footprint adjustable after profiling; do not instantiate every district, interior, prop, or foliage object at once.

## District plan

1. **Central city** — dense mid-rise blocks, alleys, courtyards, rooftops, shops and enterable interiors.
2. **Airport** — runway, taxiways, hangars, terminal, control tower and service roads.
3. **Harbor** — docks, cranes, warehouses, containers, shoreline and boat access.
4. **Military base** — barracks, radar installation, bunkers, vehicle sheds and guarded perimeter.
5. **Rural villages** — small compounds, farms, water tanks, dirt roads and scattered loot buildings.
6. **Mountain region** — ridgelines, pass roads, rock cover, lookout points and limited vegetation.
7. **Forest region** — mixed tree clusters, clearings, trails and visibility-aware foliage density.
8. **Coast and beaches** — beaches, cliffs, coves and connected road/boat approaches.

## Map/HUD requirements

- Keep the combat crosshair and all interactive controls out of the screen center.
- Retain the compact edge-anchored tactical radar for nearby contacts.
- Add a separate full-screen island map opened from a dedicated edge button; the map itself must not cover or move combat controls permanently.
- The full map must share the same world-coordinate system as the terrain and show roads, named districts, landmarks, player heading, teammates when supported, enemy pings only when legitimately revealed (enemy has line of sight to the player, or a UAV scan has revealed the enemy for its timed duration), and the active safe-zone circle.
- Provide zoom and pan with touch gestures, plus a clear close/back control.
- Safe-zone state must be driven by gameplay data, not a decorative map-only circle.
- Use a static low-resolution overview texture plus vector/mesh overlays for dynamic markers; avoid a full-resolution animated map texture.

## Performance and streaming gates

- Stream terrain, buildings, interiors and foliage by distance/cell. Unload or pool distant detail.
- Use LOD groups, GPU instancing where supported, occlusion culling, baked/static lighting where practical, compressed textures and mobile-friendly shader variants.
- Keep collision meshes simpler than render meshes. Do not put colliders on decorative foliage or tiny details.
- Limit active interior lights and shadow-casting lights; use a small number of important real-time shadows.
- Profile draw calls, triangles, memory, loading spikes, CPU/GPU frame time and thermal behavior on the target phone before increasing density.
- Do not claim a stable FPS target until measured on device.

## Asset acceptance checklist

- [ ] Licensed terrain/biome source or original terrain sculpt with documented provenance.
- [ ] Terrain heightmap, splat/biome masks, road network and shoreline data.
- [ ] Modular buildings with interiors, collision meshes and LODs.
- [ ] Airport, harbor, military-base and village landmark sets.
- [ ] Optimized vegetation, rocks, props and decals.
- [ ] Overview map texture and district/road/landmark metadata using the same world coordinates.
- [ ] Safe-zone visualization connected to the actual match state.
- [ ] Android texture/import settings and asset/license manifest.

## Non-negotiable release gate

The user requires at least 3 GB of useful, real game assets before any Unity/Android build or GitHub Actions build workflow is started. Do not satisfy this with padding, empty files, duplicated assets or arbitrary archives. Keep a verified asset inventory with actual byte sizes and provenance. No build is permitted until the full development scope is complete and this asset gate is met.
