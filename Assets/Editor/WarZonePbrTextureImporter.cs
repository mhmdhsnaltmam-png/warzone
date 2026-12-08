#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// Applies mobile-conscious import settings to the imported Asphalt 02 PBR set.
    /// Diffuse is sRGB; normal, roughness and packed ARM maps are linear data.
    public sealed class WarZonePbrTextureImporter : AssetPostprocessor
    {
        const string AsphaltFolder = "Assets/WarZoneWorld/Materials/Asphalt_02/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(AsphaltFolder, StringComparison.Ordinal))
                return;

            var importer = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileName(assetPath);

            importer.maxTextureSize = 1024;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.compressionQuality = 50;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.alphaSource = TextureImporterAlphaSource.None;

            bool isNormal = file.EndsWith("_nor_gl_1k.jpg", StringComparison.OrdinalIgnoreCase);
            bool isLinearData = isNormal ||
                file.EndsWith("_rough_1k.jpg", StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith("_arm_1k.jpg", StringComparison.OrdinalIgnoreCase);

            importer.textureType = isNormal
                ? TextureImporterType.NormalMap
                : TextureImporterType.Default;
            importer.sRGBTexture = !isLinearData;
        }
    }
}
#endif
