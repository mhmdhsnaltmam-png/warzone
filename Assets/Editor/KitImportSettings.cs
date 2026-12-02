#if UNITY_EDITOR
using UnityEditor;

/// صورة ألوان السيارات: قابلة للقراءة، بلا ضغط ولا تنعيم (نقرأ منها ألوان الأوجه).
public class KitImportSettings : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/Kit/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.isReadable = true;
        ti.mipmapEnabled = false;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.filterMode = UnityEngine.FilterMode.Point;
        ti.npotScale = TextureImporterNPOTScale.None;
    }
}
#endif
