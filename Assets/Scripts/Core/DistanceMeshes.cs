using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Build once per GLB template. Clones share the compact meshes and original materials.
    internal static class DistanceMeshes
    {
        internal static void Attach(GameObject root, int sourceLength, List<MeshFilter> parts)
        {
            string key = root.name;
            if (key != "Car_Bugatti" && key != "Prop_BR" && key != "Prop_Caligrath" && key != "Prop_Chicken") return;
            var asset = Resources.Load<TextAsset>("DistanceMeshes/" + key);
            if (!asset) return;
            var data = asset.bytes;
            Resources.UnloadAsset(asset);
            if (!Valid(data, sourceLength, parts, out int capacity)) return;

            var scratch = new Scratch(capacity);
            var near = new List<Renderer>();
            var far = new List<Renderer>();
            int pos = 12;
            foreach (var part in parts)
            {
                int count = BitConverter.ToInt32(data, pos + 8);
                pos += 12;
                if (count == 0) continue; // Small parts remain visible at every distance.
                var original = part.GetComponent<MeshRenderer>();
                var node = new GameObject("Distance") { layer = part.gameObject.layer };
                node.transform.SetParent(part.transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = scratch.Compact(part.sharedMesh, data, pos, count);
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = original.sharedMaterial;
                renderer.shadowCastingMode = original.shadowCastingMode;
                renderer.receiveShadows = original.receiveShadows;
                near.Add(original);
                far.Add(renderer);
                pos += count * 2;
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.16f, near.ToArray()), new LOD(0f, far.ToArray()) });
            group.RecalculateBounds();
        }

        // Validate the complete table before adding a single object to the original model.
        static bool Valid(byte[] data, int length, List<MeshFilter> parts, out int capacity)
        {
            capacity = 0;
            if (!BitConverter.IsLittleEndian || data == null || data.Length < 12 ||
                BitConverter.ToUInt32(data, 0) != 0x314C5A57 || BitConverter.ToInt32(data, 4) != length ||
                BitConverter.ToInt32(data, 8) != parts.Count) return false;
            int pos = 12;
            foreach (var part in parts)
            {
                if (pos > data.Length - 12 || !part || !part.sharedMesh) return false;
                var mesh = part.sharedMesh;
                int vertices = BitConverter.ToInt32(data, pos);
                int indices = BitConverter.ToInt32(data, pos + 4);
                int count = BitConverter.ToInt32(data, pos + 8);
                pos += 12;
                if (vertices != mesh.vertexCount || vertices > 65535 || indices != mesh.GetIndexCount(0) ||
                    count < 0 || count >= indices || count % 3 != 0 || count > (data.Length - pos) / 2) return false;
                if (count > 0) capacity = Math.Max(capacity, vertices);
                for (int i = 0; i < count; i++, pos += 2)
                    if ((data[pos] | data[pos + 1] << 8) >= vertices) return false;
            }
            return capacity > 0 && pos == data.Length;
        }

        sealed class Scratch
        {
            readonly int[] map;
            readonly List<Vector3> positions = new List<Vector3>(), normals = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Vector4> tangents = new List<Vector4>();
            readonly List<Vector3> p = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> u = new List<Vector2>();
            readonly List<Vector4> t = new List<Vector4>();
            readonly List<int> triangles = new List<int>();

            internal Scratch(int capacity) { map = new int[capacity]; }

            internal Mesh Compact(Mesh source, byte[] data, int pos, int count)
            {
                Array.Clear(map, 0, source.vertexCount);
                source.GetVertices(positions);
                source.GetNormals(normals);
                source.GetUVs(0, uv);
                source.GetTangents(tangents);
                p.Clear(); n.Clear(); u.Clear(); t.Clear(); triangles.Clear();
                for (int i = 0; i < count; i++, pos += 2)
                {
                    int index = data[pos] | data[pos + 1] << 8;
                    if (map[index] == 0)
                    {
                        p.Add(positions[index]);
                        n.Add(normals[index]);
                        if (uv.Count != 0) u.Add(uv[index]);
                        if (tangents.Count != 0) t.Add(tangents[index]);
                        map[index] = p.Count;
                    }
                    triangles.Add(map[index] - 1);
                }
                var mesh = new Mesh { name = "Distance" };
                mesh.SetVertices(p);
                mesh.SetNormals(n);
                if (u.Count != 0) mesh.SetUVs(0, u);
                if (t.Count != 0) mesh.SetTangents(t);
                mesh.SetTriangles(triangles, 0, false);
                mesh.bounds = source.bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
