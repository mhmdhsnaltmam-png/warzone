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
        [MenuItem("War Zone/Review/Check imported Headlands assets")]
        static void CheckHeadlands()
        {
            const string world = "Assets/Resources/Headlands/";
            var survey = AssetDatabase.LoadAssetAtPath<Texture2D>(world+"Survey.png");
            var import = AssetImporter.GetAtPath(world+"Survey.png") as TextureImporter;
            if (!import || import.sRGBTexture || !survey || survey.width!=2048 || survey.height!=2048 ||
                survey.mipmapCount<2 || survey.wrapMode!=TextureWrapMode.Clamp)
                throw new InvalidDataException("Survey texture size, wrap or colour space");
            const int count = 641*641;
            foreach (string key in new[]{"Relief","Cover","Paving","Talus","Horizon"})
            {
                var data=AssetDatabase.LoadAssetAtPath<TextAsset>(world+key+".bytes");
                if (!data) throw new InvalidDataException("Missing "+key);
                int bytes=data.bytes.Length;
                if (bytes==0 || (key=="Relief" && bytes!=count*2) || (key=="Cover" && bytes!=count) ||
                    (key=="Paving" && bytes!=(count+7)/8) || (key=="Talus" && bytes%20!=0))
                    throw new InvalidDataException("Corrupt "+key);
            }
            using (var input=new BinaryReader(File.OpenRead(world+"Horizon.bytes")))
            {
                for (int tile=0;tile<64;tile++)
                {
                    int n=input.ReadInt32(), indices=input.ReadInt32();
                    if (n<320 || n>6561 || indices!=3*(2*n-322)) throw new InvalidDataException("Tile "+tile);
                    for (int i=0;i<n;i++)
                        if (input.ReadUInt16()>=6561) throw new InvalidDataException("Elevation index");
                    for (int i=0;i<indices;i++)
                        if (input.ReadUInt16()>=n) throw new InvalidDataException("Triangle index");
                }
                if (input.BaseStream.Position!=input.BaseStream.Length) throw new InvalidDataException("Horizon size");
            }
            foreach (var key in new[]{"HeadlandDuff","HeadlandSlate","HeadlandShingle","Asphalt_02"})
            {
                var set=AssetDatabase.LoadAssetAtPath<WorldSurface>("Assets/Resources/WarZone_URP/"+key+".asset");
                if (!set || !set.albedo || !set.normal || !set.arm || set.metres<=0 ||
                    set.normal.mipmapCount<2 || set.arm.mipmapCount<2 || set.albedo.mipmapCount<2)
                    throw new InvalidDataException("Missing material inputs for "+key);
            }
            foreach (var key in new[]{"headland_atlas","sedges","slate"})
            {
                var tex=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Forest/"+key+".png");
                if (!tex || tex.mipmapCount<2) throw new InvalidDataException("Missing forest texture "+key);
            }
            foreach (var key in new[]{"sedgeFan","slate0","slate1","slate2","slate3"})
            {
                var mesh=ModelLoader.Load(key);
                try
                {
                    if (!mesh || mesh.vertexCount<3 || mesh.GetIndexCount(0)==0 ||
                        mesh.tangents.Length!=mesh.vertexCount || mesh.bounds.size.y<=0)
                        throw new InvalidDataException("Invalid model "+key);
                }
                finally { if (mesh) UnityEngine.Object.DestroyImmediate(mesh); }
            }
            if (GameBootstrap.Layout.Length!=108) throw new InvalidDataException("Expected 108 buildings");
            Debug.Log("Headlands asset checks passed. Play mode and GPU checks are separate.");
        }

        public static void Run()
        {
            const BuildTarget target = BuildTarget.Android;
            if (EditorUserBuildSettings.activeBuildTarget != target) throw new Exception("Android target required");
            PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);
            PlayerSettings.SetGraphicsAPIs(target,new[] { GraphicsDeviceType.OpenGLES3 });
            Phase1AssetImporter.Prepare();
            WarZoneUrpSetup.ConfigureForBuild();
            CheckHeadlands();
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
