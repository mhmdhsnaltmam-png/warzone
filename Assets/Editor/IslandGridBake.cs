#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// The survey is generated offline. Fail a validation run instead of serving an old terrain cache.
internal sealed class IslandGridBake : AssetPostprocessor
{
    internal static void Prepare(string directory)
    {
        const string root="Assets/Resources/Headlands/";
        const int count=641*641;
        if (new FileInfo(root+"Relief.bytes").Length!=count*2 ||
            new FileInfo(root+"Cover.bytes").Length!=count ||
            !AssetDatabase.LoadAssetAtPath<Texture2D>(root+"Survey.png"))
            throw new InvalidDataException("Regenerate the island with Tools/art/bake_headlands.py");
    }

    void OnPreprocessTexture()
    {
        if (assetPath!="Assets/Resources/Headlands/Survey.png") return;
        var tex=(TextureImporter)assetImporter;
        tex.maxTextureSize=2048;
        tex.sRGBTexture=false;
        tex.mipmapEnabled=true;
        tex.wrapMode=TextureWrapMode.Clamp;
        tex.filterMode=FilterMode.Trilinear;
        tex.textureCompression=TextureImporterCompression.Uncompressed;
    }
}
#endif
