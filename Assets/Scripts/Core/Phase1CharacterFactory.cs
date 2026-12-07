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
            if (prefab == null) return null;

            GameObject instance = Object.Instantiate(prefab, parent, false);
            instance.name = resourceName + "_Rigged";
            animator = instance.GetComponentInChildren<Animator>();
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Object.Destroy(instance);
                animator = null;
                return null;
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float height = Mathf.Max(.01f, bounds.size.y);
            float scale = targetHeight / height;
            instance.transform.localScale = Vector3.one * scale;

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            Vector3 localBottom = instance.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
            instance.transform.localPosition = new Vector3(0f, -localBottom.y, 0f);
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
            return instance;
        }
    }
}
