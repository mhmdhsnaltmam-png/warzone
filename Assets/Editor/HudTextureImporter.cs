using UnityEditor;

/// صور الواجهة: بلا تصغير ولا ضغط حتى تبقى حادّة.
public class HudTextureImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.EndsWith("/Resources/Arsenal/Icons.png") && !assetPath.Contains("/Resources/HUD_REF/") && !assetPath.Contains("/Resources/HUD_ICONS/") && !assetPath.Contains("/Resources/HUD_UAV/") && !assetPath.Contains("/Resources/Reticles/")) return;
        var importer = (TextureImporter)assetImporter;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
    }
}
