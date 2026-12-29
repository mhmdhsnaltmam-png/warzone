using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Dense forest over the whole island, streamed around the player in cells.
    /// Each cell is one combined mesh (one draw call): full trees nearby, crossed-card impostors far away.
    /// Small square clearings ("plots") are left on a regular grid for buildings that come later.
    public sealed class ForestField : MonoBehaviour
    {
        // ===== Forest layout (tune here) =====
        const float Spacing = 5.8f;            // metres between trees (smaller = denser)
        public const float PlotSpacing = 80f;  // one building plot every 80 m
        public const float PlotSize = 28f;     // side of each clear square plot
        const float CellSize = 64f;
        const float ColliderRange = 48f;       // trunks are solid only close to the player
        const float RoadClear = 11f;

        /// Centre (x, z) of building plot (ix, iz). Place future buildings here.
        public static Vector2 PlotCenter(int ix, int iz)
        {
            return new Vector2((ix + .5f) * PlotSpacing, (iz + .5f) * PlotSpacing);
        }

        public static bool InPlot(float x, float z, float margin)
        {
            var c = PlotCenter(Mathf.FloorToInt(x / PlotSpacing), Mathf.FloorToInt(z / PlotSpacing));
            float half = PlotSize * .5f + margin;
            return Mathf.Abs(x - c.x) < half && Mathf.Abs(z - c.y) < half;
        }

        struct Tree { public Vector3 pos; public float height, yaw; public bool pine; public Color32 tint; public int seed; }

        sealed class Cell { public GameObject go, col; public Mesh mesh; public MeshRenderer renderer; public int lod; }

        // Atlas rectangles (see Tools/art/gen_forest_atlas.py)
        static readonly Rect LeafUv = new Rect(.002f, .502f, .496f, .496f);
        static readonly Rect BranchUv = new Rect(.502f, .502f, .496f, .496f);
        static readonly Rect PineUv = new Rect(.002f, .002f, .371f, .496f);
        static readonly Rect BroadUv = new Rect(.377f, .002f, .371f, .496f);
        static readonly Rect BarkUv = new Rect(.755f, .004f, .241f, .492f);

        readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
        readonly Dictionary<Vector2Int, int> wanted = new Dictionary<Vector2Int, int>();
        readonly List<Vector2Int> pending = new List<Vector2Int>();
        readonly List<Vector2Int> stale = new List<Vector2Int>();
        readonly List<Tree> trees = new List<Tree>(128);
        readonly List<Vector3> verts = new List<Vector3>(20000), normals = new List<Vector3>(20000);
        readonly List<Vector2> uvs = new List<Vector2>(20000);
        readonly List<Color32> colors = new List<Color32>(20000);
        readonly List<int> tris = new List<int>(30000);
        static Vector4[] roads;

        Transform player;
        internal void BindPlayer(PlayerController owner)
        {
            player = owner ? owner.transform : null;
            pc = owner;
        }

        PlayerController pc;
        Material material;
        float nextPlan;
        PowerField powerField;
        internal void Fell(PowerField.CastState cast)
        {
            if(!cast.effect || !material) return;
            int count=0;
            foreach(var pair in cells)
            {
                Vector2 center=Center(pair.Key);
                if(!cast.Covers(new Vector3(center.x,0,center.y),CellSize*.72f)) continue;
                Scatter(pair.Key);
                for(int i=0;i<trees.Count;i++)
                {
                    Tree tree=trees[i];
                    if(!cast.Covers(tree.pos)) continue;
                    Vector3 origin=tree.pos;
                    tree.pos=Vector3.zero;
                    verts.Clear(); normals.Clear(); uvs.Clear(); colors.Clear(); tris.Clear();
                    if(tree.pine) Pine(tree); else Broadleaf(tree);
                    var mesh=new Mesh();
                    mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetUVs(0,uvs);
                    mesh.SetColors(colors); mesh.SetTriangles(tris,0); mesh.UploadMeshData(true);
                    cast.effect.AddTree(origin,mesh,material);
                    if(++count>=5) return;
                }
            }
        }

        internal void RefreshPower(PowerField field, PowerField.CastState cast)
        {
            powerField=field;
            foreach(var pair in cells)
            {
                var p=Center(pair.Key);
                if(cast.Covers(new Vector3(p.x,0,p.y),CellSize*.72f)) pair.Value.lod=-1;
            }
            nextPlan=0;
        }

        void Start()
        {
            var shader = Resources.Load<Shader>("Shaders/ForestFoliage");
            var atlas = Resources.Load<Texture2D>("Forest/forest_atlas");
            if (shader == null || !shader.isSupported || atlas == null)
            {
                Debug.LogError("[Forest] missing shader or atlas; forest disabled.");
                enabled = false;
                return;
            }
            material = new Material(shader) { name = "ForestFoliage" };
            material.SetTexture("_BaseMap", atlas);
            BuildRoads();

            // Build the surroundings of the spawn point at once so the player starts inside the forest.
            Plan(new Vector3(0f, 0f, -10f));
            for (int i = pending.Count - 1; i >= 0; i--)
                if (wanted[pending[i]] == 0) { Build(pending[i]); pending.RemoveAt(i); }
        }

        void Update()
        {
            if (!player) return;

            Vector3 p = player.position;
            if (Time.unscaledTime >= nextPlan) { nextPlan = Time.unscaledTime + .3f; Plan(p); }

            // Spread building over frames to avoid hitches.
            float start = Time.realtimeSinceStartup;
            while (pending.Count > 0 && Time.realtimeSinceStartup - start < .004f)
            {
                var key = pending[pending.Count - 1];
                pending.RemoveAt(pending.Count - 1);
                if (wanted.ContainsKey(key)) Build(key);
            }

            UpdateColliders(p);
        }

        int lastTier = -1;
        Vector2 planCenter;
        System.Comparison<Vector2Int> compareCells;
        int FartherFirst(Vector2Int a,Vector2Int b)
        {
            return (Center(b)-planCenter).sqrMagnitude.CompareTo((Center(a)-planCenter).sqrMagnitude);
        }

        void Plan(Vector3 p)
        {
            int q = AdaptiveGraphics.ActiveQuality;
            float near = q >= 3 ? 110f : q == 2 ? 85f : 60f;
            float far = q >= 3 ? 430f : q == 2 ? 340f : 260f;

            if (lastTier != q)
            {
                lastTier = q;
                foreach (var cell in cells.Values)
                    if (cell.renderer && cell.lod == 0)
                        cell.renderer.shadowCastingMode = q >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            wanted.Clear();
            pending.Clear();
            int cx = Mathf.FloorToInt(p.x / CellSize), cz = Mathf.FloorToInt(p.z / CellSize);
            int r = Mathf.CeilToInt(far / CellSize);
            var p2 = new Vector2(p.x, p.z);
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var key = new Vector2Int(cx + dx, cz + dz);
                    float d = Vector2.Distance(Center(key), p2);
                    if (d > far) continue;
                    Cell have;
                    bool exists = cells.TryGetValue(key, out have);
                    // hysteresis: a near cell stays detailed a bit longer
                    int lod = d < (exists && have.lod == 0 ? near + 20f : near) ? 0 : 1;
                    wanted[key] = lod;
                    if (!exists || have.lod != lod) pending.Add(key);
                }
            // nearest cells are taken from the end of the list first
            planCenter = p2;
            if (compareCells == null) compareCells = FartherFirst;
            pending.Sort(compareCells);

            stale.Clear();
            foreach (var kv in cells) if (!wanted.ContainsKey(kv.Key)) stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++) Remove(stale[i]);
        }

        static Vector2 Center(Vector2Int k) { return new Vector2((k.x + .5f) * CellSize, (k.y + .5f) * CellSize); }

        void Remove(Vector2Int key)
        {
            var c = cells[key];
            if (c.mesh != null) Destroy(c.mesh);
            if (c.go != null) Destroy(c.go);
            cells.Remove(key);
        }

        // ---------- Which trees stand where ----------
        public static Vector4[] Roads { get { BuildRoads(); return roads; } }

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
            l.Add(new Vector4(-1450,0,1450,0));
            foreach (var e in ends)
            {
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

        static bool Circle(float x, float z, float cx, float cz, float r)
        {
            return (x - cx) * (x - cx) + (z - cz) * (z - cz) < r * r;
        }

        /// Roads and buildings: nothing grows here.
        public static bool HardSurface(float x, float z)
        {
            BuildRoads();
            foreach (var b in GameBootstrap.Layout)
                if (Circle(x, z, b.x, b.z, b.size * .5f)) return true;
            return NearRoad(x, z, 8f);
        }

        /// True where trees and rocks must not stand.
        public static bool Blocked(float x, float z)
        {
            BuildRoads();
            if (InPlot(x, z, 1.5f) || River.Distance(x, z) < 16f) return true;
            if (x > -30f && x < 30f && z > -30f && z < 40f) return true;      // start yard and props
            if (Mathf.Abs(x) < 24f && z > -300f && z <= -30f) return true;    // jet runway
            foreach (var b in GameBootstrap.Layout)
                if (Circle(x, z, b.x, b.z, b.size * .6f + 6f)) return true;
            if (Circle(x, z, -120f, 120f, 36f)) return true;                   // race track
            // parked district vehicles
            if (Circle(x, z, -1250f, 955f, 45f) || Circle(x, z, 1450f, -995f, 45f) || Circle(x, z, -1450f, -1095f, 45f) ||
                Circle(x, z, 1050f, 1105f, 45f) || Circle(x, z, -950f, -195f, 45f)) return true;
            return NearRoad(x, z, RoadClear);
        }

        static bool NearRoad(float x, float z, float clear)
        {
            for (int i = 0; i < roads.Length; i++)
            {
                Vector4 s = roads[i];
                float dx = s.z - s.x, dz = s.w - s.y;
                float len2 = dx * dx + dz * dz;
                float t = len2 < .0001f ? 0f : Mathf.Clamp01(((x - s.x) * dx + (z - s.y) * dz) / len2);
                float px = s.x + dx * t - x, pz = s.y + dz * t - z;
                if (px * px + pz * pz < clear * clear) return true;
            }
            return false;
        }

        void Scatter(Vector2Int key)
        {
            trees.Clear();
            var rnd = new System.Random(key.x * 73856093 ^ key.y * 19349663 ^ 4099);
            int n = Mathf.RoundToInt(CellSize / Spacing);
            float step = CellSize / n;
            for (int gz = 0; gz < n; gz++)
                for (int gx = 0; gx < n; gx++)
                {
                    float x = key.x * CellSize + (gx + .15f + (float)rnd.NextDouble() * .7f) * step;
                    float z = key.y * CellSize + (gz + .15f + (float)rnd.NextDouble() * .7f) * step;
                    float size = (float)rnd.NextDouble(), kind = (float)rnd.NextDouble();
                    float yaw = (float)rnd.NextDouble() * 360f, shadeK = (float)rnd.NextDouble();
                    int seed = rnd.Next();
                    if (x * x + z * z > 1880f * 1880f || Blocked(x, z)) continue;
                    if(powerField && powerField.Cleared(x,z)) continue;
                    float y = IslandTerrainStreamer.MeshHeight(x, z);
                    if (y < -.3f || y > 92f) continue;
                    // pines and broadleaf trees grow in patches
                    bool pine = Mathf.PerlinNoise(x * .011f + 31.7f, z * .011f + 17.3f) + (kind - .5f) * .25f > .48f || y > 30f;
                    byte v = (byte)(205 + shadeK * 50f);
                    trees.Add(new Tree
                    {
                        pos = new Vector3(x, y - .1f, z),
                        height = pine ? 15f + size * 8f : 12f + size * 6f,
                        yaw = yaw, pine = pine, seed = seed,
                        tint = new Color32((byte)(v - (seed & 15)), v, (byte)(v - ((seed >> 4) & 23)), 255)
                    });
                }
        }

        // ---------- Mesh building ----------
        void Build(Vector2Int key)
        {
            int lod = wanted[key];
            if (cells.ContainsKey(key)) Remove(key);
            Scatter(key);
            var cell = new Cell { lod = lod };
            cells[key] = cell;
            if (trees.Count == 0) return;

            verts.Clear(); normals.Clear(); uvs.Clear(); colors.Clear(); tris.Clear();
            var origin = new Vector3(key.x * CellSize, 0f, key.y * CellSize);
            for (int i = 0; i < trees.Count; i++)
            {
                var t = trees[i];
                t.pos -= origin;
                if (lod == 1) Impostor(t);
                else if (t.pine) Pine(t);
                else Broadleaf(t);
            }

            var mesh = new Mesh { name = "Forest_" + key.x + "_" + key.y };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject(mesh.name);
            go.transform.SetParent(transform, false);
            go.transform.position = origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            cell.renderer = mr;
            mr.shadowCastingMode = lod == 0 && lastTier >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            cell.go = go;
            cell.mesh = mesh;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Rect uv, Color32 col)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            normals.Add(n); normals.Add(n); normals.Add(n); normals.Add(n);
            uvs.Add(new Vector2(uv.xMin, uv.yMin)); uvs.Add(new Vector2(uv.xMin, uv.yMax));
            uvs.Add(new Vector2(uv.xMax, uv.yMax)); uvs.Add(new Vector2(uv.xMax, uv.yMin));
            colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        void Trunk(Vector3 b, float r, float h, int seed)
        {
            const int seg = 6;
            int first = verts.Count;
            // Rotate the bark seam and shade the trunk base without changing the collider.
            float twist = (seed & 255) * (Mathf.PI / 128f);
            int warmth = (seed >> 9) & 15;
            int shade = (seed >> 14) & 31;
            var col = new Color32((byte)(239-shade), (byte)(237-shade-warmth), (byte)(232-shade-warmth), 255);
            var baseColor = new Color32((byte)(col.r * .78f), (byte)(col.g * .82f), (byte)(col.b * .76f), 255);
            for (int i = 0; i <= seg; i++)
            {
                float a = twist + i / (float)seg * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float u = Mathf.Lerp(BarkUv.xMin, BarkUv.xMax, i / (float)seg);
                verts.Add(b + d * r); verts.Add(b + d * r * .45f + Vector3.up * h);
                normals.Add(d); normals.Add(d);
                uvs.Add(new Vector2(u, BarkUv.yMin)); uvs.Add(new Vector2(u, BarkUv.yMax));
                colors.Add(baseColor); colors.Add(col);
            }
            for (int i = 0; i < seg; i++)
            {
                int k = first + i * 2;
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                tris.Add(k + 2); tris.Add(k + 1); tris.Add(k + 3);
            }
        }

        void Pine(Tree t)
        {
            float h = t.height;
            Trunk(t.pos, h * .022f, h * .9f, t.seed);
            var rnd = new System.Random(t.seed);
            const int tiers = 8;
            for (int i = 0; i < tiers; i++)
            {
                float f = i / (tiers - 1f);
                float y = h * Mathf.Lerp(.32f + (t.seed & 31) * .005f, .86f, f);
                float len = h * Mathf.Lerp(.21f, .08f, f);
                int count = i < tiers - 2 ? 5 : 4;
                float turn = t.yaw + i * 47f + (float)rnd.NextDouble() * 25f;
                for (int j = 0; j < count; j++)
                {
                    float a = (turn + j * 360f / count) * Mathf.Deg2Rad;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var side = new Vector3(-d.z, 0f, d.x) * (len * .46f);
                    var root = t.pos + Vector3.up * y;
                    var tip = root + d * len + Vector3.down * len * .34f;
                    var n = (d * .55f + Vector3.up).normalized;
                    Quad(root - side, root + side, tip + side, tip - side, n, BranchUv, t.tint);
                }
            }
            // dense core: two crossed silhouettes hide the gaps between the branch tiers
            for (int j = 0; j < 2; j++)
            {
                float a = (t.yaw + 45f + j * 90f) * Mathf.Deg2Rad;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * h * .17f;
                var low = t.pos + Vector3.up * h * .05f;
                var top = t.pos + Vector3.up * h * .93f;
                Quad(low - side, top - side, top + side, low + side, new Vector3(0f, .85f, -.5f), PineUv, t.tint);
            }
            // pointed top: two crossed cards
            for (int j = 0; j < 2; j++)
            {
                float a = (t.yaw + j * 90f) * Mathf.Deg2Rad;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * h * .07f;
                var low = t.pos + Vector3.up * h * .8f;
                var top = t.pos + Vector3.up * h * 1.02f;
                Quad(low - side, low + side, top + side, top - side, Vector3.up, BranchUv, t.tint);
            }
        }

        void Broadleaf(Tree t)
        {
            float h = t.height;
            Trunk(t.pos, h * .024f, h * .72f, t.seed);
            var rnd = new System.Random(t.seed);
            var center = t.pos + Vector3.up * h * (.66f + (t.seed & 31) * .003f);
            float width = .18f + ((t.seed >> 8) & 31) * .0025f;
            var radius = new Vector3(h * width, h * (.42f - width), h * (.44f - width));
            const int clusters = 18;
            for (int i = 0; i < clusters; i++)
            {
                // evenly spread directions (golden angle) with a little noise
                float y = 1f - 2f * (i + .5f) / clusters;
                float ring = Mathf.Sqrt(1f - y * y);
                float a = i * 2.39996f + t.yaw * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring);
                float depth = .55f + (float)rnd.NextDouble() * .4f;
                var c = center + Vector3.Scale(dir, radius) * depth;
                var face = (dir + new Vector3((float)rnd.NextDouble() - .5f, .35f, (float)rnd.NextDouble() - .5f)).normalized;
                var right = Vector3.Cross(face, Mathf.Abs(face.y) > .95f ? Vector3.forward : Vector3.up).normalized;
                var up = Vector3.Cross(right, face);
                float s = h * (.125f + (float)rnd.NextDouble() * .04f);
                right *= s; up *= s;
                var n = (dir + Vector3.up * .5f).normalized;
                Quad(c - right - up, c - right + up, c + right + up, c + right - up, n, LeafUv, t.tint);
            }
        }

        void Impostor(Tree t)
        {
            float h = t.height * (t.pine ? 1.02f : 1.0f);
            float half = h * (t.pine ? .26f : .34f);
            for (int j = 0; j < 2; j++)
            {
                float a = (t.yaw + j * 90f) * Mathf.Deg2Rad;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * half;
                var top = Vector3.up * h;
                Quad(t.pos - side, t.pos - side + top, t.pos + side + top, t.pos + side, new Vector3(0f, .85f, -.5f),
                    t.pine ? PineUv : BroadUv, t.tint);
            }
        }

        // ---------- Solid trunks near the player ----------
        void UpdateColliders(Vector3 p)
        {
            bool onFoot = pc == null || pc.enabled;   // vehicles fly or drive with their own obstacle logic
            var p2 = new Vector2(p.x, p.z);
            foreach (var kv in cells)
            {
                var cell = kv.Value;
                bool want = onFoot && (Center(kv.Key) - p2).magnitude < ColliderRange + CellSize * .71f;
                if (want && cell.col == null && cell.go != null)
                {
                    Scatter(kv.Key);
                    cell.col = new GameObject("ForestTrunks");
                    cell.col.transform.SetParent(cell.go.transform, false);
                    var origin = cell.go.transform.position;
                    for (int i = 0; i < trees.Count; i++)
                    {
                        var c = cell.col.AddComponent<CapsuleCollider>();
                        c.radius = trees[i].height * (trees[i].pine ? .022f : .024f) + .08f;
                        c.height = trees[i].height * .6f;
                        c.center = trees[i].pos - origin + Vector3.up * (c.height * .5f);
                    }
                }
                else if (!want && cell.col != null) { Destroy(cell.col); cell.col = null; }
            }
        }

        void OnDestroy()
        {
            foreach (var kv in cells) if (kv.Value.mesh != null) Destroy(kv.Value.mesh);
            if (material != null) Destroy(material);
        }
    }
}
