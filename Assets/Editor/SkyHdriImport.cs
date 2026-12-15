using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// يضبط تلقائياً إعدادات استيراد صور السماء الموضوعة في Assets/Resources/Sky/
    /// (حد أقصى 2048 حتى لا يكبر الـ APK، بدون mipmaps، لفّ أفقي فقط).
    public class SkyHdriImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            string p = assetPath.Replace('\\', '/');
            if (!p.Contains("Resources/Sky/")) return;

            var ti = (TextureImporter)assetImporter;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.maxTextureSize = 2048;
            ti.mipmapEnabled = false;
            ti.isReadable = false;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapModeU = TextureWrapMode.Repeat;
            ti.wrapModeV = TextureWrapMode.Clamp;
        }
    }
}
