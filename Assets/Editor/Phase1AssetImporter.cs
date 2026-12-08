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
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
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
                string n = clip.name.ToLowerInvariant();
                // Keep action triggers unambiguous: one semantic action per clip family.
                string trigger = n.Contains("fire") || n.Contains("shoot") ? "Fire" :
                                 n.Contains("dive") ? "Dive" :
                                 n.Contains("jump") ? "Jump" :
                                 n.Contains("hurt") ? "Hurt" :
                                 n.Contains("hit") ? "Hit" :
                                 n.Contains("defeat") || n.Contains("death") ? "Dead" :
                                 n.Contains("fall") ? "Fall" : null;
                if (trigger == null) continue;
                if (!HasParameter(controller, trigger))
                    controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
                AnimatorState action = machine.AddState(UniqueStateName(machine, clip.name));
                action.motion = clip;
                AnimatorStateTransition enter = machine.AddAnyStateTransition(action);
                enter.hasExitTime = false;
                enter.duration = .08f;
                enter.AddCondition(AnimatorConditionMode.If, 0f, trigger);
                // A death state must hold its final pose instead of blending back to locomotion.
                if (trigger != "Dead")
                {
                    AnimatorStateTransition exit = action.AddTransition(locomotionState);
                    exit.hasExitTime = true;
                    exit.exitTime = .92f;
                    exit.duration = .12f;
                }
            }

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
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            UnityEngine.Object.DestroyImmediate(instance);

            Debug.Log("PHASE1_CHARACTER_OK " + key + " avatar=" + avatar.name + " clips=" + clips.Count + " prefab=" + prefabPath);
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
