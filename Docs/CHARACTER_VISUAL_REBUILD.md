# Character Visual Rebuild — Production Gate

**Branch:** `development/soldier-visual-pass`  
**Status:** approved scope; implementation and device validation still pending.

## User-approved visual direction

Replace the current primitive-built player and enemy bodies with production-quality, rigged 3D character assets. The user explicitly accepts a large install (up to approximately 3 GB) in exchange for substantially better visual quality. This is not permission to waste memory: assets must still be imported and packaged deliberately for Android.

## What must be retired

- The cube/sphere/capsule body construction in `SoldierModel.Build`.
- The primitive body construction in `EnemyAI.BuildModel`.
- The primitive-only Pharaoh and mummy outfit construction.
- Any placeholder fallback that silently presents a primitive soldier as the finished character.

Do not delete these implementations until their replacements compile and the new player/enemy prefabs are wired in. Once the new path is verified, remove the obsolete visual builders and their unused materials/assets.

## What must remain intact

- PlayerController movement, stance, health, camera, weapon system, hitboxes and collision.
- EnemyAI perception, state machine, health, damage, difficulty, spawn director and death handling.
- Weapon inventory, ammo, M4 Ice and Ice Sniper, five-level progression, scopes, reload and headshot logic.
- Outfit selection and saved selection, touch UI, UAV, missiles, bombs and small drone controls.
- Adaptive graphics and existing save keys unless a migration is required.

The visual rig must be a child/presentation layer; it must not replace gameplay colliders or alter combat origins without regression tests.

## Character asset requirements

### Player and enemy base characters
- Real human-proportioned high-quality 3D meshes; no primitive-built body.
- Humanoid skeleton with validated bone hierarchy and retargetable animations.
- PBR materials and authored normal/roughness/metallic maps where available.
- Correct scale, forward axis, bind pose, root motion policy and weapon hand sockets.
- Separate gameplay collider/hitbox hierarchy retained independently of render mesh.
- Player and enemy variants share a tested rig/animation contract where possible.

### Animation set
Idle, walk, sprint, start/stop, turn, jump/land, crouch, prone, aim, fire, reload, hit reaction and death. Missing clips must be reported; do not claim an animation exists merely because a rig imports.

### Outfits
- Tactical military operator: helmet, plate carrier, pouches, backpack, gloves, knee protection and boots.
- Pharaoh: purpose-built high-quality costume mesh/materials, not colored cubes attached to the old body.
- White mummy and yellow mummy: layered bandage materials/geometry with believable wrapping and silhouette.
- Outfit switching must not rebuild or damage the gameplay rig, hitboxes or weapon sockets.

## Asset intake and validation

The repository audit identified two soldier GLB assets in the existing Real resource set, but their presence does not prove that they are rigged, animation-ready or suitable as the player model. Inspect both assets before choosing them. If either is unsuitable, replace it with a properly licensed, Android-compatible rigged asset. Record source, license, polygon count, texture sizes, skeleton/animation contents and import settings for every production asset.

Never download or package ripped PUBG Mobile assets. Use original or properly licensed assets with documented redistribution rights.

## Android performance and packaging

- Use LOD groups (at least high/medium/low where the source supports it).
- Use texture compression suitable for Android and avoid duplicating shared materials.
- Keep high-resolution source textures in the project only when required; ship platform-compressed textures.
- Enable distance-based character detail and scalable shadows.
- Measure memory, GPU frame time, CPU frame time and thermal behavior on the target phone.
- A 3 GB allowance is a ceiling the user is willing to accept, not a target or guarantee. Actual APK/AAB size depends on imported assets and Unity build settings.

## Acceptance gates

1. Asset inspection report proves rig, materials, scale and license.
2. Player model appears correctly in game with all four outfit selections.
3. Enemy models render correctly while existing AI and health behavior remain unchanged.
4. Weapon attachment, aim pose, reload, crouch and prone are visually correct.
5. Unity Android build succeeds and source smoke checks pass.
6. User tests the APK on the Itel device; no merge to `main` until the user approves the result.

**Current truth:** the audited implementation still builds primitive player and enemy models. This document defines the approved replacement; it does not claim that the replacement has already been implemented.
