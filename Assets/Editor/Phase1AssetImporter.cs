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
        const string MaterialsRoot = "Assets/WarZonePhase1/Materials";

        [MenuItem("WAR ZONE/Prepare Phase 1 Characters")]
        public static void Prepare()
        {
            Directory.CreateDirectory(ResourcesRoot);
            LogSourceImageFiles();
            PrepareCharacter("Player", "PlayerSoldier_Humanoid", "PlayerSoldier_CoreAnimations", "PlayerSoldier_CombatStates");
            PrepareCharacter("Enemy", "EnemySoldier_Humanoid", "EnemySoldier_CoreAnimations", "EnemySoldier_CombatStates");
            for (int id = 5; id <= 14; id++) PrepareOutfit("Hero" + id);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("PHASE1_CHARACTERS_PREPARED");
        }

        // Use each character's own skin and locomotion. Retain combat triggers
        // and transitions from the soldier without transferring its skeleton.
        static void PrepareOutfit(string name)
        {
            string path = "Assets/WarZoneOutfits/" + name + "_Humanoid.fbx";
            ConfigureHumanoid(path, null, false);
            var texture = LoadColorTexture("Assets/WarZoneOutfits/" + name + ".jpg", name);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ResourcesRoot + "/PlayerSoldier.controller");
            if (!avatar || !avatar.isValid || !avatar.isHuman || !model || !controller)
                throw new InvalidOperationException("OUTFIT_REJECTED invalid humanoid: " + name);
            var clips = new List<AnimationClip>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) clips.Add(clip);
            string overridePath = ResourcesRoot + "/" + name + ".overrideController";
            var moves = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(overridePath);
            if (!moves)
            {
                moves = new AnimatorOverrideController(controller);
                AssetDatabase.CreateAsset(moves, overridePath);
            }
            moves.runtimeAnimatorController = controller;
            var replacements = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            var originals = new List<AnimationClip>(controller.animationClips);
            foreach (string token in new[] { "idle", "walk", "run" })
            {
                var original = FindClip(originals, token);
                var own = FindClip(clips, token);
                if (!original || !own || !own.humanMotion || !own.isLooping)
                    throw new InvalidOperationException("OUTFIT_REJECTED motion: " + name + " " + token);
                replacements.Add(new KeyValuePair<AnimationClip, AnimationClip>(original, own));
            }
            moves.ApplyOverrides(replacements);
            EditorUtility.SetDirty(moves);
            var instance = UnityEngine.Object.Instantiate(model);
            try
            {
                instance.name = name;
                var animator = instance.GetComponent<Animator>();
                if (!animator) animator = instance.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = moves;
                animator.applyRootMotion = false;
                var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skins.Length == 0) throw new InvalidOperationException("no_skinned_mesh_renderer " + name);
                foreach (var skin in skins)
                {
                    var bones = skin.bones;
                    if (!skin.sharedMesh || !skin.rootBone || bones.Length == 0 ||
                        skin.sharedMesh.bindposes.Length != bones.Length || Array.Exists(bones, bone => !bone))
                        throw new InvalidOperationException("missing_mesh_or_root_bone_or_bone_bindings " + name);
                }
                MeasureOutfit(instance, skins);
                ApplyCharacterColorMaterial(instance, name, texture);
                AddFirstPersonArms(instance, avatar, name);
#if WZ_TRAIN_PREVIEW
                if (name=="Hero9") PrepareTrain(instance,skins[0]);
#endif
                PrefabUtility.SaveAsPrefabAsset(instance, ResourcesRoot + "/" + name + ".prefab", out bool saved);
                if (!saved) throw new InvalidOperationException("Cannot save " + name);
                Debug.Log("OUTFIT_OK " + name);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        // Opt-in during character preparation only. Never rewrite the FBX or first-person arms.
        static void PrepareTrain(GameObject root,SkinnedMeshRenderer skin)
        {
            var bones=new List<Transform>(skin.bones);
            int hips=bones.FindIndex(b=>b.name=="Hips");
            if (hips<0) throw new InvalidOperationException("Missing Hero9 hips");
            var clone=UnityEngine.Object.Instantiate(skin.sharedMesh);
            var bind=new List<Matrix4x4>(clone.bindposes);
            var vertices=clone.vertices;
            Matrix4x4 matrix=root.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            float floor=float.PositiveInfinity, top=float.NegativeInfinity;
            for (int i=0;i<vertices.Length;i++)
            {
                vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                floor=Mathf.Min(floor,vertices[i].y);
                top=Mathf.Max(top,vertices[i].y);
            }
            float scale=(top-floor)/1.900567f;
            Transform Link(Transform parent,float height)
            {
                var link=new GameObject("Train"+bones.Count).transform;
                link.SetParent(parent,false);
                link.position=root.transform.TransformPoint(new Vector3(0,floor+height*scale,-.14f*scale));
                link.rotation=root.transform.rotation;
                bones.Add(link);
                bind.Add(link.worldToLocalMatrix*skin.transform.localToWorldMatrix);
                return link;
            }
            var rig=root.AddComponent<HeroTrain>();
            rig.skin=skin;
            int first=bones.Count;
            // Reference orientation in hips space, so simulation always starts at identity.
            var pivot=Link(bones[hips],.72f);
            rig.upper=Link(pivot,.72f);
            rig.lower=Link(rig.upper,.43f);
            var weights=clone.boneWeights;
            int changed=0;
            for (int i=0;i<vertices.Length;i++)
            {
                var p=(vertices[i]-Vector3.up*floor)/scale;
                float blend=Mathf.InverseLerp(.105f,.19f,-p.z)*Mathf.InverseLerp(.69f,.43f,p.y);
                if (blend<=0) continue;
                BoneWeight w=weights[i];
                if (w.boneIndex0!=hips || w.weight0<.5f) continue;
                float share=w.weight0*blend*.45f;
                // Replace only a negligible fourth influence. Keep descending order.
                if (w.weight3>.01f || share<w.weight3) continue;
                w.weight0+=w.weight3-share;
                w.weight3=share;
                w.boneIndex3=first+(p.y<.43f ? 2 : 1);
                var pairs=new (float weight,int index)[]{(w.weight0,w.boneIndex0),(w.weight1,w.boneIndex1),
                    (w.weight2,w.boneIndex2),(w.weight3,w.boneIndex3)};
                Array.Sort(pairs,(a,b)=>b.weight.CompareTo(a.weight));
                weights[i]=new BoneWeight{weight0=pairs[0].weight,boneIndex0=pairs[0].index,
                    weight1=pairs[1].weight,boneIndex1=pairs[1].index,weight2=pairs[2].weight,
                    boneIndex2=pairs[2].index,weight3=pairs[3].weight,boneIndex3=pairs[3].index};
                changed++;
            }
            if (changed<50) throw new InvalidOperationException("Check Hero9 train orientation");
            clone.bindposes=bind.ToArray();
            clone.boneWeights=weights;
            string path=MaterialsRoot+"/Hero9Train.asset";
            Mesh saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { EditorUtility.CopySerialized(clone,saved); UnityEngine.Object.DestroyImmediate(clone); }
            else { AssetDatabase.CreateAsset(clone,path); saved=clone; }
            skin.bones=bones.ToArray();
            skin.sharedMesh=saved;
            AssetDatabase.SaveAssets();
            Debug.Log("Hero9 train vertices "+changed);
        }

        static void MeasureOutfit(GameObject instance, SkinnedMeshRenderer[] skins)
        {
            // Use actual bind vertices in prefab space, never the animated culling boxes.
            var vertices = new List<Vector3>();
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var skin in skins)
            {
                Matrix4x4 toRoot = instance.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                foreach (var vertex in skin.sharedMesh.vertices)
                {
                    var point = toRoot.MultiplyPoint3x4(vertex);
                    vertices.Add(point);
                    low = Mathf.Min(low, point.y);
                    high = Mathf.Max(high, point.y);
                }
            }

            float full = high - low;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var point in vertices)
            {
                if (Mathf.Abs(point.x) > full * .15f) continue;
                bottom = Mathf.Min(bottom, point.y);
                top = Mathf.Max(top, point.y);
            }
            float body = top - bottom;
            if (!(body > .02f && full < 180f && body <= full))
                throw new InvalidOperationException("Invalid standing mesh " + instance.name);
            float scale = Phase1CharacterFactory.StandingHeight / body;
            if (full * scale > 1.95f || full * scale < 1.7f)
            {
                Debug.LogWarning($"[HeroFit] {instance.name} central fit outside limits: {full * scale:F4}");
                body = full;
                scale = Phase1CharacterFactory.StandingHeight / body;
            }
            var fit = instance.AddComponent<HeroFit>();
            fit.soleY = low;
            fit.bodyHeight = body;
            fit.visibleHeight = full;
            Debug.Log($"[HeroFit] {instance.name} measured={full:F5} body={body:F5} scale={scale:F6} visible={full * scale:F5}");
        }

        static void PrepareCharacter(string key, string rigName, params string[] animationNames)
        {
            string rigPath = FindFbx(rigName);
            if (string.IsNullOrEmpty(rigPath))
                throw new FileNotFoundException("Phase 1 rig FBX not found: " + rigName);

            ConfigureHumanoid(rigPath, null, false);
            LogMaterialDiagnostics(rigPath, "[PHASE1-MAT]");
            Texture2D colorTexture = LogTextureExtraction(rigPath, rigName);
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
            animator.applyRootMotion = false;
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("Prefab Animator has no valid Humanoid Avatar: " + rigPath);
            ApplyCharacterColorMaterial(instance, rigName, colorTexture);
            LogCharacterDiagnostics(key, instance, animator, clips);
            AddFirstPersonArms(instance, avatar, key + "Soldier");
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            UnityEngine.Object.DestroyImmediate(instance);
            GameObject savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (savedPrefab == null)
                throw new InvalidOperationException("Saved character prefab could not be reloaded: " + prefabPath);
            LogBoundCharacterMaterials(key, savedPrefab);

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

        static Texture2D LogTextureExtraction(string rigPath, string rigName, bool optional = false)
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
            int extractedCount;
            string colorPath = LogExtractedColorFiles(rigName, before, after, out extractedCount);
            Debug.Log("[PHASE1-EXTRACT] rig=" + rigName +
                " imagesBefore=" + before.Count + " imagesAfter=" + after.Length +
                " newlyExtracted=" + extractedCount + " extractionError=" + extractionError +
                " folder=" + outputFolder);
            if (optional && string.IsNullOrEmpty(colorPath)) return null;
            return LoadColorTexture(colorPath, rigName);
        }

        static string LogExtractedColorFiles(string rigName, HashSet<string> before,
            string[] after, out int extractedCount)
        {
            extractedCount = 0;
            string colorPath = null;
            for (int i = 0; i < after.Length; i++)
            {
                string file = after[i];
                bool isNew = !before.Contains(file);
                if (isNew) extractedCount++;
                if (Path.GetFileNameWithoutExtension(file).IndexOf("Color", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (colorPath == null) colorPath = file;
                Debug.Log("[PHASE1-EXTRACT] rig=" + rigName +
                    " colorImage=" + Path.GetFileName(file) + " newlyExtracted=" + isNew + " path=" + file);
            }
            return colorPath;
        }

        static Texture2D LoadColorTexture(string colorPath, string rigName)
        {
            if (string.IsNullOrEmpty(colorPath))
                throw new FileNotFoundException("Extracted Color texture not found for " + rigName);
            TextureImporter textureImporter = AssetImporter.GetAtPath(colorPath) as TextureImporter;
            if (textureImporter == null)
                throw new InvalidOperationException("Extracted Color image has no TextureImporter: " + colorPath);

            int sourceWidth, sourceHeight;
            textureImporter.GetSourceTextureWidthAndHeight(out sourceWidth, out sourceHeight);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath);
            if (texture == null)
                throw new InvalidOperationException("Extracted Color image could not be loaded: " + colorPath);
            Debug.Log("[PHASE1-BIND] rig=" + rigName + " colorImage=" + Path.GetFileName(colorPath) +
                " sourceWidth=" + sourceWidth + " sourceHeight=" + sourceHeight +
                " importedWidth=" + texture.width + " importedHeight=" + texture.height + " path=" + colorPath);
            return texture;
        }

        static void ApplyCharacterColorMaterial(GameObject instance, string rigName, Texture2D colorTexture)
        {
            if (instance == null) throw new ArgumentNullException("instance");
            if (colorTexture == null) throw new ArgumentNullException("colorTexture");
            Shader standardShader = Shader.Find("Standard");
            if (standardShader == null)
                throw new InvalidOperationException("Unity Standard shader is unavailable.");

            Material material = GetOrCreateCharacterMaterial(instance, rigName, standardShader);
            if (!material.HasProperty("_MainTex"))
                throw new InvalidOperationException("Standard material has no _MainTex property: " + rigName);
            material.SetTexture("_MainTex", colorTexture);
            CharacterSurfaceImporter.Bind(material,rigName);
            EditorUtility.SetDirty(material);
            int assignedRenderers = AssignCharacterMaterial(instance, material);
            AssetDatabase.SaveAssets();
            Debug.Log("[PHASE1-MATERIAL] rig=" + rigName + " asset=" + MaterialsRoot + "/" + rigName +
                ".mat material=" + material.name + " assignedRenderers=" + assignedRenderers +
                " texture=" + colorTexture.name);
        }

        static Material GetOrCreateCharacterMaterial(GameObject instance, string rigName, Shader standardShader)
        {
            Directory.CreateDirectory(MaterialsRoot);
            string materialPath = MaterialsRoot + "/" + rigName + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material != null)
            {
                material.shader = standardShader;
                return material;
            }

            Material source = FindFirstSourceMaterial(instance);
            material = source != null ? new Material(source) : new Material(standardShader);
            if (source == null) material.name = rigName;
            material.shader = standardShader;
            AssetDatabase.CreateAsset(material, materialPath);
            return material;
        }

        static Material FindFirstSourceMaterial(GameObject instance)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r] != null ? renderers[r].sharedMaterials : null;
                if (materials == null) continue;
                for (int m = 0; m < materials.Length; m++)
                    if (materials[m] != null) return materials[m];
            }
            return null;
        }

        static int AssignCharacterMaterial(GameObject instance, Material material)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            int assigned = 0;
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0) materials = new Material[1];
                for (int m = 0; m < materials.Length; m++) materials[m] = material;
                renderer.sharedMaterials = materials;
                assigned++;
            }
            return assigned;
        }

        static void LogBoundCharacterMaterials(string key, GameObject savedPrefab)
        {
            Renderer[] renderers = savedPrefab.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    Debug.Log("[PHASE1-BOUND] rig=" + key + " renderer=" + renderer.name +
                        " material=none _MainTex=none size=none");
                    continue;
                }
                for (int m = 0; m < materials.Length; m++) LogBoundMaterialSlot(key, renderer, materials[m]);
            }
        }

        static void LogBoundMaterialSlot(string key, Renderer renderer, Material material)
        {
            Texture2D texture = material != null && material.HasProperty("_MainTex")
                ? material.GetTexture("_MainTex") as Texture2D : null;
            Debug.Log("[PHASE1-BOUND] rig=" + key + " renderer=" + renderer.name +
                " material=" + (material != null ? material.name : "none") +
                " _MainTex=" + (texture != null ? texture.name : "none") +
                " size=" + (texture != null ? texture.width + "x" + texture.height : "none"));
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

            // Keep finger-weighted triangles when extracting the first-person sleeves.
            int armCount = armBoneSet.Count;
            for (int digit = (int)HumanBodyBones.LeftThumbProximal;
                 digit <= (int)HumanBodyBones.RightLittleDistal; digit++)
            {
                Transform joint = animator.GetBoneTransform((HumanBodyBones)digit);
                if (joint != null) armBoneSet.Add(joint);
            }

            if (armCount < 4)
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
                armMesh.indexFormat = src.vertexCount > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : src.indexFormat;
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
            if (animationOnly || path.StartsWith("Assets/WarZoneOutfits/", StringComparison.Ordinal))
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

                foreach (var child in existing.layers[0].stateMachine.states)
                    if (child.state && child.state.motion && ActionTrigger(child.state.motion.name) == "Jump" &&
                        string.IsNullOrEmpty(child.state.tag))
                    {
                        child.state.tag = "AirborneJump";
                        EditorUtility.SetDirty(child.state);
                    }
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
            controller.AddParameter(new AnimatorControllerParameter
                { name = "AnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            locomotionState.speedParameter = "AnimSpeed";
            locomotionState.speedParameterActive = true;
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
                if (trigger == "Jump") action.tag = "AirborneJump";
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
