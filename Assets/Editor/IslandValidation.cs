using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone.EditorTools
{
    public static class IslandValidation
    {
        public static void Run()
        {
            const BuildTarget target = BuildTarget.Android;
            if (EditorUserBuildSettings.activeBuildTarget != target) throw new Exception("Android target required");
            PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);
            PlayerSettings.SetGraphicsAPIs(target,new[] { GraphicsDeviceType.OpenGLES3 });
            Phase1AssetImporter.Prepare();
            WarZoneUrpSetup.ConfigureForBuild();
            var apis = PlayerSettings.GetGraphicsAPIs(target);
            if (apis.Length != 1 || apis[0] != GraphicsDeviceType.OpenGLES3) throw new Exception("Expected GLES3 only");
            var keys = new HashSet<string>();
            using (var r = new BinaryReader(File.OpenRead("Assets/Resources/Real/IslandSkyline.bytes")))
            {
                if (r.ReadUInt32()!=0x314c5a57) throw new InvalidDataException();
                int n = r.ReadByte();
                for (int i=0;i<n;i++)
                {
                    string key = r.ReadString();
                    int tris = r.ReadUInt16();
                    if (!keys.Add(key) || tris==0 || tris*3>=65535 ||
                        !AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/Real/"+key+".bytes"))
                        throw new InvalidDataException(key);
                    r.BaseStream.Position += tris*21L;
                }
                if (r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException();
            }
            foreach (var site in GameBootstrap.Layout)
                if (!keys.Contains(site.res)) throw new InvalidDataException(site.res);
            var gravel = (Mesh)typeof(GrassField).GetMethod("GravelMesh",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null,null);
            if (!gravel || gravel.vertexCount!=15 || gravel.GetIndexCount(0)!=63) throw new Exception("Gravel topology");
            UnityEngine.Object.DestroyImmediate(gravel);
            var paths = Directory.GetFiles("Assets","*.shader",SearchOption.AllDirectories);
            if (paths.Length<7) throw new Exception("Missing shaders");
            const string output = "Temp/IslandGLES";
            Directory.CreateDirectory(output);
            var batch = new AssetBundleBuild { assetBundleName="islandshaders", assetNames=paths };
            var manifest = BuildPipeline.BuildAssetBundles(output,new[]{batch},
                BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.ForceRebuildAssetBundle,target);
            if (!manifest) throw new Exception("Android shader bundle failed");
            foreach (string path in paths)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new Exception("Shader failed "+path);
            }
            Debug.Log($"ISLAND_VALIDATION_OK version={Application.version} unity={Application.unityVersion} GLES3 shaders={paths.Length} models={keys.Count} sites={GameBootstrap.Layout.Length}");
        }
    }
}
