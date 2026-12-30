using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // One copy per building type. The GLB keeps all collision, interaction and interior ownership.
    internal sealed class IslandSkyline : MonoBehaviour
    {
        readonly Dictionary<string,Mesh> shapes = new Dictionary<string,Mesh>(29);
        Material surface;

        void Awake()
        {
            var data = Resources.Load<TextAsset>("Real/IslandSkyline");
            var shader = Resources.Load<Shader>("Shaders/IslandSkyline");
            if (!data || !shader || !shader.isSupported) return;
            using (var reader = new BinaryReader(new MemoryStream(data.bytes,false)))
            {
                if (reader.ReadUInt32() != 0x314c5a57) return; // WZL1
                int models = reader.ReadByte();
                for (int k = 0; k < models; k++)
                {
                    string key = reader.ReadString();
                    int count = reader.ReadUInt16()*3;
                    var vertices = new Vector3[count];
                    var colors = new Color32[count];
                    var indices = new int[count];
                    for (int i = 0; i < count;)
                    {
                        var tint = new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),255);
                        for (int j = 0; j < 3; j++,i++)
                        {
                            vertices[i] = new Vector3(reader.ReadInt16(),reader.ReadInt16(),reader.ReadInt16()) / 4096f;
                            colors[i] = tint;
                            indices[i] = i;
                        }
                    }
                    var mesh = new Mesh { name = key, vertices = vertices, colors32 = colors, triangles = indices };
                    mesh.RecalculateNormals();
                    mesh.UploadMeshData(true);
                    shapes.Add(key,mesh);
                }
            }
            surface = new Material(shader) { enableInstancing = SystemInfo.supportsInstancing };
        }

        internal MeshRenderer Attach(ProximityProp prop)
        {
            if (!surface || !shapes.TryGetValue(prop.res,out var shape)) return null;
            var go = new GameObject("Exterior");
            go.transform.SetParent(prop.transform,false);
            go.transform.localRotation = Quaternion.Euler(0,prop.yaw,0);
            if (ProximityProp.FloorDrop.TryGetValue(prop.res, out float drop))
                go.transform.localPosition = Vector3.down * drop;
            float width = prop.res == "Bld_Tower" ? prop.size : prop.size * 1.08f;
            go.transform.localScale = new Vector3(width,prop.size,width);
            go.AddComponent<MeshFilter>().sharedMesh = shape;
            var view = go.AddComponent<MeshRenderer>();
            view.sharedMaterial = surface;
            view.shadowCastingMode = ShadowCastingMode.Off;
            return view;
        }

        void OnDestroy()
        {
            foreach (var shape in shapes.Values) if (shape) Destroy(shape);
            if (surface) Destroy(surface);
        }
    }
}
