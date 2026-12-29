using UnityEditor;
using UnityEngine;

/// شبكات المؤثرات (Resources/FxSheets): ألفا حقيقي، حواف مثبتة، ضغط ASTC على أندرويد.
public class FxSheetImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/FxSheets/")) return;
        var t = (TextureImporter)assetImporter;
        t.textureType = TextureImporterType.Default;
        t.sRGBTexture = true;
        t.alphaSource = TextureImporterAlphaSource.FromInput;
        t.alphaIsTransparency = true;
        t.mipmapEnabled = true;
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        t.npotScale = TextureImporterNPOTScale.None;
        t.maxTextureSize = 4096;
        var a = t.GetPlatformTextureSettings("Android");
        a.overridden = true;
        // Keep full frame margins while capping residency of the nine spinning case sheets.
        a.maxTextureSize = assetPath.Contains("/shell_") ? 2048 : 4096;
        a.format = TextureImporterFormat.ASTC_6x6;
        t.SetPlatformTextureSettings(a);
    }
}
