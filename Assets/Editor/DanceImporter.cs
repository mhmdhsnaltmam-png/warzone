using UnityEditor;

sealed class DanceImporter : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/Resources/Dances/")) return;
        var m = (ModelImporter)assetImporter;
        m.importAnimation = true;
        m.materialImportMode = ModelImporterMaterialImportMode.None;
        m.animationType = ModelImporterAnimationType.Human;
        m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        m.animationCompression = ModelImporterAnimationCompression.Optimal;
        var clips = m.defaultClipAnimations;
        foreach (var clip in clips)
        {
            clip.lockRootPositionXZ = true;
            clip.lockRootRotation = true;
            clip.lockRootHeightY = true;
            clip.keepOriginalPositionY = true;
            clip.keepOriginalOrientation = true;
            clip.loopTime = false;
        }
        if (clips.Length > 0) m.clipAnimations = clips;
    }

    void OnPreprocessTexture()
    {
        if (assetPath != "Assets/Resources/Dances/Icons.png") return;
        var t = (TextureImporter)assetImporter;
        t.alphaIsTransparency = true;
        t.npotScale = TextureImporterNPOTScale.None;
        t.mipmapEnabled = false;
        t.maxTextureSize = 2048;
    }
}
