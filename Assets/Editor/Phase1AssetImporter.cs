#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// Imports Phase 1 Humanoid rigs and builds runtime-ready character prefabs/controllers.
    public static class Phase1AssetImporter
    {
        const string SourceRoot = "Assets/WarZonePhase1/Source";
        const string ResourcesRoot = "Assets/Resources/WarZonePhase1";

        [MenuItem("WAR ZONE/Prepare Phase 1 Characters")]
        public static void Prepare()
        {
            Directory.CreateDirectory(ResourcesRoot);
            LogSourceImageFiles();
            PrepareCharacter("Player", "PlayerSoldier_Humanoid", "PlayerSoldier_CoreAnimations", "PlayerSoldier_CombatStates");
            PrepareCharacter("Enemy", "EnemySoldier_Humanoid", "EnemySoldier_CoreAnimations", "EnemySoldier_CombatStates");
            // كل الازياء يجب ان تكون FBX مستقلة ذات Humanoid Avatar صالح؛ لا ننشئ Rig وهمياً.
            PrepareOutfit("PharaohOutfit");
            PrepareOutfit("WhiteMummyOutfit");
            PrepareOutfit("YellowMummyOutfit");
            PrepareOutfit("TacticalOutfit");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("PHASE1_CHARACTERS_PREPARED");
        }

        // الأزياء ذات العظام تستخدم حركات اللاعب نفسها (Humanoid retargeting).
        static void PrepareOutfit(string name)
        {
            try
            {
                string path = "Assets/WarZoneOutfits/" + name + "_Humanoid.fbx";
                if (!File.Exists(path)) { Debug.LogWarning("Outfit missing: " + path); return; }
                ConfigureHumanoid(path, null, false);
                Avatar avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ResourcesRoot + "/PlayerSoldier.controller");
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (avatar == null || !avatar.isValid || !avatar.isHuman || controller == null || model == null)
                {
                    Debug.LogWarning("OUTFIT_REJECTED " + name +
                        " reason=invalid_humanoid_avatar_or_missing_controller_or_model");
                    return;
                }

                // A valid Humanoid Avatar alone is not enough: reject static meshes and
                // incomplete skin bindings instead of reporting a false successful outfit import.
                SkinnedMeshRenderer[] skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins == null || skins.Length == 0)
                {
                    Debug.LogWarning("OUTFIT_REJECTED " + name + " reason=no_skinned_mesh_renderer");
                    return;
                }

                int validSkinCount = 0;
                foreach (SkinnedMeshRenderer skin in skins)
                {
                    if (skin == null || skin.sharedMesh == null || skin.rootBone == null ||
                        skin.bones == null || skin.bones.Length == 0)
                        continue;

                    bool allBonesPresent = true;
                    foreach (Transform bone in skin.bones)
                    {
                        if (bone == null) { allBonesPresent = false; break; }
                    }
                    if (allBonesPresent) validSkinCount++;
                }

                if (validSkinCount == 0)
                {
                    Debug.LogWarning("OUTFIT_REJECTED " + name +
                        " reason=missing_mesh_or_root_bone_or_bone_bindings");
                    return;
                }

                GameObject instance = UnityEngine.Object.Instantiate(model);
                instance.name = name;
                Animator animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                    Debug.LogWarning("OUTFIT_REJECTED " + name + " reason=invalid_prefab_animator_avatar");
                    return;
                }

                AddFirstPersonArms(instance, avatar, name);
                PrefabUtility.SaveAsPrefabAsset(instance, ResourcesRoot + "/" + name + ".prefab");
                UnityEngine.Object.DestroyImmediate(instance);
                Debug.Log("OUTFIT_OK " + name + " skinnedMeshes=" + validSkinCount +
                    " avatar=" + avatar.name);
            }
            catch (Exception e) { Debug.LogWarning("Outfit failed " + name + ": " + e.Message); }
        }

        static void PrepareCharacter(string key, string rigName, params string[] animationNames)
        {
            string rigPath = FindFbx(rigName);
            if (string.IsNullOrEmpty(rigPath))
                throw new FileNotFoundException("Phase 1 rig FBX not found: " + rigName);

            ConfigureHumanoid(rigPath, null, false);
            LogMaterialDiagnostics(rigPath, "[PHASE1-MAT]");
            LogTextureExtraction(rigPath, rigName);
            Avatar avatar = AssetDatabase.LoadAssetAtPath<Avatar>(rigPath);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException("Invalid Humanoid Avatar: " + rigPath);

            var clips = new List<AnimationClip>();
            foreach (string animationName in animationNames)
            {
                string path = FindFbx(animationName);
                if (string.IsNullOrEmpty(path))
                    throw new FileNotFoundException("Phase 1 animation FBX not found: " + animationName);
                ConfigureHumanoid(path, avatar, true);
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    var clip = asset as AnimationClip;
                    if (clip != null && !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase)
                        && !clips.Exists(x => x.name == clip.name))
                        clips.Add(clip);
                }
            }

            if (clips.Count == 0)
                throw new InvalidOperationException("No animation clips imported for " + key);

            string controllerPath = ResourcesRoot + "/" + key + "Soldier.controller";
            AnimatorController controller = GetOrCreateController(controllerPath, key, clips);

            string prefabPath = ResourcesRoot + "/" + key + "Soldier.prefab";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
            if (model == null) throw new InvalidOperationException("FBX model root missing: " + rigPath);
            if (model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0)
                throw new InvalidOperationException("Rig FBX has no skinned character mesh: " + rigPath);
            GameObject instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
            if (instance == null) instance = UnityEngine.Object.Instantiate(model);
            instance.name = key + "Soldier";
            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.avatar = avatar;
            animator.runtimeAnimatorController = controller;
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("Prefab Animator has no valid Humanoid Avatar: " + rigPath);
            LogCharacterDiagnostics(key, instance, animator, clips);
            AddFirstPersonArms(instance, avatar, key + "Soldier");
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            UnityEngine.Object.DestroyImmediate(instance);

            Debug.Log("PHASE1_CHARACTER_OK " + key + " avatar=" + avatar.name + " clips=" + clips.Count + " prefab=" + prefabPath);
        }

        // List source images so extraction results can be traced to their original assets.
        static void LogSourceImageFiles()
        {
            if (!Directory.Exists(SourceRoot))
            {
                Debug.Log("[PHASE1-FILES] count=0 root=" + SourceRoot + " missing=true");
                return;
            }

            string[] files = Directory.GetFiles(SourceRoot, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            int imageCount = 0;
            for (int i = 0; i < files.Length; i++)
            {
                if (!IsImageFile(files[i])) continue;
                imageCount++;
                Debug.Log("[PHASE1-FILES] path=" + files[i].Replace('\\', '/'));
            }
            Debug.Log("[PHASE1-FILES] count=" + imageCount + " root=" + SourceRoot);
        }

        // Compare extracted image files before and after Unity's FBX texture extraction.
        static void LogTextureExtraction(string rigPath, string rigName)
        {
            ModelImporter importer = AssetImporter.GetAtPath(rigPath) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Not a ModelImporter: " + rigPath);

            string outputFolder = "Assets/WarZonePhase1/Textures/" + rigName;
            Directory.CreateDirectory(outputFolder);
            HashSet<string> before = new HashSet<string>(
                GetImageFiles(outputFolder), StringComparer.OrdinalIgnoreCase);

            string extractionError = "none";
            try
            {
                importer.ExtractTextures(outputFolder);
            }
            catch (Exception e)
            {
                extractionError = e.GetType().Name + ": " + e.Message;
            }
            AssetDatabase.Refresh();
            LogMaterialDiagnostics(rigPath, "[PHASE1-MAT-AFTER]");

            string[] after = GetImageFiles(outputFolder);
            int extractedCount = 0;
            for (int i = 0; i < after.Length; i++)
            {
                string file = after[i];
                bool isNew = !before.Contains(file);
                if (isNew) extractedCount++;
                if (Path.GetFileNameWithoutExtension(file).IndexOf(
                    "Color", StringComparison.OrdinalIgnoreCase) >= 0)
                    Debug.Log("[PHASE1-EXTRACT] rig=" + rigName +
                        " colorImage=" + Path.GetFileName(file) +
                        " newlyExtracted=" + isNew + " path=" + file);
            }

            Debug.Log("[PHASE1-EXTRACT] rig=" + rigName +
                " imagesBefore=" + before.Count +
                " imagesAfter=" + after.Length +
                " newlyExtracted=" + extractedCount +
                " extractionError=" + extractionError +
                " folder=" + outputFolder);
        }

        static string[] GetImageFiles(string folder)
        {
            if (!Directory.Exists(folder)) return new string[0];
            string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            List<string> images = new List<string>(files.Length);
            for (int i = 0; i < files.Length; i++)
                if (IsImageFile(files[i])) images.Add(files[i].Replace('\\', '/'));
            images.Sort(StringComparer.OrdinalIgnoreCase);
            return images.ToArray();
        }

        static bool IsImageFile(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".tga", StringComparison.OrdinalIgnoreCase);
        }

        // Report imported material bindings and the materials assigned to the source renderers.
        static void LogMaterialDiagnostics(string rigPath, string logTag)
        {
            ModelImporter importer = AssetImporter.GetAtPath(rigPath) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Not a ModelImporter: " + rigPath);

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(rigPath);
            int assetMaterialCount = 0;
            int embeddedTextureCount = 0;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Material) assetMaterialCount++;
                if (assets[i] is Texture2D) embeddedTextureCount++;
            }

            Debug.Log(logTag + " rig=" + Path.GetFileNameWithoutExtension(rigPath) +
                " assetMaterials=" + assetMaterialCount +
                " embeddedTexture2D=" + embeddedTextureCount +
                " materialImportMode=" + importer.materialImportMode +
                " materialLocation=" + importer.materialLocation);

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
            if (model == null) throw new InvalidOperationException("FBX model root missing: " + rigPath);

            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials == null) continue;

                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null) continue;

                    Texture baseMap = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : null;
                    Texture mainTex = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
                    Debug.Log("[PHASE1-MAT-R] phase=" +
                        (logTag == "[PHASE1-MAT-AFTER]" ? "after" : "before") +
                        " rig=" + Path.GetFileNameWithoutExtension(rigPath) +
                        " renderer=" + renderer.name +
                        " material=" + material.name +
                        " shader=" + (material.shader != null ? material.shader.name : "none") +
                        " _BaseMap=" + (baseMap != null ? baseMap.name : "none") +
                        " _MainTex=" + (mainTex != null ? mainTex.name : "none"));
                }
            }
        }

        // Emit concrete mesh/bone/clip evidence for the next visual-rig integration pass.
        static void LogCharacterDiagnostics(string key, GameObject instance, Animator animator,
            List<AnimationClip> clips)
        {
            SkinnedMeshRenderer[] skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Debug.Log("PHASE1_DIAG " + key + " avatarValid=" +
                (animator != null && animator.avatar != null && animator.avatar.isValid) +
                " avatarHuman=" + (animator != null && animator.avatar != null && animator.avatar.isHuman) +
                " skinnedMeshes=" + skins.Length);

            for (int i = 0; i < skins.Length; i++)
            {
                SkinnedMeshRenderer skin = skins[i];
                if (skin == null) continue;
                Mesh mesh = skin.sharedMesh;
                Debug.Log("PHASE1_MESH " + key + " renderer=" + skin.name +
                    " mesh=" + (mesh != null ? mesh.name : "NULL") +
                    " vertices=" + (mesh != null ? mesh.vertexCount : 0) +
                    " subMeshes=" + (mesh != null ? mesh.subMeshCount : 0) +
                    " materials=" + (skin.sharedMaterials != null ? skin.sharedMaterials.Length : 0) +
                    " bones=" + (skin.bones != null ? skin.bones.Length : 0) +
                    " rootBone=" + (skin.rootBone != null ? RelativePath(instance.transform, skin.rootBone) : "NULL") +
                    " bounds=" + skin.localBounds);

                if (skin.bones == null) continue;
                for (int b = 0; b < skin.bones.Length; b++)
                    if (skin.bones[b] != null)
                        Debug.Log("PHASE1_SKIN_BONE " + key + " index=" + b +
                            " path=" + RelativePath(instance.transform, skin.bones[b]));
            }

            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    HumanBodyBones bone = (HumanBodyBones)i;
                    Transform t = animator.GetBoneTransform(bone);
                    if (t != null)
                        Debug.Log("PHASE1_HUMAN_BONE " + key + " bone=" + bone +
                            " path=" + RelativePath(instance.transform, t));
                }
            }

            for (int i = 0; i < clips.Count; i++)
                if (clips[i] != null)
                    Debug.Log("PHASE1_CLIP " + key + " name=" + clips[i].name +
                        " length=" + clips[i].length.ToString("F2"));
        }

        static string RelativePath(Transform root, Transform item)
        {
            if (root == null || item == null) return "NULL";
            string path = item.name;
            Transform parent = item.parent;
            while (parent != null && parent != root)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }
            return path;
        }


        // Build a dedicated skinned first-person arm mesh from the imported Humanoid skin.
        // The source body remains intact for third-person; this mesh is enabled only in FPS.
        static void AddFirstPersonArms(GameObject instance, Avatar avatar, string assetPrefix)
        {
            SkinnedMeshRenderer[] sourceSkins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (sourceSkins == null || sourceSkins.Length == 0) return;

            var armBoneSet = new HashSet<Transform>();
            HumanBodyBones[] armBones =
            {
                HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm,
                HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand
            };
            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.GetComponentInChildren<Animator>(true);
            if (animator == null) return;
            animator.avatar = avatar;
            for (int i = 0; i < armBones.Length; i++)
            {
                Transform bone = animator.GetBoneTransform(armBones[i]);
                if (bone != null) armBoneSet.Add(bone);
            }

            if (armBoneSet.Count < 4)
            {
                Debug.LogWarning("FIRST_PERSON_ARMS_SKIPPED reason=incomplete_humanoid_arm_bones");
                return;
            }

            int created = 0;
            for (int s = 0; s < sourceSkins.Length; s++)
            {
                SkinnedMeshRenderer source = sourceSkins[s];
                Mesh src = source != null ? source.sharedMesh : null;
                if (src == null || !src.isReadable || source.bones == null) continue;
                BoneWeight[] weights = src.boneWeights;
                if (weights == null || weights.Length != src.vertexCount) continue;

                var armIndices = new HashSet<int>();
                for (int b = 0; b < source.bones.Length; b++)
                    if (source.bones[b] != null && armBoneSet.Contains(source.bones[b]))
                        armIndices.Add(b);
                if (armIndices.Count == 0) continue;

                var armMesh = new Mesh();
                armMesh.name = assetPrefix + "_FirstPersonArms_" + s;
                armMesh.vertices = src.vertices;
                if (src.normals != null && src.normals.Length == src.vertexCount) armMesh.normals = src.normals;
                if (src.tangents != null && src.tangents.Length == src.vertexCount) armMesh.tangents = src.tangents;
                if (src.uv != null && src.uv.Length == src.vertexCount) armMesh.uv = src.uv;
                if (src.uv2 != null && src.uv2.Length == src.vertexCount) armMesh.uv2 = src.uv2;
                if (src.colors != null && src.colors.Length == src.vertexCount) armMesh.colors = src.colors;
                armMesh.bindposes = src.bindposes;
                armMesh.boneWeights = weights;
                armMesh.subMeshCount = src.subMeshCount;

                int keptTriangles = 0;
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    if (src.GetTopology(sub) != MeshTopology.Triangles)
                    {
                        armMesh.SetIndices(new int[0], MeshTopology.Triangles, sub, false);
                        continue;
                    }
                    int[] triangles = src.GetIndices(sub);
                    var selected = new List<int>(triangles.Length / 2);
                    for (int t = 0; t + 2 < triangles.Length; t += 3)
                    {
                        float influence = ArmWeight(weights[triangles[t]], armIndices) +
                                          ArmWeight(weights[triangles[t + 1]], armIndices) +
                                          ArmWeight(weights[triangles[t + 2]], armIndices);
                        // A small shoulder blend is retained to avoid a hard seam at the sleeve.
                        if (influence >= .72f)
                        {
                            selected.Add(triangles[t]);
                            selected.Add(triangles[t + 1]);
                            selected.Add(triangles[t + 2]);
                        }
                    }
                    keptTriangles += selected.Count / 3;
                    armMesh.SetIndices(selected.ToArray(), MeshTopology.Triangles, sub, false);
                }

                if (keptTriangles == 0)
                {
                    UnityEngine.Object.DestroyImmediate(armMesh);
                    continue;
                }

                string meshPath = ResourcesRoot + "/" + armMesh.name + ".asset";
                Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (existing != null) AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(armMesh, meshPath);

                GameObject armObject = new GameObject("FirstPersonArmsMesh_" + created);
                armObject.transform.SetParent(source.transform.parent, false);
                armObject.transform.localPosition = source.transform.localPosition;
                armObject.transform.localRotation = source.transform.localRotation;
                armObject.transform.localScale = source.transform.localScale;
                SkinnedMeshRenderer arms = armObject.AddComponent<SkinnedMeshRenderer>();
                arms.sharedMesh = armMesh;
                arms.bones = source.bones;
                arms.rootBone = source.rootBone;
                arms.sharedMaterials = source.sharedMaterials;
                arms.quality = source.quality;
                arms.updateWhenOffscreen = true;
                arms.localBounds = source.localBounds;
                arms.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                arms.receiveShadows = false;
                arms.enabled = false;
                created++;
            }
            if (created > 0)
                Debug.Log("FIRST_PERSON_ARMS_OK model=" + assetPrefix + " renderers=" + created);
            else
                Debug.LogWarning("FIRST_PERSON_ARMS_SKIPPED model=" + assetPrefix + " reason=no_arm_triangles_selected");
        }

        static float ArmWeight(BoneWeight w, HashSet<int> indices)
        {
            float value = 0f;
            if (indices.Contains(w.boneIndex0)) value += w.weight0;
            if (indices.Contains(w.boneIndex1)) value += w.weight1;
            if (indices.Contains(w.boneIndex2)) value += w.weight2;
            if (indices.Contains(w.boneIndex3)) value += w.weight3;
            return value;
        }

        static void ConfigureHumanoid(string path, Avatar avatar, bool animationOnly)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Not a ModelImporter: " + path);
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                changed = true;
            }
            if (animationOnly)
            {
                if (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    changed = true;
                }
                if (importer.sourceAvatar != avatar)
                {
                    importer.sourceAvatar = avatar;
                    changed = true;
                }
                // Unity 2022.3 ModelImporter has no importMesh property.
                // Keep the animation FBX import valid and reuse only its AnimationClip assets.
            }
            else if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (!animationOnly && !importer.isReadable)
            {
                importer.isReadable = true;
                changed = true;
            }
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                changed = true;
            }
            // تكرار حركات الوقوف والمشي والركض، وإلا تتوقف بعد أول دورة.
            if (animationOnly)
            {
                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
                bool loopChanged = false;
                foreach (ModelImporterClipAnimation clip in clips)
                {
                    string n = clip.name.ToLowerInvariant();
                    bool loop = n.Contains("idle") || n.Contains("walk") || n.Contains("run");
                    if (loop && !clip.loopTime)
                    {
                        clip.loopTime = true;
                        loopChanged = true;
                    }
                }
                if (loopChanged)
                {
                    importer.clipAnimations = clips;
                    changed = true;
                }
            }
            if (changed) importer.SaveAndReimport();
        }

        static string FindFbx(string contains)
        {
            foreach (string guid in AssetDatabase.FindAssets(contains + " t:Model", new[] { SourceRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileNameWithoutExtension(path).IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0)
                    return path;
            }
            return null;
        }

        static AnimationClip FindClip(List<AnimationClip> clips, string token)
        {
            return clips.Find(c => c.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Reuse a complete controller; never replace an asset that prefabs may reference.
        static AnimatorController GetOrCreateController(string controllerPath, string key,
            List<AnimationClip> clips)
        {
            AnimatorController existing =
                AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);

            if (existing != null)
            {
                string reason;
                if (!ValidateExistingController(existing, clips, out reason))
                    throw new InvalidOperationException(
                        "Existing " + key + " controller is incomplete; refusing to replace it " +
                        "to protect prefab references. Reason: " + reason);

                Debug.Log("PHASE1_CONTROLLER_REUSED " + key + " path=" + controllerPath);
                return existing;
            }

            AnimatorController controller =
                AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimationClip idle = FindClip(clips, "idle") ?? clips[0];
            AnimationClip walk = FindClip(clips, "walk");
            AnimationClip run = FindClip(clips, "run");

            Motion locomotion = idle;
            if (walk != null || run != null)
            {
                var tree = new BlendTree
                {
                    name = key + " Locomotion",
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = "MoveSpeed",
                    useAutomaticThresholds = false
                };
                tree.AddChild(idle, 0f);
                if (walk != null) tree.AddChild(walk, run != null ? .5f : 1f);
                if (run != null) tree.AddChild(run, 1f);
                AssetDatabase.AddObjectToAsset(tree, controller);
                locomotion = tree;
            }

            AnimatorState locomotionState = machine.AddState("Locomotion");
            locomotionState.motion = locomotion;
            machine.defaultState = locomotionState;

            foreach (AnimationClip clip in clips)
            {
                if (clip == idle || clip == walk || clip == run) continue;
                string trigger = ActionTrigger(clip.name);
                if (trigger == null) continue;

                if (!HasParameter(controller, trigger))
                    controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);

                AnimatorState action = machine.AddState(UniqueStateName(machine, clip.name));
                action.motion = clip;
                AnimatorStateTransition enter = machine.AddAnyStateTransition(action);
                enter.hasExitTime = false;
                enter.duration = .08f;
                enter.AddCondition(AnimatorConditionMode.If, 0f, trigger);

                if (trigger != "Dead")
                {
                    AnimatorStateTransition exit = action.AddTransition(locomotionState);
                    exit.hasExitTime = true;
                    exit.exitTime = .92f;
                    exit.duration = .12f;
                }
            }

            Debug.Log("PHASE1_CONTROLLER_CREATED " + key + " path=" + controllerPath);
            return controller;
        }

        static bool ValidateExistingController(AnimatorController controller,
            List<AnimationClip> clips, out string reason)
        {
            reason = null;
            if (controller.layers == null || controller.layers.Length == 0 ||
                controller.layers[0].stateMachine == null)
            {
                reason = "missing base layer or state machine";
                return false;
            }

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            if (machine.defaultState == null || machine.defaultState.motion == null)
            {
                reason = "missing default locomotion state or motion";
                return false;
            }

            if (!HasParameterType(controller, "MoveSpeed", AnimatorControllerParameterType.Float))
            {
                reason = "missing MoveSpeed float parameter";
                return false;
            }

            AnimationClip idle = FindClip(clips, "idle") ?? clips[0];
            AnimationClip walk = FindClip(clips, "walk");
            AnimationClip run = FindClip(clips, "run");

            if (!ContainsMotion(machine.defaultState.motion, idle) ||
                (walk != null && !ContainsMotion(machine.defaultState.motion, walk)) ||
                (run != null && !ContainsMotion(machine.defaultState.motion, run)))
            {
                reason = "locomotion does not reference imported idle/walk/run clips";
                return false;
            }

            foreach (AnimationClip clip in clips)
            {
                if (clip == idle || clip == walk || clip == run) continue;
                string trigger = ActionTrigger(clip.name);
                if (trigger == null) continue;

                if (!HasParameterType(controller, trigger, AnimatorControllerParameterType.Trigger))
                {
                    reason = "missing Trigger parameter " + trigger;
                    return false;
                }

                bool found = false;
                foreach (ChildAnimatorState child in machine.states)
                {
                    if (child.state != null && child.state.motion == clip)
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    reason = "missing action state for clip " + clip.name;
                    return false;
                }
            }

            return true;
        }

        static bool ContainsMotion(Motion motion, AnimationClip clip)
        {
            if (motion == clip) return true;
            BlendTree tree = motion as BlendTree;
            if (tree == null) return false;

            foreach (ChildMotion child in tree.children)
                if (ContainsMotion(child.motion, clip)) return true;

            return false;
        }

        static string ActionTrigger(string clipName)
        {
            string n = clipName.ToLowerInvariant();
            return n.Contains("fire") || n.Contains("shoot") ? "Fire" :
                   n.Contains("dive") ? "Dive" :
                   n.Contains("jump") ? "Jump" :
                   n.Contains("hurt") ? "Hurt" :
                   n.Contains("hit") ? "Hit" :
                   n.Contains("defeat") || n.Contains("death") ? "Dead" :
                   n.Contains("fall") ? "Fall" : null;
        }

        static bool HasParameterType(AnimatorController controller, string name,
            AnimatorControllerParameterType type)
        {
            foreach (AnimatorControllerParameter parameter in controller.parameters)
                if (parameter.name == name && parameter.type == type) return true;
            return false;
        }

        static bool HasParameter(AnimatorController controller, string name)
        {
            foreach (var p in controller.parameters) if (p.name == name) return true;
            return false;
        }

        static string UniqueStateName(AnimatorStateMachine machine, string requested)
        {
            string name = requested;
            int i = 2;
            while (machine.states != null && Array.Exists(machine.states, s => s.state.name == name))
                name = requested + "_" + i++;
            return name;
        }
    }
}
#endif
