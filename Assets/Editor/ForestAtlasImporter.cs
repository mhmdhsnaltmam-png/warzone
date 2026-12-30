using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// High-resolution import settings for the forest atlas (keeps leaf coverage in distant mipmaps).
    public class ForestAtlasImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("Resources/Forest/")) return;
            var t = (TextureImporter)assetImporter;
            t.maxTextureSize = 2048;
            t.mipmapEnabled = true;
            t.mipMapsPreserveCoverage = true;
            t.alphaTestReferenceValue = .4f;
            t.alphaIsTransparency = true;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 4;
            t.wrapMode = TextureWrapMode.Clamp;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
