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
        static Texture2D ReadMap(BinaryReader reader, string path)
        {
            int size = reader.ReadInt32();
            if (size < 1 || size > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException(path);
            File.WriteAllBytes(path, reader.ReadBytes(size));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.sRGBTexture || !importer.mipmapEnabled || importer.maxTextureSize != 2048)
            {
                importer.sRGBTexture = false;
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

        internal static void Prepare()
        {
            var shader = Shader.Find("WarZone/ArsenalHD");
            if (!shader) throw new InvalidOperationException("Missing ArsenalHD shader");
            foreach (var name in Arsenal.Names)
            {
                string path = "Assets/Resources/Arsenal/" + name;
                string source = "Assets/ArsenalSource/" + name;
                var color = AssetDatabase.LoadAssetAtPath<Texture2D>(path + ".jpg");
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
                        Surface(path + "_Lens.mat", shader, true);
                    }
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    var mat = Surface(path + ".mat", shader, false);
                    mat.SetTexture("_BaseMap", color);
                    mat.SetTexture("_DetailNormal", ReadMap(r,source + "_Normal.jpg"));
                    mat.SetTexture("_RoughMetal", ReadMap(r,source + "_RM.jpg"));
                    if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException(name);
                }
                if (create) AssetDatabase.CreateAsset(mesh, path + ".asset");
                EditorUtility.SetDirty(mesh);
            }
        }
    }
}
#endif
