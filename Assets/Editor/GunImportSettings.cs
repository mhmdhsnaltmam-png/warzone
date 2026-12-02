#if UNITY_EDITOR
using UnityEditor;

/// إعدادات استيراد نماذج الأسلحة: بدون مواد (لا تحتاج شيدر Standard) وقابلة للقراءة لتوجيهها آلياً.
public class GunImportSettings : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.Contains("/Resources/Guns/")) return;
        var mi = (ModelImporter)assetImporter;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.isReadable = true;
        mi.importAnimation = false;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importBlendShapes = false;
    }
}
#endif
