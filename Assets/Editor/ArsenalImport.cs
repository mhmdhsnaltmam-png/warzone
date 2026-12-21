#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone.EditorTools
{
    internal static class ArsenalImport
    {
        static Texture2D ReadMap(BinaryReader reader, string path, string colorPath = null)
        {
            int size = reader.ReadInt32();
            if (size < 1 || size > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException(path);
            var bytes = reader.ReadBytes(size);
            if (colorPath != null) bytes = PackMask(bytes, colorPath);
            File.WriteAllBytes(path, bytes);
            if (colorPath != null) Debug.Log($"[V5Mask] {Path.GetFileNameWithoutExtension(colorPath)} original={size} packed={bytes.Length}");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return ConfigureMap(path, false);
        }

        // Editor only. Preserve roughness (G) and metallic (B). R is an accent mask
        // derived from bright chromatic paint, not a light on every metal surface.
        static byte[] PackMask(byte[] source, string colorPath)
        {
            var mask = new Texture2D(2, 2, TextureFormat.RGB24, false, true);
            var color = new Texture2D(2, 2, TextureFormat.RGB24, false, true);
            try
            {
                if (!mask.LoadImage(source) || !color.LoadImage(File.ReadAllBytes(colorPath)) ||
                    mask.width != color.width || mask.height != color.height)
                    throw new InvalidDataException(colorPath);
                var data = mask.GetPixels32();
                var paint = color.GetPixels32();
                for (int i = 0; i < data.Length; i++)
                {
                    var c = paint[i];
                    int peak = Math.Max((int)c.r, Math.Max((int)c.g, c.b));
                    int low = Math.Min((int)c.r, Math.Min((int)c.g, c.b));
                    data[i].r = (byte)(Math.Max(0, peak - 160) * (peak - low) / 95);
                }
                mask.SetPixels32(data);
                mask.Apply(false, false);
                return mask.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mask);
                UnityEngine.Object.DestroyImmediate(color);
            }
        }

        static Texture2D ConfigureMap(string path, bool color)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var android = importer.GetPlatformTextureSettings("Android");
            var format = path.EndsWith("_Normal.jpg", StringComparison.Ordinal)
                ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            if (!android.overridden || android.maxTextureSize != 2048 || android.format != format ||
                importer.sRGBTexture != color || !importer.mipmapEnabled || importer.maxTextureSize != 2048 ||
                importer.filterMode != FilterMode.Trilinear || importer.anisoLevel != 4 ||
                importer.textureCompression != TextureImporterCompression.CompressedHQ)
            {
                android.overridden = true;
                android.maxTextureSize = 2048;
                android.format = format;
                importer.SetPlatformTextureSettings(android);
                importer.sRGBTexture = color;
                importer.anisoLevel = 4;
                importer.filterMode = FilterMode.Trilinear;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!map) throw new InvalidDataException(path);
            return map;
        }

        static Material Surface(string path, Shader shader, bool glass)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetFloat("_Lens", glass ? 1f : 0f);
            mat.renderQueue = (int)(glass ? RenderQueue.Transparent : RenderQueue.Geometry);
            mat.SetInt("_ZWrite", glass ? 0 : 1);
            mat.SetInt("_Src", (int)(glass ? BlendMode.SrcAlpha : BlendMode.One));
            mat.SetInt("_Dst", (int)(glass ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static int[] Indices(BinaryReader r, int size, int count)
        {
            var indices = new int[size];
            for (int i = 0; i < size; i++)
                if ((indices[i] = r.ReadUInt16()) >= count) throw new InvalidDataException();
            return indices;
        }

        // One chamfered rail block, shared by all tall mounts. No runtime mesh generation.
        static void PrepareRiser()
        {
            const string path = "Assets/Resources/Arsenal/OpticRiser.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool create = !mesh;
            if (create) mesh = new Mesh { name = "OpticRiser" };
            else mesh.Clear();
            var section = new[] { new Vector2(-.5f,-.38f), new Vector2(-.34f,-.5f),
                new Vector2(.34f,-.5f), new Vector2(.5f,-.38f), new Vector2(.5f,.38f),
                new Vector2(.34f,.5f), new Vector2(-.34f,.5f), new Vector2(-.5f,.38f) };
            var points = new Vector3[48];
            var triangles = new System.Collections.Generic.List<int>(84);
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8, a = 4 * i;
                points[a] = points[32+i] = (Vector3)section[i] - Vector3.forward * .5f;
                points[a+1] = (Vector3)section[j] - Vector3.forward * .5f;
                points[a+2] = points[a+1] + Vector3.forward;
                points[a+3] = points[40+i] = points[a] + Vector3.forward;
                triangles.AddRange(new[] { a,a+1,a+2, a,a+2,a+3 });
                if (i > 0 && i < 7) triangles.AddRange(new[] { 32,33+i,32+i, 40,40+i,41+i });
            }
            var colors = new Color[48];
            var factors = new System.Collections.Generic.List<Vector4>(48);
            for (int i = 0; i < points.Length; i++)
            {
                colors[i] = new Color(.036f,.041f,.049f,1f);
                factors.Add(new Vector4(.68f,.39f,0,0));
            }
            mesh.vertices = points;
            mesh.colors = colors;
            mesh.SetUVs(1, factors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            if (create) AssetDatabase.CreateAsset(mesh, path);
            EditorUtility.SetDirty(mesh);
        }

        internal static void Prepare()
        {
            var shader = Shader.Find("WarZone/ArsenalPBR");
            if (!shader) throw new InvalidOperationException("Missing ArsenalPBR shader");
            PrepareRiser();
            var finish = ConfigureMap("Assets/ArsenalSource/Brushed.png", false);
            foreach (var name in Arsenal.Names)
            {
                string path = "Assets/Resources/Arsenal/" + name;
                string source = "Assets/ArsenalSource/" + name;
                var color = ConfigureMap(path + ".jpg", true);
                if (!color) throw new InvalidDataException(name);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path + ".asset");
                bool create = !mesh;
                if (create) mesh = new Mesh { name = name };
                else mesh.Clear();
                using (var r = new BinaryReader(File.OpenRead(source + ".bytes")))
                {
                    if (r.ReadUInt32() != 0x56354844) throw new InvalidDataException(name);
                    int count = r.ReadInt32(), size = r.ReadInt32(), glass = r.ReadInt32();
                    if (count < 3 || count > 65535 || size <= 0 || size % 3 != 0 ||
                        glass < 0 || glass % 3 != 0 || 16L + count*64L + 2L*(size+(long)glass) > r.BaseStream.Length)
                        throw new InvalidDataException(name);
                    var vertices = new Vector3[count];
                    var normals = new Vector3[count];
                    var uv = new Vector2[count];
                    var colors = new Color[count];
                    var factors = new System.Collections.Generic.List<Vector4>(count);
                    for (int i = 0; i < count; i++)
                    {
                        vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        normals[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        colors[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        factors.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    }
                    mesh.vertices = vertices;
                    mesh.normals = normals;
                    mesh.uv = uv;
                    mesh.colors = colors;
                    mesh.SetUVs(1, factors);
                    mesh.subMeshCount = glass > 0 ? 2 : 1;
                    mesh.SetTriangles(Indices(r,size,count),0);
                    if (glass > 0)
                    {
                        mesh.SetTriangles(Indices(r,glass,count),1);
                        Surface(path + "_PBRLens.mat", shader, true);
                    }
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    var mat = Surface(path + "_PBR.mat", shader, false);
                    mat.SetTexture("_BaseMap", color);
                    mat.SetTexture("_Finish", finish);
                    mat.SetTexture("_DetailNormal", ReadMap(r,source + "_PBR_Normal.jpg"));
                    mat.SetTexture("_RoughMetal", ReadMap(r,source + "_PBR_Mask.png", path + ".jpg"));
                    if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException(name);
                }
                if (create) AssetDatabase.CreateAsset(mesh, path + ".asset");
                EditorUtility.SetDirty(mesh);
            }
        }
    }
}
#endif
