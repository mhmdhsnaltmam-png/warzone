using UnityEditor;
using UnityEngine;

/// Preserve source resolution. Limit Android imports by texture role.
public class WeaponHdImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/WeaponHD/")) return;
        var t = (TextureImporter)assetImporter;
        bool normal = assetPath.EndsWith("_normal.png");
        bool mask = assetPath.EndsWith("_mask.png");
        t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        t.sRGBTexture = !normal && !mask;
        t.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        t.alphaIsTransparency = false;
        t.mipmapEnabled = true;
        t.anisoLevel = 8;
        t.filterMode = FilterMode.Trilinear;
        t.maxTextureSize = 8192;
        var a = t.GetPlatformTextureSettings("Android");
        a.overridden = true;
        a.maxTextureSize = assetPath.Contains("/m4_") && !assetPath.EndsWith("_glow.png") ? 4096 : 2048;
        a.format = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
        t.SetPlatformTextureSettings(a);
    }
}
