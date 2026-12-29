using UnityEngine;

namespace WarZone
{
    // Generated references into the original CC0 library. No duplicate source textures.
    public sealed class WorldSurface : ScriptableObject
    {
        public Texture2D albedo, normal, arm;
        public float metres;
        [System.NonSerialized] Material shared;

        internal static Material Load(string key)
        {
            var set = Resources.Load<WorldSurface>("WarZone_URP/" + key);
            if (!set || !set.albedo || !set.normal || !set.arm || set.metres <= 0) return null;
            if (set.shared) return set.shared;
            var mat = Gfx.NewMat(Color.white, 0f, 1f);
            if (!mat || !mat.HasProperty("_PackedARM"))
            {
                if (mat) Destroy(mat);
                return null;
            }
            mat.name = key;
            mat.mainTexture = set.albedo;
            mat.mainTextureScale = Vector2.one / set.metres;
            mat.SetTexture("_BumpMap", set.normal);
            mat.SetTexture("_MetallicGlossMap", set.arm);
            mat.SetFloat("_BumpScale", .8f);
            mat.SetFloat("_PackedARM", 1f);
            if (key == "Forest_Ground_01" && mat.HasProperty("_ForestSoil"))
                mat.SetFloat("_ForestSoil", 1f);
            mat.SetFloat("_OcclusionStrength", .85f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICGLOSSMAP");
            set.shared = mat;
            return mat;
        }

        void OnDisable()
        {
            if (shared) Destroy(shared);
            shared = null;
        }
    }
}
