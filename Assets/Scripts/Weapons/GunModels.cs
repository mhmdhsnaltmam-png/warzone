using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// زر تصحيح اتجاه نموذج السلاح (يُحفظ في الجهاز).
    public class GunFlip : MonoBehaviour
    {
        public string key; public Transform pivot; public int bits;
        public void Apply()
        {
            if (pivot == null) return;
            var q = Quaternion.identity;
            if ((bits & 1) != 0) q = q * Quaternion.Euler(0, 180f, 0);
            if ((bits & 2) != 0) q = q * Quaternion.Euler(0, 0, 180f);
            pivot.localRotation = q;
        }
        public void Toggle(int bit) { bits ^= bit; PlayerPrefs.SetInt("gf2_" + key, bits); Apply(); }
    }

    /// يحمّل نماذج الأسلحة الحقيقية (FBX من Resources/Guns) ويوجّهها تلقائياً:
    /// الماسورة نحو +Z، والأعلى نحو +Y، ويضبط الحجم على أبعاد السلاح.
    public static class GunModels
    {
        static readonly Color[] Palette =
        {
            new Color(.16f, .16f, .17f), new Color(.38f, .27f, .16f), new Color(.07f, .07f, .07f),
            new Color(.5f, .5f, .52f), new Color(.2f, .2f, .22f)
        };

        static Vector3 Axis(int i) { return i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward; }

        static Material CreateScopeLensMaterial(Color color)
        {
            bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return Gfx.Mat(color, .9f, .25f);

            var material = new Material(shader);
            material.color = color;

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);

            if (urp)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", 5f);
                material.SetFloat("_DstBlend", 10f);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
            }
            else if (shader.name == "Standard")
            {
                material.SetFloat("_Mode", 3f);
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                material.renderQueue = 3000;
            }

            return material;
        }

        static GameObject ScopeCylinder(Transform parent, string name,
            Vector3 position, Vector3 scale, Color color, float metallic = .82f,
            bool transparent = false)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = transparent ? CreateScopeLensMaterial(color) : Gfx.Mat(color, .9f, metallic);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return part;
        }

        static void BuildIceScope(Transform parent, WeaponStats stats)
        {
            float z = stats.bodyLen * .52f;
            Color steel = new Color(.34f, .52f, .64f);
            Color darkSteel = new Color(.055f, .12f, .18f);
            Color lens = new Color(.12f, .68f, .92f, .82f);

            // جسم المنظار المعدني
            ScopeCylinder(parent, "IceScope_MainTube",
                new Vector3(0, .105f, z), new Vector3(.034f, .19f, .034f), darkSteel);

            // حلقات التثبيت الأمامية والخلفية
            ScopeCylinder(parent, "IceScope_RearMount",
                new Vector3(0, .105f, z - .075f), new Vector3(.052f, .025f, .052f), steel);
            ScopeCylinder(parent, "IceScope_FrontMount",
                new Vector3(0, .105f, z + .075f), new Vector3(.052f, .025f, .052f), steel);

            // حواف العدسات
            ScopeCylinder(parent, "IceScope_RearRim",
                new Vector3(0, .105f, z - .105f), new Vector3(.047f, .018f, .047f), darkSteel);
            ScopeCylinder(parent, "IceScope_FrontRim",
                new Vector3(0, .105f, z + .105f), new Vector3(.047f, .018f, .047f), darkSteel);

            // العدستان الزجاجيتان
            ScopeCylinder(parent, "IceScope_RearLens",
                new Vector3(0, .105f, z - .116f), new Vector3(.034f, .006f, .034f), lens, .25f, true);
            ScopeCylinder(parent, "IceScope_FrontLens",
                new Vector3(0, .105f, z + .116f), new Vector3(.034f, .006f, .034f), lens, .25f, true);

            // قاعدة التثبيت فوق جسم السلاح
            ScopeCylinder(parent, "IceScope_Rail",
                new Vector3(0, .065f, z), new Vector3(.018f, .055f, .022f), steel);
        }

        static bool IsSightPart(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name == "Sight") return true;
            return false;
        }

        public static GameObject Build(WeaponStats s, out Transform muzzle)
        {
            muzzle = null;
            if (string.IsNullOrEmpty(s.model)) return null;
            var root = new GameObject(s.nameEn).transform;
            var pivot = new GameObject("Pivot").transform; pivot.SetParent(root, false);
            GameObject inst = null; bool real = false;
            if (GlbLoader.Available(s.model)) { inst = GlbLoader.Clone(s.model, pivot); real = inst != null; }
            if (inst == null)
            {
                var prefab = Resources.Load<GameObject>("Guns/" + s.model);
                if (prefab == null) { Object.Destroy(root.gameObject); return null; }
                inst = Object.Instantiate(prefab, pivot, false);
                inst.name = "Mesh";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            if (real && HdWeapon.IsHd(s.model)) HdWeapon.Apply(inst, s.id);

            // Both supplied meshes have their bore on Y=0 and muzzle along glTF -X.
            // GlbLoader mirrors X. Use measured metres instead of inferring up from the magazine.
            if (real && s.GreenSight)
            {
                // This GLB already points along +Z. Preserve its Sight and Rail node transforms.
                inst.transform.localScale = Vector3.one * .6f;
                inst.transform.localPosition = new Vector3(.002f,-.0904f,.264f);
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(root, false);
                muzzle.localPosition = Vector3.forward * (s.bodyLen + s.barrelLen + .012f);
                var flip = root.gameObject.AddComponent<GunFlip>();
                flip.key = s.model;
                flip.pivot = pivot;
                return root.gameObject;
            }
            if (real && s.PrivateRifle)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                inst.transform.localPosition = Vector3.forward * ((s.id == "camo4" ? .3981f : .42295f) - s.stockLen);
                muzzle = new GameObject("Muzzle").transform;
                muzzle.SetParent(root, false);
                muzzle.localPosition = Vector3.forward * (s.bodyLen + s.barrelLen + .012f);
                var marker = root.gameObject.AddComponent<GunFlip>();
                marker.key = s.model;
                marker.pivot = pivot;
                return root.gameObject;
            }

            // نقاط المجسم داخل فضاء الجذر
            var pts = new List<Vector3>();
            Matrix4x4 w2l = inst.transform.worldToLocalMatrix;
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null || !m.isReadable) continue;
                if (IsSightPart(mf.transform)) continue;   // السكوب المركّب لا يدخل في قياس اتجاه السلاح
                Matrix4x4 mat = w2l * mf.transform.localToWorldMatrix;
                var vs = m.vertices;
                int step = Mathf.Max(1, vs.Length / 4000);
                for (int i = 0; i < vs.Length; i += step) pts.Add(mat.MultiplyPoint3x4(vs[i]));
            }
            // Some imported weapon FBX files contain skinned renderers rather than MeshFilters.
            // Use renderer bounds as a safe fallback so those valid models are not discarded.
            if (pts.Count < 8)
            {
                Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
                for (int ri = 0; ri < renderers.Length; ri++)
                {
                    Renderer renderer = renderers[ri];
                    if (renderer == null) continue;
                    Bounds bounds = renderer.bounds;
                    Vector3 center = bounds.center;
                    Vector3 extents = bounds.extents;
                    for (int x = -1; x <= 1; x += 2)
                        for (int y = -1; y <= 1; y += 2)
                            for (int z = -1; z <= 1; z += 2)
                            {
                                Vector3 corner = center + Vector3.Scale(extents, new Vector3(x, y, z));
                                pts.Add(inst.transform.InverseTransformPoint(corner));
                            }
                }
            }
            if (pts.Count < 8) { Object.Destroy(root.gameObject); return null; }

            Vector3 mn = pts[0], mx = pts[0], sum = Vector3.zero;
            foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); sum += p; }
            Vector3 ext = mx - mn, cen = sum / pts.Count, off = cen - (mn + mx) * .5f;
            int lng = 0, sht = 0;
            for (int i = 1; i < 3; i++) { if (ext[i] > ext[lng]) lng = i; if (ext[i] < ext[sht]) sht = i; }
            if (lng == sht) sht = (lng + 1) % 3;
            int up = 3 - lng - sht;
            Vector3 fwd = Axis(lng) * (off[lng] > 0f ? -1f : 1f);
            Vector3 upv = Axis(up) * (off[up] >= 0f ? 1f : -1f);
            Quaternion q = Quaternion.Inverse(Quaternion.LookRotation(fwd, upv));

            // اتجاه الماسورة تلقائياً: طرف الماسورة هو الأرفع مقطعاً (الطرف الآخر كعب/مقبض أكبر).
            // لا نعتمد على مركز الكتلة وحده لأنه يخطئ في بعض النماذج (M4 النارية والرشاش الثقيل).
            {
                float zLo = float.MaxValue, zHi = float.MinValue;
                foreach (var p in pts) { float z = (q * p).z; if (z < zLo) zLo = z; if (z > zHi) zHi = z; }
                float sl = (zHi - zLo) * .06f;
                Vector3 loMin = new Vector3(1e9f, 1e9f, 0), loMax = new Vector3(-1e9f, -1e9f, 0);
                Vector3 hiMin = loMin, hiMax = loMax;
                foreach (var p in pts)
                {
                    Vector3 r0 = q * p;
                    if (r0.z <= zLo + sl)
                    {
                        loMin.x = Mathf.Min(loMin.x, r0.x); loMax.x = Mathf.Max(loMax.x, r0.x);
                        loMin.y = Mathf.Min(loMin.y, r0.y); loMax.y = Mathf.Max(loMax.y, r0.y);
                    }
                    if (r0.z >= zHi - sl)
                    {
                        hiMin.x = Mathf.Min(hiMin.x, r0.x); hiMax.x = Mathf.Max(hiMax.x, r0.x);
                        hiMin.y = Mathf.Min(hiMin.y, r0.y); hiMax.y = Mathf.Max(hiMax.y, r0.y);
                    }
                }
                float rearArea = (loMax.x - loMin.x) * (loMax.y - loMin.y);
                float frontArea = (hiMax.x - hiMin.x) * (hiMax.y - hiMin.y);
                if (frontArea > rearArea * 1.25f) q = Quaternion.AngleAxis(180f, Vector3.up) * q;
            }

            // Side projections of this collection face +Z, except the three blades.
            if (s.series >= 0)
            {
                q = Quaternion.identity;
                if (s.series == 13) q = Quaternion.Inverse(Quaternion.LookRotation(Vector3.right,Vector3.up));
                else if (Arsenal.Blade(s.series)) q = Quaternion.Inverse(Quaternion.LookRotation(Vector3.up,Vector3.left));
            }

            Vector3 mn2 = q * pts[0], mx2 = mn2;
            foreach (var p in pts) { Vector3 r = q * p; mn2 = Vector3.Min(mn2, r); mx2 = Vector3.Max(mx2, r); }
            Vector3 size2 = mx2 - mn2;
            if (size2.z < 1e-4f) { Object.Destroy(root.gameObject); return null; }

            float length = s.stockLen + s.bodyLen + s.barrelLen;
            float scale = length / size2.z;
            inst.transform.localRotation = q;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localPosition = -scale * (mn2 + mx2) * .5f;
            pivot.localPosition = new Vector3(0, .045f - scale * size2.y * .5f, (s.bodyLen + s.barrelLen - s.stockLen) * .5f);

            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (real) continue; // نماذج GLB تحتفظ بخاماتها الأصلية
                Mesh sourceMesh = null;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) sourceMesh = mf.sharedMesh;
                var smr = r as SkinnedMeshRenderer;
                if (smr != null) sourceMesh = smr.sharedMesh;
                int n = sourceMesh != null ? Mathf.Max(1, sourceMesh.subMeshCount) : 1;
                {
                    Color[] icePalette = s.id == "m4_ice"
                        ? new Color[] {
                            new Color(.18f, .48f, .68f),
                            new Color(.65f, .88f, 1f),
                            new Color(.08f, .16f, .24f),
                            new Color(.38f, .58f, .7f),
                            new Color(.78f, .94f, 1f)
                        }
                        : new Color[] {
                            new Color(.48f, .68f, .78f),
                            new Color(.82f, .92f, 1f),
                            new Color(.12f, .25f, .34f),
                            new Color(.58f, .72f, .82f),
                            new Color(.25f, .48f, .62f)
                        };

                    var ms = new Material[n];
                    for (int i = 0; i < n; i++)
                        ms[i] = Gfx.Mat(icePalette[i % icePalette.Length], .82f, .78f);
                    r.sharedMaterials = ms;
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            if (s.scope && !real)
                BuildIceScope(root, s);

            var mz = new GameObject("Muzzle").transform; mz.SetParent(root, false);
            mz.localPosition = new Vector3(0, .01f, s.bodyLen + s.barrelLen + .02f);
            muzzle = mz;

            var gf = root.gameObject.AddComponent<GunFlip>();
            gf.key = s.model; gf.pivot = pivot; gf.bits = PlayerPrefs.GetInt("gf2_" + s.model, 0); gf.Apply();
            return root.gameObject;
        }
    }
}
