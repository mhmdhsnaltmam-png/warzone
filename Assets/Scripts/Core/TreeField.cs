using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// غابات إجرائية خفيفة حول اللاعب: أشجار صنوبر ونفضية مدمجة في Mesh واحد لكل خلية (3 خامات فقط).
    /// تتجنب الطرق والمباني والمنطقة التدريبية، وتُحمَّل/تُفرَّغ مع حركة اللاعب.
    public sealed class TreeField : MonoBehaviour
    {
        const float CellSize = 160f, LoadRadius = 480f, UnloadRadius = 720f, Spacing = 22f;

        sealed class TreeBuilder
        {
            public readonly List<Vector3> v = new List<Vector3>(4096);
            public readonly List<int> trunk = new List<int>(2048);
            public readonly List<int> leafA = new List<int>(2048);
            public readonly List<int> leafB = new List<int>(2048);

            public void Cyl(Vector3 b, float r0, float r1, float h, int seg, List<int> t)
            {
                int bi = v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f; float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    v.Add(new Vector3(b.x + c * r0, b.y, b.z + s * r0));
                    v.Add(new Vector3(b.x + c * r1, b.y + h, b.z + s * r1));
                }
                for (int i = 0; i < seg; i++)
                {
                    int Li = bi + i * 2, Ui = Li + 1, Lj = bi + (i + 1) * 2, Uj = Lj + 1;
                    t.Add(Li); t.Add(Ui); t.Add(Lj);
                    t.Add(Lj); t.Add(Ui); t.Add(Uj);
                }
            }

            public void Cone(Vector3 b, float r, float h, int seg, List<int> t)
            {
                int ringI = v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    v.Add(new Vector3(b.x + Mathf.Cos(a) * r, b.y, b.z + Mathf.Sin(a) * r));
                }
                int apexI = v.Count;
                for (int i = 0; i < seg; i++) v.Add(new Vector3(b.x, b.y + h, b.z));
                for (int i = 0; i < seg; i++) { t.Add(apexI + i); t.Add(ringI + i + 1); t.Add(ringI + i); }
                int capC = v.Count;
                v.Add(b);
                int cap = v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    v.Add(new Vector3(b.x + Mathf.Cos(a) * r, b.y, b.z + Mathf.Sin(a) * r));
                }
                for (int i = 0; i < seg; i++) { t.Add(capC); t.Add(cap + i); t.Add(cap + i + 1); }
            }

            public void Blob(Vector3 c, Vector3 rad, int rings, int seg, List<int> t)
            {
                int bi = v.Count;
                for (int y = 0; y <= rings; y++)
                {
                    float lat = Mathf.Lerp(-90f, 90f, y / (float)rings) * Mathf.Deg2Rad;
                    for (int x = 0; x <= seg; x++)
                    {
                        float a = x / (float)seg * Mathf.PI * 2f;
                        v.Add(new Vector3(c.x + Mathf.Cos(lat) * Mathf.Cos(a) * rad.x, c.y + Mathf.Sin(lat) * rad.y, c.z + Mathf.Cos(lat) * Mathf.Sin(a) * rad.z));
                    }
                }
                for (int y = 0; y < rings; y++)
                    for (int x = 0; x < seg; x++)
                    {
                        int a = bi + y * (seg + 1) + x, b = a + seg + 1;
                        t.Add(a); t.Add(b); t.Add(a + 1);
                        t.Add(a + 1); t.Add(b); t.Add(b + 1);
                    }
            }
        }

        readonly Dictionary<Vector2Int, GameObject> cells = new Dictionary<Vector2Int, GameObject>();
        readonly List<Vector2Int> removeBuf = new List<Vector2Int>();
        readonly Collider[] hits = new Collider[24];
        Transform player;
        Material trunkMat, leafA, leafB;
        float nextRefresh;

        // دوائر استبعاد: x, z, نصف القطر (المبنى/الساحة/الطائرة)
        static readonly Vector3[] Circles =
        {
            new Vector3(90f, 112f, 34f), new Vector3(62f, 68f, 22f), new Vector3(118f, 68f, 22f),
            new Vector3(-90f, -112f, 34f), new Vector3(-62f, -68f, 22f), new Vector3(-118f, -68f, 22f),
            new Vector3(188f, 0f, 24f), new Vector3(-188f, 0f, 24f), new Vector3(0f, 190f, 24f),
            new Vector3(0f, -190f, 62f), new Vector3(-190f, -190f, 14f),
            new Vector3(-120f, 120f, 32f), new Vector3(120f, -120f, 28f),
            new Vector3(0f, -50f, 16f)
        };

        static Vector4[] roads;

        static void BuildRoads()
        {
            if (roads != null) return;
            var l = new List<Vector4>();
            foreach (float rc in GameBootstrap.RoadCoords)
            {
                l.Add(new Vector4(rc, -225f, rc, 225f));
                l.Add(new Vector4(-225f, rc, 225f, rc));
            }
            Vector2[] ends = { new Vector2(-1250, 900), new Vector2(1450, -1050), new Vector2(-1450, -1150), new Vector2(1050, 1050), new Vector2(-950, -250) };
            foreach (var e in ends)
            {
                l.Add(new Vector4(0f, 0f, e.x, 0f));
                l.Add(new Vector4(e.x, 0f, e.x, e.y));
            }
            Vector2[] ring = { new Vector2(-1500, -1500), new Vector2(0, -1750), new Vector2(1500, -1500), new Vector2(1750, 0),
                               new Vector2(1500, 1500), new Vector2(0, 1750), new Vector2(-1500, 1500), new Vector2(-1750, 0) };
            for (int i = 0; i < ring.Length; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Length];
                l.Add(new Vector4(a.x, a.y, b.x, b.y));
            }
            roads = l.ToArray();
        }

        static float DistSeg(float px, float pz, Vector4 s)
        {
            float dx = s.z - s.x, dz = s.w - s.y;
            float len2 = dx * dx + dz * dz;
            float t = len2 < .0001f ? 0f : Mathf.Clamp01(((px - s.x) * dx + (pz - s.y) * dz) / len2);
            float cx = s.x + dx * t - px, cz = s.y + dz * t - pz;
            return Mathf.Sqrt(cx * cx + cz * cz);
        }

        bool Blocked(float x, float z)
        {
            // ساحة البداية والأهداف التدريبية
            if (x > -48f && x < 48f && z > -45f && z < 165f) return true;
            for (int i = 0; i < Circles.Length; i++)
            {
                float dx = x - Circles[i].x, dz = z - Circles[i].y;
                if (dx * dx + dz * dz < Circles[i].z * Circles[i].z) return true;
            }
            for (int i = 0; i < roads.Length; i++)
                if (DistSeg(x, z, roads[i]) < 10f) return true;
            return false;
        }

        void Start()
        {
            BuildRoads();
            trunkMat = Gfx.Mat(new Color(.27f, .18f, .10f), .03f);
            leafA = Gfx.Mat(new Color(.12f, .32f, .12f), .04f);
            leafB = Gfx.Mat(new Color(.20f, .42f, .15f), .04f);
        }

        void Update()
        {
            if (roads == null || leafA == null) return;
            if (player == null)
            {
                var f = GameObject.Find("Player");
                if (f == null) return;
                player = f.transform;
            }
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .25f;

            Vector3 p = player.position;
            var p2 = new Vector2(p.x, p.z);

            removeBuf.Clear();
            foreach (var kv in cells)
            {
                var c = new Vector2((kv.Key.x + .5f) * CellSize, (kv.Key.y + .5f) * CellSize);
                if (Vector2.Distance(c, p2) > UnloadRadius) removeBuf.Add(kv.Key);
            }
            for (int i = 0; i < removeBuf.Count; i++)
            {
                var go = cells[removeBuf[i]];
                if (go != null)
                {
                    var mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                    Destroy(go);
                }
                cells.Remove(removeBuf[i]);
            }

            int pcx = Mathf.FloorToInt(p.x / CellSize), pcz = Mathf.FloorToInt(p.z / CellSize);
            int r = Mathf.CeilToInt(LoadRadius / CellSize);
            Vector2Int best = default(Vector2Int); float bestD = float.MaxValue; bool found = false;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var key = new Vector2Int(pcx + dx, pcz + dz);
                    if (cells.ContainsKey(key)) continue;
                    var c = new Vector2((key.x + .5f) * CellSize, (key.y + .5f) * CellSize);
                    float d = Vector2.Distance(c, p2);
                    if (d <= LoadRadius && d < bestD) { bestD = d; best = key; found = true; }
                }
            if (found) cells[best] = BuildCell(best.x, best.y);
        }

        GameObject BuildCell(int cx, int cz)
        {
            var rnd = new System.Random(cx * 73856093 ^ cz * 19349663 ^ 4099);
            float ox = cx * CellSize, oz = cz * CellSize;
            var b = new TreeBuilder();
            int n = Mathf.CeilToInt(CellSize / Spacing);
            int count = 0;
            for (int gz = 0; gz < n; gz++)
                for (int gx = 0; gx < n; gx++)
                {
                    float x = ox + (gx + .15f + (float)rnd.NextDouble() * .7f) * Spacing;
                    float z = oz + (gz + .15f + (float)rnd.NextDouble() * .7f) * Spacing;
                    float forest = Mathf.PerlinNoise(x * .0065f + 31.7f, z * .0065f + 17.3f);
                    float chance = forest > .5f ? Mathf.Lerp(.35f, .95f, (forest - .5f) * 3.5f) : .06f;
                    double roll = rnd.NextDouble();
                    double kind = rnd.NextDouble();
                    double sizeRoll = rnd.NextDouble();
                    double leafRoll = rnd.NextDouble();
                    if (roll > chance) continue;
                    if (Blocked(x, z)) continue;
                    float y = IslandTerrainStreamer.SampleHeight(x, z);
                    if (y < 1.4f || y > 40f) continue;
                    var pos = new Vector3(x, y - .15f, z);
                    int hc = Physics.OverlapSphereNonAlloc(new Vector3(x, y + 1.5f, z), 3f, hits, ~0, QueryTriggerInteraction.Ignore);
                    bool bad = false;
                    for (int i = 0; i < hc; i++)
                        if (hits[i] != null && !hits[i].name.StartsWith("IslandCell")) { bad = true; break; }
                    if (bad) continue;

                    float h = 5.5f + (float)sizeRoll * 5f;
                    var leaf = leafRoll < .5 ? b.leafA : b.leafB;
                    if (kind < .55)
                    {
                        b.Cyl(pos, h * .045f, h * .03f, h * .35f, 6, b.trunk);
                        b.Cone(pos + Vector3.up * h * .18f, h * .30f, h * .38f, 7, leaf);
                        b.Cone(pos + Vector3.up * h * .38f, h * .24f, h * .34f, 7, leaf);
                        b.Cone(pos + Vector3.up * h * .58f, h * .17f, h * .34f, 7, leaf);
                    }
                    else
                    {
                        b.Cyl(pos, h * .05f, h * .035f, h * .55f, 6, b.trunk);
                        b.Blob(pos + Vector3.up * h * .68f, new Vector3(h * .32f, h * .27f, h * .32f), 4, 7, leaf);
                    }
                    count++;
                }
            if (count == 0) return null;

            var mesh = new Mesh { name = "Trees_" + cx + "_" + cz };
            if (b.v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(b.v);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(b.trunk, 0, false);
            mesh.SetTriangles(b.leafA, 1, false);
            mesh.SetTriangles(b.leafB, 2, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject("Trees_" + cx + "_" + cz);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { trunkMat, leafA, leafB };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }
    }
}
