#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// Applies mobile-conscious import settings to the imported Poly Haven PBR sets.
    /// Diffuse is sRGB; normal, roughness and packed ARM maps are linear data.
    public sealed class WarZonePbrTextureImporter : AssetPostprocessor
    {
        const string PbrMaterialsRoot = "Assets/WarZoneWorld/Materials/";

        internal static void PrepareSurfaces(string folder)
        {
            Prepare(folder, "HeadlandDuff", "headlandduff", 3.5f);
            Prepare(folder, "HeadlandSlate", "headlandslate", 5f);
            Prepare(folder, "HeadlandShingle", "headlandshingle", 3f);
            Prepare(folder, "Asphalt_02", "asphalt_02", 4f);
            Prepare(folder, "Forest_Ground_01", "forrest_ground_01", 5f);
            Prepare(folder, "Aerial_Rocks_02", "aerial_rocks_02", 8f);
            Prepare(folder, "Coast_Sand_Rocks_02", "coast_sand_rocks_02", 4f);
            Prepare(folder, "Concrete_Floor_Worn_001", "concrete_floor_worn_001", 4f);
            Prepare(folder, "Green_Metal_Rust", "green_metal_rust", 2f);
        }

        static void Prepare(string folder, string key, string stem, float metres)
        {
            string prefix = PbrMaterialsRoot + key + "/" + stem;
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "_diff_1k.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "_nor_gl_1k.jpg");
            var arm = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "_arm_1k.jpg");
            if (!albedo || !normal || !arm) return;
            string path = folder + "/" + key + ".asset";
            var set = AssetDatabase.LoadAssetAtPath<WorldSurface>(path);
            if (set && set.albedo == albedo && set.arm == arm && set.normal == normal && set.metres == metres) return;
            bool create = !set;
            if (create) set = ScriptableObject.CreateInstance<WorldSurface>();
            set.albedo = albedo;
            set.normal = normal;
            set.arm = arm;
            set.metres = metres;
            if (create) AssetDatabase.CreateAsset(set, path);
            else EditorUtility.SetDirty(set);
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(PbrMaterialsRoot, StringComparison.Ordinal))
                return;

            var importer = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileName(assetPath);

            importer.maxTextureSize = 1024;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.compressionQuality = 50;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.isReadable = false;
            importer.alphaSource = TextureImporterAlphaSource.None;

            bool isNormal = file.EndsWith("_nor_gl_1k.jpg", StringComparison.OrdinalIgnoreCase);
            bool isLinearData = isNormal ||
                file.EndsWith("_rough_1k.jpg", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith("_arm_1k.jpg", StringComparison.OrdinalIgnoreCase);

            importer.textureType = isNormal
                ? TextureImporterType.NormalMap
                : TextureImporterType.Default;
            importer.sRGBTexture = !isLinearData;
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 1024;
            android.format = isNormal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
        }
    }
}
#endif
