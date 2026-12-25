using UnityEditor;
using UnityEngine;

/// صور الأسلحة عالية الدقة: بأبعادها الأصلية (حتى 8192) مع ضغط ASTC لتوفير ذاكرة الهاتف.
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
        a.maxTextureSize = 8192;
        a.format = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
        t.SetPlatformTextureSettings(a);
    }
}
