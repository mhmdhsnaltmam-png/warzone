using UnityEngine;

namespace WarZone
{
    /// Runtime loader for Humanoid character prefabs prepared by the Unity Editor import pipeline.
    public static class Phase1CharacterFactory
    {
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
