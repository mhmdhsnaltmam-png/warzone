using System.IO;
using UnityEngine;

namespace WarZone
{
    /// Loads the small packed meshes in Resources/Forest (vertices, uvs, 16-bit indices).
    public static class ModelLoader
    {
        public static Mesh Load(string name)
        {
            var asset = Resources.Load<TextAsset>("Forest/" + name);
            if (asset == null) { Debug.LogError("[Model] missing " + name); return null; }
            using (var r = new BinaryReader(new MemoryStream(asset.bytes)))
            {
                int nv = r.ReadInt32(), ni = r.ReadInt32();
                var v = new Vector3[nv]; var uv = new Vector2[nv]; var c = new Color32[nv]; var t = new int[ni];
                for (int i = 0; i < nv; i++) { v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); c[i] = new Color32(255, 255, 255, 255); }
                for (int i = 0; i < nv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                for (int i = 0; i < ni; i++) t[i] = r.ReadUInt16();
                var mesh = new Mesh { name = name, vertices = v, uv = uv, colors32 = c, triangles = t };
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
