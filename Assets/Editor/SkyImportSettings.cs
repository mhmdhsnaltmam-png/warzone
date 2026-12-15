#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// صورة السماء البانورامية: بلا mipmaps (تمنع خط اللحام)، تتكرر أفقياً فقط.
class SkyImportSettings : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("Resources/Sky/day_clouds")) return;
        var t = (TextureImporter)assetImporter;
        t.mipmapEnabled = false;
        t.wrapModeU = TextureWrapMode.Repeat;
        t.wrapModeV = TextureWrapMode.Clamp;
        t.maxTextureSize = 2048;
        t.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
#endif
