using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // Each index refers to the same survey vertex used by the resident collider.
    // All four 81-sample edges are retained even on a mostly flat tile.
    internal sealed class HeadlandHorizon
    {
        readonly MeshRenderer[] tiles = new MeshRenderer[64];
        readonly Mesh[] meshes = new Mesh[64];

        internal HeadlandHorizon(Transform parent, Material ground, Material fallback)
        {
            var asset = Resources.Load<TextAsset>("Headlands/Horizon");
            if (!asset) throw new InvalidDataException("Missing Headlands/Horizon");
            using (var reader = new BinaryReader(new MemoryStream(asset.bytes, false)))
            {
                for (int tile = 0; tile < 64; tile++)
                {
                    int count = reader.ReadInt32(), length = reader.ReadInt32();
                    if (count < 320 || count > 6561 || length != (2 * count - 322) * 3)
                        throw new InvalidDataException("Invalid distant tile " + tile);
                    var origin = new Vector3((tile%8)*500-2000, 0, (tile/8)*500-2000);
                    var v = new Vector3[count];
                    var uv = new Vector2[count];
                    var faces = new ushort[length];
                    for (int i = 0; i < count; i++)
                    {
                        int index = reader.ReadUInt16();
                        float x = (index%81)*6.25f, z = (index/81)*6.25f;
                        float wx = x+origin.x, wz = z+origin.z;
                        v[i] = new Vector3(x,HeadlandSurvey.Height(wx,wz),z);
                        uv[i] = ground ? IslandTerrainStreamer.SurfaceUv(wx,wz) : new Vector2(x/500f,z/500f);
                    }
                    for (int i = 0; i < length; i++) faces[i] = reader.ReadUInt16();
                    var mesh = new Mesh { name = "Distant relief " + tile, vertices = v, uv = uv };
                    mesh.SetIndices(faces,MeshTopology.Triangles,0);
                    mesh.RecalculateNormals();
                    IslandTerrainStreamer.MatchEdges(mesh,v,origin);
                    mesh.UploadMeshData(true);
                    meshes[tile] = mesh;
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(parent,false);
                    go.transform.position = origin;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var view = go.AddComponent<MeshRenderer>();
                    view.sharedMaterial = ground ? ground : fallback;
                    view.shadowCastingMode = ShadowCastingMode.Off;
                    tiles[tile] = view;
                }
                if (reader.BaseStream.Position != reader.BaseStream.Length)
                    throw new InvalidDataException("Unexpected data in distant terrain");
            }
            Resources.UnloadAsset(asset);
        }

        internal void Show(Vector2Int key, bool value) => tiles[key.y*8+key.x].enabled = value;

        internal void Release()
        {
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
        }
    }
}
