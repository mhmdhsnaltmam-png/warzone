using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // Distant crowns sample the same triangles, clearings and atlas as the playable forest.
    // A single mesh per tile, with no raycasts, colliders or shadow draw.
    internal sealed class IslandCanopy
    {
        const int Samples = 18, Capacity = Samples*Samples*8;
        readonly List<Vector3> vertices = new List<Vector3>(Capacity);
        readonly List<Vector3> normals = new List<Vector3>(Capacity);
        readonly List<Vector2> uv = new List<Vector2>(Capacity);
        readonly List<Color32> colors = new List<Color32>(Capacity);
        readonly List<int> indices = new List<int>(Capacity*3/2);
        readonly List<Mesh> meshes = new List<Mesh>(64);
        readonly List<MeshRenderer> cells = new List<MeshRenderer>(64);
        readonly Material material;
        static readonly int Range = Shader.PropertyToID("_TreeRange");

        internal IslandCanopy()
        {
            var shader = Resources.Load<Shader>("Shaders/ForestFoliage");
            var atlas = Resources.Load<Texture2D>("Forest/forest_atlas");
            if (!shader || !shader.isSupported || !atlas) return;
            material = new Material(shader) { name = "Distant canopy" };
            material.SetTexture("_BaseMap",atlas);
            material.SetFloat("_Horizon",1);
        }

        internal void Build(Transform root, Vector3[] grid, int n, float size, Vector2Int key)
        {
            if (!material) return;
            var noise = new FoliageNoise(key.x*73856093 ^ key.y*19349663);
            vertices.Clear(); normals.Clear(); uv.Clear(); colors.Clear(); indices.Clear();
            Vector3 origin = root.position;
            for (int z = 0; z < Samples; z++)
                for (int x = 0; x < Samples; x++)
                {
                    float u = (x+.12f+.76f*noise.Next())/Samples;
                    float v = (z+.12f+.76f*noise.Next())/Samples;
                    float wx = origin.x+u*size, wz = origin.z+v*size;
                    if (wx*wx+wz*wz > 1880f*1880f || ForestField.Blocked(wx,wz)) continue;
                    float fx = u*n, fz = v*n;
                    int a = (int)fx+(int)fz*(n+1), b = a+n+1;
                    fx -= (int)fx; fz -= (int)fz;
                    Vector3 p = fx+fz <= 1 ?
                        grid[a]*(1-fx-fz)+grid[a+1]*fx+grid[b]*fz :
                        grid[b+1]*(fx+fz-1)+grid[b]*(1-fx)+grid[a+1]*(1-fz);
                    if (p.y < -.3f || p.y > 92) continue;
                    bool pine = ForestField.IsPine(wx,wz,p.y,noise.Next());
                    float h = pine ? 15 + noise.Next()*8 : 12 + noise.Next()*6;
                    var tint = pine ? new Color32(179,205,191,255) :
                        noise.Next() > .65f ? new Color32(250,193,122,255) : new Color32(212,229,180,255);
                    float angle = noise.Next()*Mathf.PI;
                    var side = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*h*(pine ? .39f : .51f);
                    Card(p,side,h,pine,tint);
                    Card(p,new Vector3(-side.z,0,side.x),h,pine,tint);
                }
            if (vertices.Count == 0) return;
            var mesh = new Mesh { name = "Canopy" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv);
            mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            mesh.UploadMeshData(true);
            var go = new GameObject("Distant groves");
            go.transform.SetParent(root,false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var view = go.AddComponent<MeshRenderer>();
            view.enabled = false;
            view.sharedMaterial = material;
            view.shadowCastingMode = ShadowCastingMode.Off;
            cells.Add(view);
            meshes.Add(mesh);
        }

        void Card(Vector3 p, Vector3 side, float height, bool pine, Color32 tint)
        {
            int i = vertices.Count;
            Vector3 top = p+Vector3.up*height;
            vertices.Add(p-side); vertices.Add(top-side); vertices.Add(top+side); vertices.Add(p+side);
            float x = pine ? .002f : .377f;
            uv.Add(new Vector2(x,.002f)); uv.Add(new Vector2(x,.498f));
            uv.Add(new Vector2(x+.371f,.498f)); uv.Add(new Vector2(x+.371f,.002f));
            for (int j=0; j<4; j++) { normals.Add(Vector3.up); colors.Add(tint); }
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }

        internal void Cull(Vector3 viewer)
        {
            if (!material) return;
            int tier = AdaptiveGraphics.ActiveQuality;
            float far = tier >= 3 ? 1390f : tier == 2 ? 1080f : 660f;
            float near = ForestField.Reach(tier) - 128f;
            material.SetVector(Range,new Vector4(viewer.x,viewer.z,near,far));
            for (int i=0; i<cells.Count; i++)
            {
                var view = cells[i];
                if (!view) continue;
                Vector3 offset = view.bounds.ClosestPoint(viewer)-viewer;
                bool visible = tier >= 1 && offset.x*offset.x+offset.z*offset.z < far*far;
                if (view.enabled != visible) view.enabled = visible;
            }
        }

        internal void Release()
        {
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }
}
