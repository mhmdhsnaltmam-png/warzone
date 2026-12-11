# WarZone — DEVELOPMENT_STATUS

Working branch: `release/merged-test` (never touch `main`). Owner tests every build on device and sends video.

## Verified on device (build 48629844327)
- Soldiers and enemies visible, enemies shoot, mini-drone HUD works, terrain spawn fine.

## Done, NOT yet run on device
- CharGroundSnap continuous foot grounding (soldiers rising when firing).
- Enemy movement via CharacterController, animation speed from real velocity, spawn on terrain height.
- Headshot detection through the movement capsule (`HitHead`), corpse capsule disabled on death.

## Open
1. Rifle not visible in player's hand (weapon anchor diagnostics exist in DEV panel).
2. Player soldier renders white (tint not applied to textureless model).
3. Garbled Arabic toast at top of drone view.
4. Enemy damage too high (player dies < 1 min).
5. No crouch/prone/reload animations; Pharaoh / white mummy missing.
6. No loot, safe zone, parachute, menu, drivable vehicles, scopes.
7. Performance not measured on device.

## Protected (behavior must not change)
Prop_UAV.bytes, MiniDroneProjectile.cs, MiniDroneSystem.cs, UavFlight.cs.
