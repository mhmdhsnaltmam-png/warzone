#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    // Source channels are only read in the editor. The player samples a single compressed mask.
    internal sealed class CharacterSurfaceImporter : AssetPostprocessor
    {
        const string Root = "Assets/WarZonePhase1/Textures/";
        const string Mask = "WarZoneMetalSmooth.png";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal) &&
                !assetPath.StartsWith("Assets/WarZoneOutfits/", StringComparison.Ordinal)) return;
            string file = Path.GetFileName(assetPath);
            bool normal = file.StartsWith("NormalGL_", StringComparison.OrdinalIgnoreCase);
            bool channel = file.StartsWith("temp_ORM_", StringComparison.OrdinalIgnoreCase);
            bool packed = file == Mask;
            var t = (TextureImporter)assetImporter;
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = !normal && !channel && !packed;
            t.alphaSource = packed ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            t.alphaIsTransparency = false;
            t.isReadable = channel;
            t.mipmapEnabled = !channel;
            t.maxTextureSize = channel || packed ? 1024 : 2048;
            t.anisoLevel = 4;
            t.filterMode = FilterMode.Trilinear;
            var android = t.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = t.maxTextureSize;
            android.format = channel ? TextureImporterFormat.RGB24 :
                normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            t.SetPlatformTextureSettings(android);
            if (channel) t.textureCompression = TextureImporterCompression.Uncompressed;
        }

        internal static void Bind(Material target, string rig)
        {
            string folder = Root + rig;
            if (!Directory.Exists(folder))
            {
                // Colour-only hero atlases have no per-pixel gloss measurement.
                if (!target.GetTexture("_MetallicGlossMap") && !target.GetTexture("_BumpMap"))
                    target.SetFloat("_Glossiness",.27f);
                return;
            }
            Texture2D normal = null, metal = null, roughness = null;
            foreach (var path in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (path.EndsWith(".meta",StringComparison.OrdinalIgnoreCase)) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                string asset = path.Replace('\\','/');
                if (file.StartsWith("NormalGL_",StringComparison.OrdinalIgnoreCase))
                    normal = AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
                else if (file.EndsWith("_Metallic",StringComparison.OrdinalIgnoreCase))
                    metal = AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
                else if (file.EndsWith("_Roughness",StringComparison.OrdinalIgnoreCase))
                    roughness = AssetDatabase.LoadAssetAtPath<Texture2D>(asset);
            }
            if (normal)
            {
                target.SetTexture("_BumpMap",normal);
                target.SetFloat("_BumpScale",1f);
                target.EnableKeyword("_NORMALMAP");
            }
            if (!metal || !roughness || !metal.isReadable || !roughness.isReadable ||
                metal.width != roughness.width || metal.height != roughness.height)
            {
                Debug.LogWarning("WAR ZONE: no matched metallic and roughness channels for " + rig);
                return;
            }
            var packed = Pack(folder + "/" + Mask, metal, roughness);
            if (!packed) return;
            target.SetTexture("_MetallicGlossMap",packed);
            target.SetFloat("_Glossiness",1f);
            target.SetFloat("_GlossMapScale",1f);
            target.EnableKeyword("_METALLICGLOSSMAP");
        }

        static Texture2D Pack(string path, Texture2D metal, Texture2D roughness)
        {
            var pixels = metal.GetPixels32();
            var rough = roughness.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(pixels[i].r,0,0,(byte)(255-rough[i].r));
            var staging = new Texture2D(metal.width,metal.height,TextureFormat.RGBA32,false,true);
            try
            {
                staging.SetPixels32(pixels);
                staging.Apply(false,false);
                File.WriteAllBytes(path, staging.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(staging); }
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
