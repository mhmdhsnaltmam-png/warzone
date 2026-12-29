using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// The river that crosses the island: path, terrain carving, water surface and road bridges.
    public static class River
    {
        internal const float Ocean = -3.2f;
        public const float Level = -.55f;       // water surface inland
        public const float ValleyOuter = 110f;  // terrain is eased down to level ground inside this distance

        static readonly Vector2[] Path =
        {
            new Vector2(1100, 1900), new Vector2(900, 1500), new Vector2(650, 1100), new Vector2(340, 640),
            new Vector2(230, 330), new Vector2(170, 175), new Vector2(170, 95), new Vector2(125, 30),
            new Vector2(80, 0), new Vector2(70, -40), new Vector2(75, -90), new Vector2(65, -150),
            new Vector2(95, -230), new Vector2(200, -600), new Vector2(150, -1000), new Vector2(250, -1500),
            new Vector2(300, -2000)
        };

        public static float Distance(float x, float z)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < Path.Length; i++)
            {
                Vector2 a = Path[i], b = Path[i + 1];
                float dx = b.x - a.x, dz = b.y - a.y;
                float t = Mathf.Clamp01(((x - a.x) * dx + (z - a.y) * dz) / (dx * dx + dz * dz));
                float px = a.x + dx * t - x, pz = a.y + dz * t - z;
                float d = px * px + pz * pz;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// Lowers the natural height into a flat valley with a 1.7 m deep channel.
        public static float Carve(float height, float x, float z)
        {
            float d = Distance(x, z);
            if (d >= ValleyOuter) return height;
            height = Mathf.Lerp(height, 0f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, ValleyOuter, d)));
            if (d < 13f) height = Mathf.Min(height, Mathf.Lerp(-1.7f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 13f, d))));
            return height;
        }

        /// Points along the river, one every few metres (used to place bank rocks).
        public static IEnumerable<Vector2> Walk(float step, System.Action<Vector2> side = null)
        {
            for (int i = 0; i + 1 < Path.Length; i++)
            {
                Vector2 a = Path[i], b = Path[i + 1];
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
                var dir = (b - a).normalized;
                for (int k = 0; k < n; k++)
                {
                    if (side != null) side(new Vector2(-dir.y, dir.x));
                    yield return Vector2.Lerp(a, b, k / (float)n);
                }
            }
        }

        static float ChannelSurface(float radius)
        {
            float land = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.91f,1.045f,radius));
            return Mathf.Lerp(-14f,Level,land);
        }

        // Shared by both local contact cues and their remote replay. Never moves a boat or actor.
        internal static float SurfaceAt(Vector3 p)
        {
            if (Distance(p.x,p.z) >= 12f) return Ocean;
            float radius = Mathf.Sqrt(p.x*p.x+p.z*p.z)/2000f;
            return Mathf.Max(Ocean,ChannelSurface(radius));
        }

        public static void BuildWater(Transform parent)
        {
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            Vector2 normal = Vector2.right, prevNormal = Vector2.zero;
            float length = 0f; Vector2 last = Path[0];
            foreach (var p in Walk(8f, n => normal = n))
            {
                length += Vector2.Distance(last, p); last = p;
                float radius = p.magnitude / 2000f;
                if (radius > .971f) continue;
                var n = prevNormal == Vector2.zero ? normal : (normal + prevNormal).normalized;
                prevNormal = normal;
                // Follow the bed down the coastal shelf and cross below the ocean at both mouths.
                float y = ChannelSurface(radius);
                int i = verts.Count;
                verts.Add(new Vector3(p.x - n.x * 12f, y, p.y - n.y * 12f));
                verts.Add(new Vector3(p.x + n.x * 12f, y, p.y + n.y * 12f));
                uvs.Add(new Vector2(0f, length / 12f)); uvs.Add(new Vector2(2f, length / 12f));
                if (i >= 2)
                {
                    tris.Add(i-2); tris.Add(i-1); tris.Add(i);
                    tris.Add(i-1); tris.Add(i+1); tris.Add(i);
                }
            }
            var mesh = new Mesh { name = "River" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();

            var mat = Gfx.NewMat(new Color(.09f, .27f, .30f), .85f);
            if (!mat) { Object.Destroy(mesh); return; }
            var ripples = new Texture2D(128, 128, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color[128 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float w = Mathf.Sin((x * 3 + y * 2) * Mathf.PI / 64f) + Mathf.Sin((y * 5 - x) * Mathf.PI / 64f);
                    float v = .82f + .09f * w;
                    px[y * 128 + x] = new Color(v, v, v);
                }
            ripples.SetPixels(px); ripples.Apply(true,true);
            mat.mainTexture = ripples;

            var go = new GameObject("River_Water");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var flow = go.AddComponent<RiverFlow>();
            flow.Bind(mat, mr, mesh, ripples);
            go.AddComponent<WaterSurface>().Bind(mr,mat,new Color(.09f,.27f,.30f),true);
        }

        /// A solid deck wherever a road segment (ax, az, bx, bz) crosses the river.
        public static void BuildBridges(Transform parent, IEnumerable<Vector4> roads)
        {
            var deck = WorldSurface.Load("Concrete_Floor_Worn_001");
            if (!deck) deck = Gfx.Mat(new Color(.30f, .29f, .27f), .08f);
            var rail = WorldSurface.Load("Green_Metal_Rust");
            if (!rail) rail = Gfx.Mat(new Color(.22f, .17f, .11f), .05f);
            foreach (var s in roads)
            {
                Vector2 a = new Vector2(s.x, s.y), r = new Vector2(s.z - s.x, s.w - s.y);
                for (int i = 0; i + 1 < Path.Length; i++)
                {
                    Vector2 q = Path[i], e = Path[i + 1] - Path[i];
                    float cross = r.x * e.y - r.y * e.x;
                    if (Mathf.Abs(cross) < .001f) continue;
                    float t = ((q.x - a.x) * e.y - (q.y - a.y) * e.x) / cross;
                    float u = ((q.x - a.x) * r.y - (q.y - a.y) * r.x) / cross;
                    if (t < 0f || t > 1f || u < 0f || u >= 1f) continue;
                    Vector2 at = a + r * t;
                    var dir = new Vector3(r.x, 0f, r.y).normalized;
                    // longer when the road meets the river at an angle
                    float sin = Mathf.Max(.35f, Mathf.Abs(cross) / (r.magnitude * e.magnitude));
                    float len = 30f / sin;
                    var rot = Quaternion.LookRotation(dir);
                    var pos = new Vector3(at.x, 0f, at.y);
                    var bridge = Box(parent, "Bridge", pos + Vector3.down * .12f, rot, new Vector3(13f, .34f, len), deck);
                    var side = rot * Vector3.right * 6.3f;
                    // Visible fascia, brackets and posts share a single draw, separate from the solid deck.
                    var detail = new GameObject("Bridge steelwork");
                    detail.transform.SetParent(parent,false);
                    detail.transform.SetPositionAndRotation(pos,rot);
                    detail.AddComponent<BridgeSteelwork>().Build(bridge.GetComponent<MeshFilter>().sharedMesh,rail,len);
                    Box(parent, "Rail", pos + side + Vector3.up * .55f, rot, new Vector3(.35f, 1f, len - 4f), rail);
                    Box(parent, "Rail", pos - side + Vector3.up * .55f, rot, new Vector3(.35f, 1f, len - 4f), rail);
                }
            }
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }

    public sealed class RiverFlow : MonoBehaviour
    {
        Material material;
        MeshRenderer surface;
        Mesh grid;
        Texture2D ripples;

        internal void Bind(Material fallback, MeshRenderer target, Mesh mesh, Texture2D texture)
        {
            material = fallback;
            surface = target;
            grid = mesh;
            ripples = texture;
        }

        void Update()
        {
            if (material && surface && surface.sharedMaterial == material) material.mainTextureOffset = new Vector2(Mathf.Sin(Time.time * .3f) * .05f, -(Time.time * .12f % 1f));
        }
        void OnDestroy()
        {
            if (material) Gfx.ReleasePrivate(material);
            if (grid) Destroy(grid);
            if (ripples) Destroy(ripples);
        }
    }
}
