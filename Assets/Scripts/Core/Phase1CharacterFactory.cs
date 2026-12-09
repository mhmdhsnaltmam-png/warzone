using UnityEngine;

namespace WarZone
{
    /// Runtime loader for Humanoid character prefabs prepared by the Unity Editor import pipeline.
    public static class Phase1CharacterFactory
    {
        // Skinned character meshes must use a shader with Unity's skinning vertex path.
        // The project's lightweight WarZone/Lit shader has no BLENDWEIGHTS/BLENDINDICES
        // inputs in its forward pass: the ShadowCaster pass can still draw a silhouette
        // while the visible color pass renders the character incorrectly or not at all.
        static bool PrepareSkinnedMaterials(SkinnedMeshRenderer[] skins, string characterName)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null || !lit.isSupported)
            {
                Debug.LogError("[CharacterFactory] URP/Lit shader unavailable; keeping procedural fallback for " + characterName);
                return false;
            }

            for (int i = 0; i < skins.Length; i++)
            {
                SkinnedMeshRenderer skin = skins[i];
                if (skin == null) continue;
                Material[] sourceMaterials = skin.sharedMaterials;
                if (sourceMaterials == null || sourceMaterials.Length == 0) return false;

                var safeMaterials = new Material[sourceMaterials.Length];
                for (int m = 0; m < sourceMaterials.Length; m++)
                {
                    Material source = sourceMaterials[m];
                    if (source == null) return false;

                    // Always normalize imported skinned materials to URP/Lit. This avoids
                    // accepting a material that only supports shadow casting, not skinning.
                    Material safe = new Material(lit);
                    safe.name = source.name + "_Skinned_URP";
                    Color baseColor = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
                                      source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
                    Texture baseMap = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") :
                                      source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
                    safe.SetColor("_BaseColor", baseColor);
                    if (baseMap != null) safe.SetTexture("_BaseMap", baseMap);

                    if (source.HasProperty("_Metallic"))
                        safe.SetFloat("_Metallic", source.GetFloat("_Metallic"));
                    if (source.HasProperty("_Smoothness"))
                        safe.SetFloat("_Smoothness", source.GetFloat("_Smoothness"));
                    else if (source.HasProperty("_Glossiness"))
                        safe.SetFloat("_Smoothness", source.GetFloat("_Glossiness"));
                    if (source.HasProperty("_BumpMap"))
                    {
                        Texture normal = source.GetTexture("_BumpMap");
                        if (normal != null)
                        {
                            safe.SetTexture("_BumpMap", normal);
                            safe.EnableKeyword("_NORMALMAP");
                        }
                    }
                    safe.enableInstancing = source.enableInstancing;
                    safeMaterials[m] = safe;
                }
                skin.sharedMaterials = safeMaterials;
                skin.enabled = true;
                skin.forceRenderingOff = false;
            }
            return true;
        }

        public static GameObject Attach(string resourceName, Transform parent, float targetHeight, out Animator animator)
        {
            animator = null;
            GameObject prefab = Resources.Load<GameObject>("WarZonePhase1/" + resourceName);
            if (prefab == null)
            {
                Debug.LogWarning("[CharacterFactory] Missing Resources prefab: " + resourceName);
                return null;
            }

            GameObject instance = Object.Instantiate(prefab, parent, false);
            instance.name = resourceName + "_Rigged";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            animator = instance.GetComponentInChildren<Animator>(true);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError("[CharacterFactory] Prefab has no renderers: " + resourceName);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            SkinnedMeshRenderer[] skinned = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skinned == null || skinned.Length == 0)
            {
                Debug.LogError("[CharacterFactory] Rejecting non-skinned character prefab: " + resourceName);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            bool validSkin = false;
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer skin = skinned[i];
                if (skin == null || skin.sharedMesh == null ||
                    skin.sharedMesh.vertexCount <= 0 || skin.sharedMesh.subMeshCount <= 0 ||
                    skin.rootBone == null || skin.bones == null || skin.bones.Length == 0)
                    continue;

                // A skinned mesh without any assigned material is not a visible character.
                Material[] skinMaterials = skin.sharedMaterials;
                bool hasMaterial = false;
                if (skinMaterials != null)
                    for (int m = 0; m < skinMaterials.Length; m++)
                        if (skinMaterials[m] != null) { hasMaterial = true; break; }
                if (!hasMaterial) continue;

                bool bonesValid = true;
                for (int b = 0; b < skin.bones.Length; b++)
                {
                    if (skin.bones[b] == null) { bonesValid = false; break; }
                }
                if (bonesValid) { validSkin = true; break; }
            }

            if (!validSkin)
            {
                Debug.LogError("[CharacterFactory] Rejecting character with invalid skin bone bindings: " + resourceName);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            if (animator == null || animator.avatar == null || !animator.avatar.isValid ||
                !animator.avatar.isHuman || animator.runtimeAnimatorController == null)
            {
                Debug.LogError("[CharacterFactory] Rejecting character without a valid Humanoid Animator Controller: " + resourceName);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            // Validate the visible color pass as well as the mesh and shadow pass.
            // A shadow-only character is not considered a successful import.
            if (!PrepareSkinnedMaterials(skinned, resourceName))
            {
                Debug.LogError("[CharacterFactory] Rejecting character with unsupported skinned materials: " + resourceName);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            // Measure bounds in the character root's local space. Renderer.bounds is a
            // world-space AABB and can become stale/incorrect while the new instance is
            // being scaled under a rotated or moving parent.
            bool hasBounds = false;
            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                r.gameObject.SetActive(true);
                r.enabled = true;
                r.forceRenderingOff = false;
                SkinnedMeshRenderer skin = r as SkinnedMeshRenderer;
                // Let Unity cull skinning when characters are outside every camera view.
                // Forcing off-screen skin updates wastes CPU on mobile, especially with many enemies.
                if (skin != null) skin.updateWhenOffscreen = false;

                Bounds local = r.localBounds;
                Vector3 c = local.center;
                Vector3 e = local.extents;
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        for (int z = -1; z <= 1; z += 2)
                        {
                            Vector3 corner = c + Vector3.Scale(e, new Vector3(x, y, z));
                            Vector3 inRoot = instance.transform.InverseTransformPoint(
                                r.transform.TransformPoint(corner));
                            minY = Mathf.Min(minY, inRoot.y);
                            maxY = Mathf.Max(maxY, inRoot.y);
                            hasBounds = true;
                        }
            }

            float measuredHeight = maxY - minY;
            if (!hasBounds || float.IsNaN(measuredHeight) || float.IsInfinity(measuredHeight) || measuredHeight < .1f)
            {
                Debug.LogError("[CharacterFactory] Invalid character bounds: " + resourceName +
                    " minY=" + minY + " maxY=" + maxY);
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            float scale = Mathf.Clamp(targetHeight / measuredHeight, .01f, 100f);
            instance.transform.localScale = Vector3.one * scale;
            instance.transform.localPosition = Vector3.up * (-minY * scale);

            if (animator != null)
            {
                animator.enabled = true;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }

            Debug.Log("[CharacterFactory] Attached " + resourceName +
                " renderers=" + renderers.Length + " height=" + measuredHeight +
                " scale=" + scale);
            return instance;
        }
    }
}
