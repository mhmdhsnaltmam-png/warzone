#!/usr/bin/env python3
"""Fast source-level smoke checks for WAR ZONE; not a Unity compile or gameplay test."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
checks = {
    ".github/workflows/build-android.yml": [
        "Source smoke checks",
        "Build",
    ],
    ".github/workflows/ci-compile-check.yml": [
        "WAR ZONE CI Compile Check",
        "workflow_dispatch",
        "Unity editor compile and asset import (no APK)",
        "-batchmode -nographics -quit",
        "unity-compile.log",
        "Download and stage Phase 1 character assets",
        "Phase1AssetImporter.Prepare",
        "phase1-prepared-character-prefabs",
        "RageAgainstThePixel/unity-setup@v1",
    ],
    "Assets/WarZoneOutfits/ASSET_SOURCES.md": [
        "100Avatars R1", "CC0 1.0", "WhiteMummyOutfit_Humanoid.fbx",
        "IvoryLinen",
        "Quaternius Universal Animation Library",
        "KayKit Adventurers Character Pack 1.0",
        "Military RTS Character candidates",
        "Poly Haven",
    ],
    "Assets/Editor/Phase1AssetImporter.cs": [
        "OUTFIT_REJECTED", "no_skinned_mesh_renderer",
        "AddFirstPersonArms", "ArmWeight", "FIRST_PERSON_ARMS_OK", "importer.isReadable",
        "missing_mesh_or_root_bone_or_bone_bindings",
        "skin.sharedMesh.bindposes.Length != bones.Length", "moves.ApplyOverrides", "armMesh.indexFormat", "OUTFIT_OK",
    ],
    "Assets/Scripts/Core/Phase1CharacterFactory.cs": [
        "Rejecting non-skinned character prefab",
        "skin.sharedMesh.vertexCount <= 0", "skin.sharedMesh.subMeshCount <= 0",
        "bool hasMaterial = false", "if (!hasMaterial) continue;",
        "invalid skin bone bindings",
        "valid Humanoid Animator Controller",
        "AnimatorCullingMode.CullUpdateTransforms",
    ],
    "Assets/Scripts/Core/AdaptiveGraphics.cs": [
        "class AdaptiveGraphics", "DetectHardwareCeiling", "FrameBudget.Resolve(", "FrameBudget.Slow(", "FrameBudget.Recovery(",
        "ApplyProfile", "SetUserQuality", "SetTargetFps",
        "resolutionScalingFixedDPIFactor", "fpsAverage",
    ],
    "Assets/Scripts/FX/Fx.cs": [
        "class Fx", "public static void Burst", "public static void Muzzle",
        "public static void Impact", "public static void Explosion",
        "Mobile devices use one short flash only",
        "Two bursts retain a fireball and smoke",
        "dynamic point light on mobile",
        "SingleBurst = new ParticleSystem.Burst[1]",
        "GradientColorKey[] GradientColors",
        "GradientAlphaKey[] GradientAlphas",
        "LifetimeGradient = CreateLifetimeGradient()",
        "GrowCurve = AnimationCurve.Linear",
        "ShrinkCurve = AnimationCurve.Linear",
        "e.SetBursts(SingleBurst)",
        "col.color = LifetimeGradient",
        "const int VoiceCount = 16",
        "static void EnsureVoicePool()",
        "static AudioSource AcquireVoice()",
        "Object.DontDestroyOnLoad(voiceRoot)",
        "var a = AcquireVoice()",
        "voiceStartedAt[index] = Time.unscaledTime",
        "const int TracerPoolSize = 16",
        "static void EnsureTracerPool()",
        "static void UpdateTracers(float now)",
        "Object.DontDestroyOnLoad(tracerRoot)",
        "line.sharedMaterial = material",
        "tracerExpiry[chosen] = now + .04f",
        "nextTracer = (chosen + 1) % TracerPoolSize",
    ],
    "Assets/Scripts/Core/FrameBudget.cs": [
        "static class FrameBudget", "static int Resolve(", "static float Recovery(",
        "static bool Slow(", "ceiling >= 3 ? 60 : ceiling == 2 ? 45 : 30",
    ],
    "Assets/Scripts/Player/CameraClearance.cs": [
        "static class CameraClearance", "Physics.SphereCast(", "Physics.CheckSphere(",
        "Physics.Raycast(", "Physics.queriesHitBackfaces = false", "finally",
    ],
    "Assets/Scripts/Player/CameraRig.cs": [
        "class CameraRig", "CameraClearance.Reach(", "CameraClearance.Offset(",
        "obstruction.Resolve(requested, clear, blendDt)", "cam.transform.SetPositionAndRotation(",
        "smoothDist", "aimK",
    ],
    "Assets/Scripts/Core/Phase1CharacterFactory.cs": [
        "class Phase1CharacterFactory", "Resources.Load<GameObject>(\"WarZonePhase1/\" + resourceName)",
        "Rejecting non-skinned character prefab", "invalid skin bone bindings",
        "valid Humanoid Animator Controller", "skin.updateWhenOffscreen = false",
        "AnimatorCullingMode.CullUpdateTransforms",
    ],
    "Assets/Scripts/Core/KitModels.cs": [
        "class KitModels", "mesh.RecalculateBounds()",
        "Kit meshes are immutable after creation", "mesh.UploadMeshData(true)",
    ],
    "Assets/Scripts/Core/GameBootstrap.cs": [
        "class GameBootstrap", "AddComponent<AdaptiveGraphics>()",
        "BuildWorld(root)", "BuildPlayer(root)", "EnemyDirector",
    ],
    "Assets/Scripts/Core/GlbLoader.cs": [
        "class GlbLoader", "Decorative GLB props (trees, distant landmarks, track pieces)",
        "if (!collider)", "ShadowCastingMode.Off", "receiveShadows = false",
    ],
    "Assets/Scripts/Core/ShowcaseProps.cs": [
        "class ProximityProp", "if (d < near * near)",
        "Reuse the parsed instance when the player returns",
        "inst.SetActive(true)", "Keep the instance cached but inactive", "inst.SetActive(false)",
    ],
    "Assets/Scripts/UI/ReticleLibrary.cs": [
        "class ReticleLibrary", "Reticles/ret_", "public const int Count = 16", "static Sprite Load(",
    ],
    "Assets/Scripts/UI/ScopeOverlay.cs": [
        "Resources.Load<Texture2D>(\"Reticles/scope_frame\")", "ReticleLibrary.Build(",
        "class ScopeOverlay", "Optic.Scope8", "Optic.Acog", "FitMask", "raycastTarget = false",
    ],
    "Assets/Scripts/Weapons/WeaponSystem.cs": [
        "class WeaponSystem", "void UpdateScopeView()", "soldier.ApplyArmIK(", "usedArmRig", "void RestoreScopeView()", "UpgradeCurrent", "ReloadRoutine", "soldier.PlayFireAnimation()",
        "float rangeSq = range * range", "float bestDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad)",
        "Vector3.Dot(forward, to) * invDist", "Compare cosine values instead of Vector3.Angle",
        "GunModels.Build(s, out muzzle)", "return real;",
        "FindAssist", 'hit.collider.name == "Head"', "EnemyAI.All",
        "index < slots.Length ? slots[index] : null", "if (slots == null) return;",
        "c == null || c.s == null || c.muzzle == null",
        "holder == null || modelRoot == null",
        "float gripZ = Mathf.Clamp(Current.s.bodyLen * .3f, .05f, .16f)",
        "Vector3 gripOffset = new Vector3(0f, .12f, -gripZ)",
        "holder.SetPositionAndRotation(weaponPosition, r)",
        "readonly Collider[] explosionHits = new Collider[128]",
        "explosionSeen.Clear()", "Physics.OverlapSphereNonAlloc",
        "ApplyExplosionDamage", "Preserve correctness in unusually dense scenes",
    ],
    "Assets/Scripts/Weapons/GunModels.cs": [
        "class GunModels", "Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true)",
        "inst.transform.InverseTransformPoint(corner)", "skinned renderers rather than MeshFilters.",
        "GetComponentsInChildren<Renderer>(true)", "var smr = r as SkinnedMeshRenderer",
        "if (smr != null) sourceMesh = smr.sharedMesh",
    ],
    "Assets/Scripts/UI/GameUI.cs": [
        "class GameUI", "BuildControls()", "BuildHud()", "BuildPause()",
        "BuildDead()", "SetFlight(bool f)",
    ],
    "Assets/Scripts/Player/PlayerController.cs": [
        "class PlayerController", "void Update()",
        "public float HorizontalSpeed => cc != null ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f",
        "if (inp.sqrMagnitude < .0144f) inp = Vector2.zero",
        "Squared dead-zone check avoids a square root on every movement frame",
    ],
    "Assets/Scripts/Enemy/EnemyAI.cs": [
        "enum EnemySkill",
        "fovDot = Mathf.Cos(fov * .5f * Mathf.Deg2Rad)", "Vector3.Dot(transform.forward, flatTo)", "flatLengthSq > .0001f",
        "float distanceSq = to.sqrMagnitude", "distanceSq < maxSight * maxSight",
        "bool closeRange = distanceSq < 49f", "forwardDot * forwardDot > fovDot * fovDot * flatLengthSq",
        "float dirSq = dir.sqrMagnitude", "float dirInv = 1f / Mathf.Sqrt(dirSq)",
        "float mdSq = md.sqrMagnitude", "md * mdInv, mdSq * mdInv",
        "float distSq = toP.sqrMagnitude", "float invDist = 1f / Mathf.Sqrt(distSq)",
        "Vector3 toward = toP * invDist", "Reuse one normalized direction for strafe and range correction",
        "MoveSpeedHash = Animator.StringToHash(\"MoveSpeed\")", "SetFloat(MoveSpeedHash", "enum EnemyState", "NotifyGunshot",
        "DoCombat", "FindCover", "DieRoutine", "PlayEnemyTrigger", "hasFireTrigger", "hasHitTrigger",
        "perceptionInterval", "Random.Range(.18f, .26f)",
        "nextSee = now + perceptionInterval",
        "hitTransform == pt", "hitTransform.IsChildOf(pt)",
        "Vector3 steerInput, steerHeading", "now < nextSteerProbe",
        "Vector3.Dot(steerInput, dir) > .9063f",
        "nextSteerProbe = now + Random.Range(.10f, .16f)",
        "float animationInterval = distanceSq > 80f * 80f ? .08f",
        "distanceSq > 40f * 40f ? .04f : 0f",
        "Animate(animationClock)",
        "PlayEnemyTrigger(\"Fire\", hasFireTrigger)", "PlayEnemyTrigger(\"Hit\", hasHitTrigger)",
        "class EnemyDirector", "SpawnWave",
        "FindEncounterPoint", "IsEncounterPointClear", "minDistance = 26f", "maxDistance = 42f",
        "No clear spawn point found; skipped enemy",
        "Phase1CharacterFactory.Attach(", 'GlbLoader.Spawn("Enemy_Soldier"', 'Pivot("Head"',
        "realEnemyHasValidHumanoidSkin", "avatar.isValid && realEnemyAnimator.avatar.isHuman",
        "ENEMY_REAL_MODEL_OK", "ENEMY_REAL_MODEL_REJECTED; using imported static soldier",
        "realEnemyRoot", "realEnemyBaseRotation",
        "void ConfigureMovementController()", "void ApplyMovement(float dt)",
        "enemyController.Move(", "enemyController.center = Vector3.up * (EnemyCapsuleHeight * .5f)",
        "candidate.y = IslandTerrainStreamer.SampleHeight(candidate.x, candidate.z)",
        "desiredVelocity = Vector3.zero",
        "float animationReferenceSpeed = state == EnemyState.Combat",
        "Mathf.Clamp01(currentMoveSpeed / Mathf.Max(.01f, animationReferenceSpeed))",
        "runningState ? 10f : 6f",
    ],
    "Assets/Scripts/UI/GameUI.Wardrobe.cs": [
        "ShowWardrobe()", "0,5,6,7,8,9,10,11,12,13,14", "LoadOriginalPortraits()", "SetOutfitSelection(id)",
    ],
    "Assets/Scripts/Player/SoldierModel.cs": [
        "class SoldierModel",
        "MoveSpeedHash = Animator.StringToHash(\"MoveSpeed\")", "SetFloat(MoveSpeedHash", '"Hero" + outfit', "NormalizeOutfit", "PlayFireAnimation", "CacheRealAnimatorTriggers",
        "id >= 5 && id <= 14", "SetOutfit",
        'SwapRealModel("PlayerSoldier")', "SwapRealModel(requestedModel)",
        "Phase1CharacterFactory.Attach(", 'GlbLoader.Spawn("Enemy_Soldier"',
        "usingRealModel", "realModelRenderers", "ApplyRealOutfitTint",
        "realModelRoot", "realModelBaseRotation", "realModelRoot.localRotation = realModelBaseRotation",
        "public bool HasArmRig", "static void SolveTwoBone(", "keepMaterialColor",
        "float stanceSpeed = pc.stance == Stance.Prone ? pc.proneSpeed :",
        "float targetMove = Mathf.Clamp01(pc.HorizontalSpeed / maxAnimationSpeed)",
        "realAnimator.SetFloat(MoveSpeedHash, gait, .065f, dt)", "Mathf.InverseLerp(walk, pc != null ? pc.sprintSpeed : 6.6f, speed)", "Vector2 mi = pc.TravelDirection;",
        "root.localPosition = Vector3.zero",
        "void RefreshWeaponAnchor()", "WeaponAnchor = null;",
        "HumanBodyBones.RightHand", "RightHandWeaponAnchor",
        'block.SetColor("_BaseColor", tint)',
        "CacheFirstPersonArms", "FirstPersonArmsMesh_", "r.enabled = !v",
        "firstPersonArmsRenderers", "if (isFirstPersonArm)",
        "void LogOutfitApplied()", "OUTFIT_APPLIED id=", "enabledRenderers=",
        "firstPersonArms=", "OUTFIT_HAS_NO_ENABLED_RENDERERS",
    ],
    "Assets/Scripts/Core/UavFlight.cs": [
        "class UavFlight", "missileAmmo = 80", "bombAmmo = 60",
        "LaunchMissile()", "DropBomb()", "Scan()", "CAM: FPV", "CAM: CHASE",
    ],
    "Assets/Scripts/Core/MiniDroneSystem.cs": [
        "class MiniDroneSystem", "Charges { get; private set; } = 10",
        "TryLaunch()", "ResetCharges()",
    ],
    "Assets/Scripts/Core/MiniDroneProjectile.cs": [
        "class MiniDroneProjectile", "void Detonate()",
        "maxDamage = 240f", "minDamage = 160f",
    ],
}

errors = []
for hero in range(5, 15):
    for suffix, header in (("_Humanoid.fbx", b"Kaydara FBX Binary"), (".jpg", b"\xff\xd8")):
        asset = ROOT / f"Assets/WarZoneOutfits/Hero{hero}{suffix}"
        if not asset.is_file():
            errors.append(f"Missing {asset.name}")
        else:
            with asset.open("rb") as source:
                if source.read(len(header)) != header:
                    errors.append(f"Invalid {asset.name}")
if (ROOT / "Assets/Scripts/Player/WardrobeSkin.cs").exists():
    errors.append("Retired donor-skin component still present")
for rel in ("Assets/Scripts/UI/GameUI.cs", "Assets/Scripts/Player/SoldierModel.cs",
            "Assets/Scripts/Core/Phase1CharacterFactory.cs", "Assets/Editor/Phase1AssetImporter.cs"):
    code = (ROOT / rel).read_text(encoding="utf-8")
    if any(token in code for token in ("PharaohOutfit", "RoyalHeadcloth", "الفرعوني")):
        errors.append(rel + ": retired costume returned")
if (ROOT / "Assets/Scripts/Player/RoyalHeadcloth.cs").exists():
    errors.append("Retired accessory still present")
for script in ("Player/SoldierModel", "Enemy/EnemyAI", "Net/NetLobby", "Net/NetWeaponSync", "Weapons/WeaponSystem"):
    source = (ROOT / ("Assets/Scripts/" + script + ".cs")).read_text(encoding="utf-8")
    if "Gfx.Prim(" in source or "GameObject.CreatePrimitive(" in source:
        errors.append(script + ": placeholder model returned")
for script in ("GameBootstrap", "IslandDistrictBuilder"):
    source = (ROOT / ("Assets/Scripts/Core/" + script + ".cs")).read_text(encoding="utf-8")
    if "KitModels." in source or "carC[" in source or "BuildDistrictVehicles(" in source:
        errors.append(script + ": old vehicles returned")
if (ROOT / "Assets/Resources/Kit/Cars").exists() or (ROOT / "Assets/Resources/Kit/Buildings").exists():
    errors.append("Old vehicle or building pack under Resources")
print("WAR ZONE SOURCE SMOKE CHECK")
print("===========================")
for rel, tokens in checks.items():
    path = ROOT / rel
    if not path.is_file():
        errors.append(f"MISSING FILE: {rel}")
        continue
    source = path.read_text(encoding="utf-8")
    missing = [token for token in tokens if token not in source]
    if missing:
        errors.append(f"{rel}: missing expected markers: {', '.join(missing)}")
    else:
        print(f"PASS {rel} ({len(tokens)} system markers)")

# Imported character root position is owned by CharGroundSnap only.
for rel, forbidden in (
    ("Assets/Scripts/Player/SoldierModel.cs", "realModelRoot.localPosition ="),
    ("Assets/Scripts/Enemy/EnemyAI.cs", "realEnemyRoot.localPosition ="),
):
    source = (ROOT / rel).read_text(encoding="utf-8")
    if forbidden in source:
        errors.append(f"{rel}: competing imported-root position writer detected")

# Enemy root movement must pass through CharacterController collision.
enemy_source = (ROOT / "Assets/Scripts/Enemy/EnemyAI.cs").read_text(encoding="utf-8")
if "transform.position += mv;" in enemy_source or "transform.position = position;" in enemy_source:
    errors.append("EnemyAI.cs: direct root movement writer returned")
if enemy_source.count("enemyController.Move(") != 1:
    errors.append("EnemyAI.cs: expected one CharacterController movement call")

# Lightweight delimiter validation catches accidental truncation/unbalanced
# braces. Unity's own compiler remains the authoritative compile check.
def delimiter_error(source):
    pairs = {")": "(", "]": "[", "}": "{"}
    stack = []
    i = 0
    state = "code"
    while i < len(source):
        ch = source[i]
        nxt = source[i + 1] if i + 1 < len(source) else ""
        if state == "line":
            if ch == "\n":
                state = "code"
        elif state == "block":
            if ch == "*" and nxt == "/":
                state = "code"
                i += 1
        elif state == "string":
            if ch == "\\":
                i += 1
            elif ch == '"':
                state = "code"
        elif state == "char":
            if ch == "\\":
                i += 1
            elif ch == "'":
                state = "code"
        else:
            if ch == "/" and nxt == "/":
                state = "line"
                i += 1
            elif ch == "/" and nxt == "*":
                state = "block"
                i += 1
            elif ch == '"':
                state = "string"
            elif ch == "'":
                state = "char"
            elif ch in "([{":
                stack.append((ch, i))
            elif ch in ")]}":
                if not stack or stack[-1][0] != pairs[ch]:
                    return f"unexpected {ch} at character {i}"
                stack.pop()
        i += 1
    if state in ("block", "string", "char"):
        return f"unterminated {state}"
    if stack:
        return f"unclosed {stack[-1][0]} at character {stack[-1][1]}"
    return None

cs_files = sorted((ROOT / "Assets/Scripts").rglob("*.cs"))
if not cs_files:
    errors.append("No C# source files found under Assets/Scripts")
else:
    bad = []
    for path in cs_files:
        issue = delimiter_error(path.read_text(encoding="utf-8"))
        if issue:
            bad.append(f"{path.relative_to(ROOT)}: {issue}")
    if bad:
        errors.extend(bad)
    else:
        print(f"PASS delimiter scan ({len(cs_files)} C# files)")

if errors:
    print("\nFAILED CHECKS:")
    for error in errors:
        print(f"- {error}")
    sys.exit(1)

print("\nRESULT: PASS — source structure only; Unity compilation and device gameplay require separate validation.")

