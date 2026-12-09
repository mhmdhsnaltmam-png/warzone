using UnityEngine;

namespace WarZone
{
    /// Runtime loader for Humanoid character prefabs prepared by the Unity Editor import pipeline.
    public class CharProbe : MonoBehaviour
    {
        public string tag;
        static string all = "";
        static int count;
        float t; bool done;
        void Update()
        {
            if (done) return;
            t += Time.deltaTime;
            if (t < 3f) return;
            done = true;
            if (count++ >= 3) return;
            SkinnedMeshRenderer s = GetComponentInChildren<SkinnedMeshRenderer>();
            Animator an = GetComponentInChildren<Animator>();
            string r = tag + " pos=" + transform.position.ToString("0.0") + " scale=" + transform.lossyScale.x.ToString("0.00");
            if (an != null && an.avatar != null && an.avatar.isHuman)
            {
                Transform h = an.GetBoneTransform(HumanBodyBones.Head);
                Transform f = an.GetBoneTransform(HumanBodyBones.LeftFoot);
                if (h != null && f != null) r += " headY=" + h.position.y.ToString("0.0") + " footY=" + f.position.y.ToString("0.0");
            }
            if (s != null) r += " bnd=" + s.bounds.size.ToString("0.0") + " vis=" + s.isVisible;
            Camera c = Camera.main;
            if (c != null) r += " cam=" + Vector3.Distance(c.transform.position, transform.position).ToString("0.0");
            all += r + "\n";
            Debug.LogError("[PROBE] " + all);
        }
    }

    public class CharGroundSnap : MonoBehaviour
    {
        Animator an;
        int frames;
        bool done;
        public void Init(Animator a)
        {
            an = a;
            if (an != null) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        void LateUpdate()
        {
            if (done || an == null) return;
            if (++frames < 4) return;
            done = true;
            an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            Transform lf = an.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rf = an.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lf == null && rf == null) return;
            float low = float.MaxValue;
            if (lf != null) low = Mathf.Min(low, lf.position.y);
            if (rf != null) low = Mathf.Min(low, rf.position.y);
            float groundY = transform.parent != null ? transform.parent.position.y : 0f;
            float sole = 0.09f * transform.lossyScale.y;
            float dy = groundY - (low - sole);
            if (Mathf.Abs(dy) > 0.02f && Mathf.Abs(dy) < 10f)
                transform.position += Vector3.up * dy;
        }
    }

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
            CharGroundSnap snap = instance.AddComponent<CharGroundSnap>();
            snap.Init(animator);
            CharProbe probe = instance.AddComponent<CharProbe>();
            probe.tag = resourceName;
            return instance;
        }
    }
}
