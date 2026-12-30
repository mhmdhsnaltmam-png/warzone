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
                if (mat) Gfx.ReleasePrivate(mat);
                return null;
            }
            mat.name = key;
            mat.mainTexture = set.albedo;
            mat.mainTextureScale = Vector2.one / set.metres;
            mat.SetTexture("_BumpMap", set.normal);
            mat.SetTexture("_MetallicGlossMap", set.arm);
            mat.SetFloat("_BumpScale", .8f);
            mat.SetFloat("_PackedARM", 1f);
            mat.SetFloat("_OcclusionStrength", .85f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICGLOSSMAP");
            set.shared = mat;
            return mat;
        }

        // Use the same imported sets as the single-surface fallback, including their physical scale.
        internal static Material IslandGround(Material soil, Material rock, Material sand, Texture bank)
        {
            if (Gfx.Unlit) return null;
            Material primary = Packed(soil) ? soil : Packed(rock) ? rock : Packed(sand) ? sand : null;
            if (!primary) return null;
            // A single absent texture set must not remove the distant mountains.
            if (!Packed(soil)) soil=primary;
            if (!Packed(rock)) rock=primary;
            if (!Packed(sand)) sand=primary;
            if (!bank) bank=soil.mainTexture;
            var shader = Resources.Load<Shader>("Shaders/IslandGround");
            if (!shader || !shader.isSupported) return null;
            var mat = new Material(shader) { name = "Island surface" };
            Bind(mat, "_Soil", soil);
            Bind(mat, "_Rock", rock);
            Bind(mat, "_Sand", sand);
            mat.SetTexture("_Bank", bank);
            Material asphalt = Load("Asphalt_02");
            mat.SetTexture("_Paving", asphalt ? asphalt.mainTexture : bank);
            mat.SetVector("_Scale", new Vector4(soil.mainTextureScale.x, rock.mainTextureScale.x,
                sand.mainTextureScale.x, .25f));
            return mat;
        }

        static bool Packed(Material source) => source && source.HasProperty("_PackedARM") &&
            source.GetFloat("_PackedARM") > .5f && source.mainTexture &&
            source.GetTexture("_BumpMap") && source.GetTexture("_MetallicGlossMap");

        static void Bind(Material mat, string layer, Material source)
        {
            mat.SetTexture(layer, source.mainTexture);
            mat.SetTexture(layer + "Normal", source.GetTexture("_BumpMap"));
            mat.SetTexture(layer + "ARM", source.GetTexture("_MetallicGlossMap"));
        }

        void OnDisable()
        {
            if (shared) Gfx.ReleasePrivate(shared);
            shared = null;
        }
    }
}
