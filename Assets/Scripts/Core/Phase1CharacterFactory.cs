using UnityEngine;

namespace WarZone
{
    /// Runtime loader for Humanoid character prefabs prepared by the Unity Editor import pipeline.
    public class CharGroundSnap : MonoBehaviour
    {
        static readonly RaycastHit[] calibration = new RaycastHit[24];
        Animator an;
        int frames;
        bool done;
        // مقدار الإزاحة المحلية التي أضافها التثبيت على الأرض. السكربتات التي
        // تعيد كتابة localPosition كل إطار (SoldierModel / EnemyAI) تضيفه من جديد،
        // وإلا كانت تلغي التثبيت وترجع الجندي للهواء.
        public Vector3 localDelta;
        // يوقف التثبيت أثناء الانبطاح: التصحيح العمودي تحت أب مائل كان يتحول لإزاحة
        // أفقية تبقى بعد النهوض، فيظهر الجندي (خوذته) ملاصقاً للكاميرا.
        public bool suspended;
        internal bool airborne;
        Transform footL, footR;
        float groundOffset;
        SkinnedMeshRenderer[] skins;
        internal bool PoseCurrent
        {
            get
            {
                if (an && an.cullingMode == AnimatorCullingMode.AlwaysAnimate) return true;
                if (skins == null || skins.Length == 0) return true;
                for (int i = 0; i < skins.Length; i++)
                    if (skins[i] && skins[i].isVisible) return true;
                return false;
            }
        }
        public void Init(Animator a, SkinnedMeshRenderer[] renderers = null)
        {
            skins = renderers;
            an = a;
            if (an != null) an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        // تصحيح مستمر: بعض حركات الأنيميشن (الإطلاق مثلاً) ترفع الجسم عن الأرض.
        // نقيس أخفض قدم كل إطار ونرجع الجندي تدريجياً لمستوى الأرض.
        void KeepOnGround()
        {
            if (!PoseCurrent || (footL == null && footR == null)) return;
            // The initial fit may be on a kerb. Release that sample as the actor moves away.
            groundOffset *= Mathf.Exp(-6f * Time.deltaTime);
            Transform par = transform.parent;
            if (par == null) return;
            float low = float.MaxValue;
            if (footL != null) low = Mathf.Min(low, footL.position.y);
            if (footR != null) low = Mathf.Min(low, footR.position.y);
            float sole = 0.09f * transform.lossyScale.y;
            float dy = (par.position.y + groundOffset + sole) - low;
            dy = Mathf.Clamp(dy, -0.8f, 0.8f);
            if (Mathf.Abs(dy) < 0.01f) return;
            // تصحيح شبه فوري: حركة الإطلاق ترفع الجسم في إطارات قليلة، والتصحيح البطيء كان يظهر كقفزة.
            float step = dy * (1f - Mathf.Exp(-45f * Time.deltaTime));
            Vector3 before = transform.localPosition;
            transform.position += Vector3.up * step;
            localDelta += transform.localPosition - before;
        }

        void LateUpdate()
        {
            // A jump is part of the animation. Never calibrate a permanent floor offset in mid-air.
            if (airborne && !suspended) return;
            if (done && an != null)
            {
                if (suspended)
                {
                    transform.localPosition -= localDelta;
                    localDelta = Vector3.zero;
                    return;
                }
                KeepOnGround(); return;
            }
            if (done || an == null || suspended) return;
            if (++frames < 4) return;
            done = true;
            // اللاعب يبقى AlwaysAnimate: وضعية الصدر/اليدين تُطبَّق بعد الأنيميشن كل إطار
            // ولا يجوز أن يتوقف تحديث العظام وإلا تتراكم الدورانات.
            if (GetComponentInParent<PlayerController>() == null)
                an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            Transform lf = an.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rf = an.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lf == null && rf == null) return;
            footL = lf; footR = rf;
            float low = float.MaxValue;
            if (lf != null) low = Mathf.Min(low, lf.position.y);
            if (rf != null) low = Mathf.Min(low, rf.position.y);
            float groundY = transform.parent != null ? transform.parent.position.y : 0f;
            {
                Vector3 o = transform.position + Vector3.up * 1.5f;
                int hits = Physics.RaycastNonAlloc(o, Vector3.down, calibration, 4f, ~0, QueryTriggerInteraction.Ignore);
                float top = float.MinValue;
                for (int k = 0; k < hits; k++)
                {
                    Collider hc = calibration[k].collider;
                    if (hc == null || hc.transform.IsChildOf(transform)) continue;
                    if (hc.GetComponentInParent<CharacterController>() != null || hc.GetComponentInParent<Animator>() != null) continue;
                    if (calibration[k].point.y > top) top = calibration[k].point.y;
                }
                if (top > float.MinValue && Mathf.Abs(top-groundY) < .34f) groundY = top;
            }
            float sole = 0.09f * transform.lossyScale.y;
            groundOffset = groundY - (transform.parent != null ? transform.parent.position.y : 0f);
            float dy = groundY - (low - sole);
            if (Mathf.Abs(dy) > 0.02f && Mathf.Abs(dy) < 10f)
            {
                Vector3 before = transform.localPosition;
                transform.position += Vector3.up * dy;
                localDelta = transform.localPosition - before;
            }
        }
    }

    public static class Phase1CharacterFactory
    {
        public const float StandingHeight = 1.8f;
        static string matFixReport = "";

        // Root fix for invisible characters: the importer's URP/Lit materials draw nothing in the
        // player build while their shadow still appears. Re-skin every renderer with the same
        // material path the game uses for houses, trees and guns (Gfx.NewMat -> WarZone/Lit),
        // keeping the original texture and colour. Also stop skinned meshes being culled by stale bounds.
        static void ForceVisibleMaterials(string resourceName, GameObject instance)
        {
            var owner = instance.AddComponent<CharacterMaterials>();
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            string info = resourceName + ":";
            for (int ri = 0; ri < renderers.Length; ri++)
            {
                Renderer r = renderers[ri];
                if (r == null) continue;
                Material[] src = r.sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    Material old = src[i];
                    Texture tex = null;
                    Color col = Color.white;
                    if (old != null)
                    {
                        if (old.HasProperty("_BaseMap")) tex = old.GetTexture("_BaseMap");
                        if (tex == null && old.HasProperty("_MainTex")) tex = old.GetTexture("_MainTex");
                        if (old.HasProperty("_BaseColor")) col = old.GetColor("_BaseColor");
                        else if (old.HasProperty("_Color")) col = old.GetColor("_Color");
                        if (ri == 0 && i == 0)
                            info += " old=" + (old.shader != null ? old.shader.name : "null") +
                                    " surf=" + (old.HasProperty("_Surface") ? old.GetFloat("_Surface").ToString("0") : "-") +
                                    " clip=" + (old.HasProperty("_AlphaClip") ? old.GetFloat("_AlphaClip").ToString("0") : "-") +
                                    " q=" + old.renderQueue +
                                    " tex=" + (tex != null ? tex.name : "none");
                    }
                    col.a = 1f;
                    if (tex != null) { if (tex.anisoLevel < 8) tex.anisoLevel = 8; tex.filterMode = FilterMode.Trilinear; }
                    Material fresh = Gfx.NewMat(col, .22f, 0f);
                    if (fresh == null) { dst[i] = old; continue; }
                    owner.Track(fresh);
                    fresh.hideFlags = HideFlags.DontSave;
                    fresh.mainTexture = tex;
                    if (old && fresh.HasProperty("_RawGLTF"))
                    {
                        string uvMap = old.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                        if (old.HasProperty(uvMap))
                        {
                            fresh.mainTextureScale = old.GetTextureScale(uvMap);
                            fresh.mainTextureOffset = old.GetTextureOffset(uvMap);
                        }
                        if (old.HasProperty("_OcclusionMap") && old.GetTexture("_OcclusionMap"))
                        {
                            fresh.SetTexture("_OcclusionMap",old.GetTexture("_OcclusionMap"));
                            fresh.SetFloat("_OcclusionStrength",old.HasProperty("_OcclusionStrength") ?
                                old.GetFloat("_OcclusionStrength") : 1f);
                        }
                        if (old.IsKeywordEnabled("_EMISSION") && old.HasProperty("_EmissionColor"))
                        {
                            fresh.SetColor("_EmissionColor",old.GetColor("_EmissionColor"));
                            if (old.HasProperty("_EmissionMap") && old.GetTexture("_EmissionMap"))
                                fresh.SetTexture("_EmissionMap",old.GetTexture("_EmissionMap"));
                        }
                        if (old.HasProperty("_Smoothness")) fresh.SetFloat("_Smoothness",old.GetFloat("_Smoothness"));
                        else if (old.HasProperty("_Glossiness")) fresh.SetFloat("_Smoothness",old.GetFloat("_Glossiness"));
                        if (old.HasProperty("_Metallic")) fresh.SetFloat("_Metallic",old.GetFloat("_Metallic"));
                        if (old.HasProperty("_BumpMap") && old.GetTexture("_BumpMap"))
                        {
                            fresh.SetTexture("_BumpMap",old.GetTexture("_BumpMap"));
                            if (old.HasProperty("_BumpScale")) fresh.SetFloat("_BumpScale",old.GetFloat("_BumpScale"));
                            fresh.EnableKeyword("_NORMALMAP");
                        }
                        if (old.HasProperty("_MetallicGlossMap") && old.GetTexture("_MetallicGlossMap"))
                        {
                            fresh.SetTexture("_MetallicGlossMap",old.GetTexture("_MetallicGlossMap"));
                            fresh.EnableKeyword("_METALLICGLOSSMAP");
                            if (fresh.HasProperty("_Portrait") && old.GetTexture("_MetallicGlossMap").name == "Hero9Surface")
                                fresh.SetFloat("_Portrait",1f);
                        }
                    }
                    if (tex == null)
                    {
                        Color tint = resourceName.Contains("Enemy") ? new Color(.55f, .18f, .15f) :
                            new Color(.32f, .42f, .22f);
                        if (fresh.HasProperty("_BaseColor")) fresh.SetColor("_BaseColor", tint);
                        if (fresh.HasProperty("_Color")) fresh.SetColor("_Color", tint);
                    }
                    dst[i] = fresh;
                }
                r.sharedMaterials = dst;
                r.enabled = true;
                r.forceRenderingOff = false;
                SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
                if (smr != null) smr.updateWhenOffscreen = true;
            }
            matFixReport = info;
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

            // Measure bounds in the character root's local space. Renderer.bounds is a
            // world-space AABB and can become stale/incorrect while the new instance is
            // being scaled under a rotated or moving parent.
            bool hero = resourceName.StartsWith("Hero", System.StringComparison.Ordinal);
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

                if (hero) continue;
                Transform frame = r.transform;
                Bounds local = r.localBounds;
                Vector3 c = local.center;
                Vector3 e = local.extents;
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        for (int z = -1; z <= 1; z += 2)
                        {
                            Vector3 corner = c + Vector3.Scale(e, new Vector3(x, y, z));
                            Vector3 inRoot = instance.transform.InverseTransformPoint(
                                frame.TransformPoint(corner));
                            minY = Mathf.Min(minY, inRoot.y);
                            maxY = Mathf.Max(maxY, inRoot.y);
                            hasBounds = true;
                        }
            }

            HeroFit fit = hero ? instance.GetComponent<HeroFit>() : null;
            if (fit && fit.bodyHeight > 0f && fit.visibleHeight >= fit.bodyHeight)
            {
                minY = fit.soleY;
                maxY = minY + fit.bodyHeight;
                hasBounds = true;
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
            if (fit)
            {
                float visible = fit.visibleHeight * scale;
                Debug.Log($"[HeroFit] {resourceName} measured={fit.visibleHeight:F5} scale={scale:F6} visible={visible:F5}");
                if (!(visible >= 1.7f && visible <= 1.95f))
                    Debug.LogWarning($"[HeroFit] {resourceName} outside standing range: {visible}");
            }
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
            ForceVisibleMaterials(resourceName, instance);
            OutfitFlow.Bind(resourceName,parent,animator,skinned);
            CharGroundSnap snap = instance.AddComponent<CharGroundSnap>();
            snap.Init(animator, skinned);
            return instance;
        }
    }
}
