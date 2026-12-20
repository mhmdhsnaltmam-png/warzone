#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    internal static class ArsenalImport
    {
        internal static void Prepare()
        {
            var shader = Shader.Find("WarZone/Lit");
            if (!shader) throw new InvalidOperationException("Missing WarZone/Lit");
            foreach (var name in Arsenal.Names)
            {
                string path = "Assets/Resources/Arsenal/" + name;
                var color = AssetDatabase.LoadAssetAtPath<Texture2D>(path + ".jpg");
                if (!color) throw new InvalidDataException(name);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path + ".asset");
                bool create = !mesh;
                if (create) mesh = new Mesh { name = name };
                else mesh.Clear();
                using (var r = new BinaryReader(File.OpenRead("Assets/ArsenalSource/" + name + ".bytes")))
                {
                    int count = r.ReadInt32(), size = r.ReadInt32();
                    if (count < 3 || count > 65535 || size <= 0 || size % 3 != 0 ||
                        r.BaseStream.Length != 8L + count * 32L + size * 2L) throw new InvalidDataException(name);
                    var vertices = new Vector3[count];
                    var normals = new Vector3[count];
                    var uv = new Vector2[count];
                    var indices = new int[size];
                    for (int i = 0; i < count; i++)
                    {
                        vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        normals[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    }
                    for (int i = 0; i < size; i++)
                        if ((indices[i] = r.ReadUInt16()) >= count) throw new InvalidDataException(name);
                    mesh.vertices = vertices;
                    mesh.normals = normals;
                    mesh.uv = uv;
                    mesh.triangles = indices;
                    mesh.RecalculateBounds();
                }
                if (create) AssetDatabase.CreateAsset(mesh, path + ".asset");
                EditorUtility.SetDirty(mesh);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path + ".mat");
                if (!mat)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, path + ".mat");
                }
                mat.mainTexture = color;
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
        }
    }
}
#endif
