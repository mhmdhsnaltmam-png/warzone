using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// خامة PBR كاملة لنموذجي M4 عالي الدقة (لكل من النارية والثلجية مجسمها وصورها).
    /// الصور في Resources/WeaponHD، ومجسما اللعبة بلا صور: Resources/Real/wz_m4_hd و wz_m4_ice_hd.
    public static class HdWeapon
    {
        public static bool IsHd(string model) { return model == "wz_m4_hd" || model == "wz_m4_ice_hd" || model == "wz_energy_rifle"; }
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly HashSet<int> tangentsDone = new HashSet<int>();

        public static void Apply(GameObject mesh, string weaponId)
        {
            if (weaponId == "energy") { ApplyEnergy(mesh); return; }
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
            // Ice fires down local -Z. Seat the base on the raised rail ahead of the iron sight.
            if (variant == "ice")
            {
                sight.transform.localPosition = new Vector3(0f, .107f, -.042f);
                sight.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            else sight.transform.localPosition = new Vector3(0f, .038f, .13f);
            if (variant == "ice" && mats.TryGetValue("ice", out var ice) && ice != null && ice.shader.name == "WarZone/Weapon")
                ice.EnableKeyword("WZ_ICE_RAIL");
            var mat = GetSight(tex);
            if (mat != null && mat.shader.name == "WarZone/Weapon") mat.EnableKeyword("WZ_HOLO");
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

        // البندقية الطاقية: جسم + مخزن زجاجي، وسكوب بصري كبير 4× (جسم + عدسات) مركّب على السكة.
        static void ApplyEnergy(GameObject gun)
        {
            var body = GetSight("energy_rifle", "energy_rifle");
            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m != null && tangentsDone.Add(m.GetInstanceID())) m.RecalculateTangents();
                var r = mf.GetComponent<MeshRenderer>();
                if (r != null && body != null) r.sharedMaterial = body;
            }
            if (!GlbLoader.Available("wz_energy_optic")) return;
            var optic = GlbLoader.Clone("wz_energy_optic", gun.transform);
            if (optic == null) return;
            optic.name = "Sight";
            optic.transform.localPosition = new Vector3(0f, .113f, .06f);
            optic.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var bodyMat = GetSight("energy_optic", "energy_optic");
            var glassMat = GetSight("energy_glass", "energy_glass");
            MeshFilter biggest = null;
            var mfs = optic.GetComponentsInChildren<MeshFilter>(true);
            foreach (var mf in mfs)
                if (mf.sharedMesh != null && (biggest == null || mf.sharedMesh.vertexCount > biggest.sharedMesh.vertexCount)) biggest = mf;
            foreach (var c in optic.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var mf in mfs)
            {
                var m = mf.sharedMesh;
                if (m != null && tangentsDone.Add(m.GetInstanceID())) m.RecalculateTangents();
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null) continue;
                var use = mf == biggest ? bodyMat : glassMat;
                if (use != null) r.sharedMaterial = use;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Material GetSight(string variant) { return GetSight("sight_" + variant, "sight_" + variant); }

        internal static Material GetPbr(string stem) { return GetSight(stem, stem); }

        static Material GetSight(string stem, string key0)
        {
            string variant = stem;
            string key = key0;
            if (mats.TryGetValue(key, out var cached) && cached != null) return cached;
            var shader = Shader.Find("WarZone/Weapon");
            if (shader == null || !shader.isSupported) shader = Shader.Find("WarZone/Lit");
            var baseMap = Resources.Load<Texture2D>("WeaponHD/" + variant + "_base");
            if (shader == null || baseMap == null) return null;
            var mat = new Material(shader) { name = "HD_Sight_" + variant };
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);
            var normal = Resources.Load<Texture2D>("WeaponHD/" + variant + "_normal");
            if (normal != null) mat.SetTexture("_BumpMap", normal);
            var mask = Resources.Load<Texture2D>("WeaponHD/" + variant + "_mask");
            if (mask != null) mat.SetTexture("_MaskMap", mask);
            var glow = Resources.Load<Texture2D>("WeaponHD/" + variant + "_glow");
            if (glow != null) { mat.SetTexture("_EmissionMap", glow); mat.SetColor("_EmissionColor", Color.white * (stem == "bag_ice" ? .35f : 2.4f)); }
            if (stem.StartsWith("bag_", System.StringComparison.Ordinal) && mat.HasProperty("_BagWeave"))
            {
                var weave = Resources.Load<Texture2D>("WeaponHD/bag_weave");
                if (weave)
                {
                    mat.SetTexture("_BagWeave", weave);
                    mat.EnableKeyword("WZ_BAG_WEAVE");
                }
            }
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
