using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// خامة PBR كاملة لنموذجي M4 عالي الدقة (لكل من النارية والثلجية مجسمها وصورها).
    /// الصور في Resources/WeaponHD، ومجسما اللعبة بلا صور: Resources/Real/wz_m4_hd و wz_m4_ice_hd.
    public static class HdWeapon
    {
        public static bool IsHd(string model) { return model == "wz_m4_hd" || model == "wz_m4_ice_hd"; }
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly HashSet<int> tangentsDone = new HashSet<int>();

        public static void Apply(GameObject mesh, string weaponId)
        {
            var mat = Get(weaponId == "m4_ice" ? "ice" : "fire");
            foreach (var mf in mesh.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                // قارئ GLB لا يحسب المماسات، وخريطة Normal تحتاجها.
                if (m != null && tangentsDone.Add(m.GetInstanceID())) m.RecalculateTangents();
                var r = mf.GetComponent<MeshRenderer>();
                if (r != null && mat != null) r.sharedMaterial = mat;
            }
            AttachSight(mesh, weaponId == "m4_ice" ? "ice" : "fire");
        }

        // سكوب صغير مستقل (مجسم + صور خاصة به) يُركَّب على سكة M4 بعد تطبيق خامة السلاح.
        // الإحداثيات بفضاء مجسم M4 الخام (X معكوس): Unity(x,y,z) = (-bx, bz, -by) من إحداثيات Blender.
        static void AttachSight(GameObject gun, string variant)
        {
            string model = variant == "ice" ? "wz_sight_ice" : "wz_sight_lava";
            string tex = variant == "ice" ? "ice" : "lava";
            if (!GlbLoader.Available(model)) return;
            var sight = GlbLoader.Clone(model, gun.transform);
            if (sight == null) return;
            sight.name = "Sight";
            if (variant == "ice") { sight.transform.localPosition = new Vector3(0f, .082f, .075f); }
            else
            {
                // M4 النارية: فوهتها نحو -Y في المجسم، لذا يدور السكوب نصف دورة لتواجه عدسته الرامي.
                sight.transform.localPosition = new Vector3(0f, .036f, .13f);
                sight.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            var mat = GetSight(tex);
            foreach (var c in sight.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var mf in sight.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m != null && tangentsDone.Add(m.GetInstanceID())) m.RecalculateTangents();
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null) continue;
                if (mat != null) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Material GetSight(string variant)
        {
            string key = "sight_" + variant;
            if (mats.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = Shader.Find("WarZone/Weapon");
            if (shader == null || !shader.isSupported) shader = Shader.Find("WarZone/Lit");
            var baseMap = Resources.Load<Texture2D>("WeaponHD/sight_" + variant + "_base");
            if (shader == null || baseMap == null) return null;
            var mat = new Material(shader) { name = "HD_Sight_" + variant };
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);
            var normal = Resources.Load<Texture2D>("WeaponHD/sight_" + variant + "_normal");
            if (normal != null) mat.SetTexture("_BumpMap", normal);
            var mask = Resources.Load<Texture2D>("WeaponHD/sight_" + variant + "_mask");
            if (mask != null) mat.SetTexture("_MaskMap", mask);
            var glow = Resources.Load<Texture2D>("WeaponHD/sight_" + variant + "_glow");
            if (glow != null) mat.SetTexture("_EmissionMap", glow);
            mats[key] = mat;
            return mat;
        }

        static Material Get(string variant)
        {
            if (mats.TryGetValue(variant, out var cached) && cached != null) return cached;
            // لا نستخدم URP/Lit: مجسمات تستخدمها تختفي في هذه اللعبة.
            var shader = Shader.Find("WarZone/Weapon");
            if (shader == null || !shader.isSupported) shader = Shader.Find("WarZone/Lit");   // يبقى السلاح ظاهراً
            var baseMap = Resources.Load<Texture2D>("WeaponHD/m4_" + variant + "_base");
            if (shader == null || baseMap == null)
            {
                Debug.LogError("[HdWeapon] missing shader or texture for " + variant);
                return null;
            }
            var mat = new Material(shader) { name = "HD_M4_" + variant };
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);

            var normal = Resources.Load<Texture2D>(variant == "ice" ? "WeaponHD/m4_ice_normal" : "WeaponHD/m4_normal");
            if (normal != null) mat.SetTexture("_BumpMap", normal);
            var mask = Resources.Load<Texture2D>(variant == "ice" ? "WeaponHD/m4_ice_mask" : "WeaponHD/m4_mask");
            if (mask != null) mat.SetTexture("_MaskMap", mask);
            var glow = Resources.Load<Texture2D>("WeaponHD/m4_" + variant + "_glow");
            if (glow != null) mat.SetTexture("_EmissionMap", glow);
            mats[variant] = mat;
            return mat;
        }
    }
}
