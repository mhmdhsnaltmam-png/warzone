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
        }

        static Material Get(string variant)
        {
            if (mats.TryGetValue(variant, out var cached) && cached != null) return cached;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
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
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }

            var mask = Resources.Load<Texture2D>(variant == "ice" ? "WeaponHD/m4_ice_mask" : "WeaponHD/m4_mask");
            if (mask != null)
            {
                mat.SetTexture("_MetallicGlossMap", mask);
                mat.SetFloat("_Smoothness", 1f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }

            var glow = Resources.Load<Texture2D>("WeaponHD/m4_" + variant + "_glow");
            if (glow != null)
            {
                mat.SetTexture("_EmissionMap", glow);
                mat.SetColor("_EmissionColor", Color.white * 1.1f);
                mat.EnableKeyword("_EMISSION");
            }
            mats[variant] = mat;
            return mat;
        }
    }
}
