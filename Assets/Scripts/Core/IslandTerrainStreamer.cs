using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// The full island is visible. Physics follows the existing 3x3 residency window.
    public sealed class IslandTerrainStreamer : MonoBehaviour
    {
        const int CellsPerAxis = 8;
        const int Segments = 24;
        const int RiverSegments = 96;   // finer ground where the channel is carved
        const float CellSize = 500f;
        const float HalfWorld = 2000f;
        const int LoadRadius = 1;
        const float RefreshInterval = .35f;

        sealed class Chunk
        {
            public GameObject gameObject;
            public Mesh mesh;
            public Mesh colliderMesh;
            public Vector3[] vertices;
            public MeshCollider collider;
            public MeshRenderer surface;
        }

        static readonly HashSet<Collider> terrain = new HashSet<Collider>();
        internal static bool IsTerrain(Collider hit) => hit && terrain.Contains(hit);

        readonly Dictionary<Vector2Int, Chunk> loaded = new Dictionary<Vector2Int, Chunk>();
        readonly Queue<Vector2Int> pendingChunks = new Queue<Vector2Int>(9);
        readonly HashSet<Vector2Int> wanted = new HashSet<Vector2Int>();
        readonly List<Vector2Int> remove = new List<Vector2Int>(32);
        Transform player;
        PlayerController controller;
        internal void BindPlayer(PlayerController owner)
        {
            controller = owner;
            player = owner ? owner.transform : null;
        }

        Material terrainMaterial;
        Material sandMaterial;
        Material rockMaterial;
        Material waterMaterial;
        Material bankMaterial;
        Material ground;
        IslandCanopy canopy;
        // Cache the exact render grids, never a second approximation of the channel or road bed.
        readonly Dictionary<Vector2Int, Chunk> landscape = new Dictionary<Vector2Int, Chunk>(64);
        int cutRevision;
        int lastX = int.MinValue;
        int lastZ = int.MinValue;
        float refreshAt;

        void Start()
        {
            BuildMaterials();
            BuildWater();
            River.BuildWater(transform);
            if (ground && cuts.Count == 0) LoadHorizon();
            RefreshChunks(true);
            if (ground)
            {
                if (AdaptiveGraphics.HardwareCeiling >= 2) canopy = new IslandCanopy();
                StartCoroutine(FillHorizon());
            }
        }

        void Update()
        {
            if (!player) return;

            RecoverPlayerIfFallen();

            if (pendingChunks.Count != 0)
            {
                var next = pendingChunks.Dequeue();
                if (!loaded.ContainsKey(next)) loaded.Add(next,BuildChunk(next.x,next.y));
            }
            if (Time.unscaledTime < refreshAt) return;
            refreshAt = Time.unscaledTime + RefreshInterval;
            canopy?.Cull(player.position);
            if (ground)
            {
                var mode=AdaptiveGraphics.ActiveQuality>=2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                foreach (var c in loaded.Values)
                    if (c.surface && c.surface.shadowCastingMode!=mode) c.surface.shadowCastingMode=mode;
            }
            int cx = WorldToCell(player.position.x);
            int cz = WorldToCell(player.position.z);
            if (cx != lastX || cz != lastZ) RefreshChunks(false);
        }

        void RecoverPlayerIfFallen()
        {
            if (player == null) return;
            Vector3 p = player.position;
            if (p.y > -12f && Mathf.Abs(p.x) < 2050f && Mathf.Abs(p.z) < 2050f) return;

            // The sea has no swimming controller yet; recover safely instead of letting
            // the player fall forever beyond the streamed island boundary.
            var playerController = controller;
            if (playerController != null)
            {
                playerController.Teleport(new Vector3(0f, 1.2f, -10f));
            }
            else
            {
                var controller = player.GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                player.position = new Vector3(0f, 1.2f, -10f);
                if (controller != null) controller.enabled = true;
            }
            lastX = int.MinValue;
            lastZ = int.MinValue;
            Debug.LogWarning("[Island] Player recovered to the central safe spawn.");
        }

        static int WorldToCell(float value)
        {
            return Mathf.Clamp(Mathf.FloorToInt((value + HalfWorld) / CellSize), 0, CellsPerAxis - 1);
        }

        void BuildMaterials()
        {
            terrainMaterial = WorldSurface.Load("Forest_Ground_01");
            if (!terrainMaterial)
            {
                terrainMaterial = Gfx.NewMat(new Color(.93f,.98f,.86f),.08f);
                if (terrainMaterial)
                {
                    terrainMaterial.mainTexture = Resources.Load<Texture2D>("Tex/forest_floor");
                    terrainMaterial.mainTextureScale = Vector2.one * (CellSize / 5f);
                }
                else terrainMaterial = Gfx.Mat(new Color(.35f,.43f,.25f),.05f);
            }

            bankMaterial = Gfx.NewMat(new Color(.9f, .9f, .9f), .2f);
            Texture2D bank = Resources.Load<Texture2D>("Tex/riverbank");
            if (bankMaterial != null && bank != null)
            {
                bankMaterial.mainTexture = bank;
                bankMaterial.mainTextureScale = new Vector2(CellSize / 4f, CellSize / 4f);
                bank.anisoLevel = 4;
            }
            else bankMaterial = Gfx.Mat(new Color(.3f, .25f, .18f), .2f);

            sandMaterial = WorldSurface.Load("Coast_Sand_Rocks_02");
            if (!sandMaterial) sandMaterial = Gfx.Mat(new Color(.72f,.63f,.44f),.08f);
            rockMaterial = WorldSurface.Load("Aerial_Rocks_02");
            if (!rockMaterial)
            {
                rockMaterial = Gfx.NewMat(new Color(.80f,.76f,.66f),.09f);
                var ground = Resources.Load<Texture2D>("Tex/forest_floor");
                if (rockMaterial && ground)
                {
                    rockMaterial.mainTexture = ground;
                    rockMaterial.mainTextureScale = Vector2.one * (CellSize / 5f);
                }
                else rockMaterial = Gfx.Mat(new Color(.34f,.36f,.37f),.06f);
            }
            ground = WorldSurface.IslandGround(terrainMaterial, rockMaterial, sandMaterial, bank);
            waterMaterial = Gfx.Mat(new Color(.035f, .20f, .30f), .82f);
        }

        void BuildWater()
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Island_Ocean";
            water.transform.SetParent(transform, false);
            water.transform.position = new Vector3(0f, River.Ocean, 0f);
            water.transform.localScale = new Vector3(520f, 1f, 520f);
            var collider = water.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var renderer = water.GetComponent<Renderer>();
            if (renderer != null && waterMaterial != null)
            {
                renderer.sharedMaterial = waterMaterial;
                water.AddComponent<WaterSurface>().Bind(renderer as MeshRenderer,waterMaterial,new Color(.035f,.20f,.30f));
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        void RefreshChunks(bool force)
        {
            if (player == null) return;
            int cx = WorldToCell(player.position.x);
            int cz = WorldToCell(player.position.z);
            if (!force && cx == lastX && cz == lastZ) return;
            lastX = cx;
            lastZ = cz;

            wanted.Clear();
            for (int z = Mathf.Max(0, cz - LoadRadius); z <= Mathf.Min(CellsPerAxis - 1, cz + LoadRadius); z++)
                for (int x = Mathf.Max(0, cx - LoadRadius); x <= Mathf.Min(CellsPerAxis - 1, cx + LoadRadius); x++)
                    wanted.Add(new Vector2Int(x, z));

            remove.Clear();
            foreach (var pair in loaded)
                if (!wanted.Contains(pair.Key)) remove.Add(pair.Key);

            for (int i = 0; i < remove.Count; i++)
            {
                Chunk chunk = loaded[remove[i]];
                terrain.Remove(chunk.collider);
                if (ground)
                {
                    // Leave the visual in place. Physics residency still follows the original 3x3 window.
                    chunk.collider.enabled = false;
                    if (chunk.surface) chunk.surface.shadowCastingMode=ShadowCastingMode.Off;
                    loaded.Remove(remove[i]);
                    continue;
                }
                if (chunk.gameObject != null) Destroy(chunk.gameObject);
                if (chunk.mesh != null) Destroy(chunk.mesh);
                if (chunk.colliderMesh != null) Destroy(chunk.colliderMesh);
                loaded.Remove(remove[i]);
            }

            pendingChunks.Clear();
            var center = new Vector2Int(cx,cz);
            if (!loaded.ContainsKey(center)) loaded.Add(center,BuildChunk(cx,cz));
            foreach (var cell in wanted)
                if (!loaded.ContainsKey(cell)) pendingChunks.Enqueue(cell);
        }

        // Asset stores one Float32 height and two masks per vertex. Generated by this same
        // grid builder in the editor, including pad, bridge, road and river stitching rules.
        const int GridVersion = 0x34475A57;
#if UNITY_EDITOR
        public static byte[] BakeHorizon()
        {
            if (cuts.Count != 0 || Application.isPlaying) return null;
            LoadRanges();
            using (var stream = new System.IO.MemoryStream())
            using (var writer = new System.IO.BinaryWriter(stream))
            {
                writer.Write(GridVersion);
                for (int z=0; z<CellsPerAxis; z++)
                    for (int x=0; x<CellsPerAxis; x++)
                    {
                        var grid = new IslandGrid(new Vector2Int(x,z));
                        grid.Sample(false);
                        grid.Write(writer);
                    }
                writer.Flush();
                return stream.ToArray();
            }
        }
#endif
        void LoadHorizon()
        {
            var source=Resources.Load<TextAsset>("WarZone_URP/IslandGrid");
            if (!source || !System.BitConverter.IsLittleEndian) return;
            var bytes=source.bytes;
            Resources.UnloadAsset(source);
            if (bytes.Length<4 || System.BitConverter.ToInt32(bytes,0)!=GridVersion) return;
            int at=4;
            // Validate all spans before publishing even the first tile.
            for (int i=0; i<CellsPerAxis*CellsPerAxis; i++)
            {
                if (bytes.Length-at<4) return;
                int n=System.BitConverter.ToInt32(bytes,at);
                if (n!=Segments && n!=RiverSegments) return;
                at+=4+12*(n+1)*(n+1);
            }
            if (at!=bytes.Length) return;
            at=4;
            float[] scratch=new float[(RiverSegments+1)*(RiverSegments+1)*3];
            for (int z=0; z<CellsPerAxis; z++)
                for (int x=0; x<CellsPerAxis; x++)
                {
                    var key=new Vector2Int(x,z);
                    int n=System.BitConverter.ToInt32(bytes,at);
                    at+=4;
                    int size=12*(n+1)*(n+1);
                    System.Buffer.BlockCopy(bytes,at,scratch,0,size);
                    at+=size;
                    if (segmentCache.TryGetValue(key,out int known) && known!=n) continue;
                    segmentCache[key]=n;
                    var grid=new IslandGrid(key);
                    grid.Read(scratch);
                    landscape.Add(key,grid.Publish(transform,ground));
                }
        }

        // Reuse resident triangles for vegetation, including crater changes. No new collision surface.
        internal float VegetationHeight(float x, float z)
        {
            var key=new Vector2Int(WorldToCell(x),WorldToCell(z));
            if (!landscape.TryGetValue(key,out var cell)) return MeshHeight(x,z);
            int n=SegmentsFor(key.x,key.y);
            float step=CellSize/n;
            float gx=(x-(key.x*CellSize-HalfWorld))/step, gz=(z-(key.y*CellSize-HalfWorld))/step;
            if (gx<0 || gz<0 || gx>n || gz>n) return MeshHeight(x,z);
            return TriangleHeight(cell.vertices,n,gx,gz);
        }

        internal static float TriangleHeight(Vector3[] v,int n,float gx,float gz)
        {
            int a=Mathf.Min((int)gx,n-1), b=Mathf.Min((int)gz,n-1);
            float fx=gx-a, fz=gz-b;
            int i=b*(n+1)+a, j=i+n+1;
            float h10=v[i+1].y, h01=v[j].y;
            if (fx+fz<=1f) return v[i].y+(h10-v[i].y)*fx+(h01-v[i].y)*fz;
            return v[j+1].y+(h01-v[j+1].y)*(1f-fx)+(h10-v[j+1].y)*(1f-fz);
        }

        // A single in-flight grid. Yield between small vertex batches, and never publish a
        // partially edited surface if a crater, teleport or nearby physics request intervenes.
        System.Collections.IEnumerator FillHorizon()
        {
            var done = new HashSet<Vector2Int>();
            while (done.Count < CellsPerAxis * CellsPerAxis)
            {
                if (pendingChunks.Count != 0 || !player) { yield return null; continue; }
                var key = Vector2Int.zero;
                int best = int.MaxValue;
                for (int z = 0; z < CellsPerAxis; z++)
                    for (int x = 0; x < CellsPerAxis; x++)
                    {
                        int d = (x-lastX)*(x-lastX) + (z-lastZ)*(z-lastZ);
                        if (d >= best || done.Contains(new Vector2Int(x,z))) continue;
                        key = new Vector2Int(x,z);
                        best = d;
                    }

                if (landscape.TryGetValue(key,out var cached))
                {
                    canopy?.Build(cached.gameObject.transform,cached.vertices,SegmentsFor(key.x,key.y),CellSize,key);
                    done.Add(key);
                    yield return null;
                    continue;
                }
                var grid = new IslandGrid(key);
                int revision = cutRevision;
                while (!landscape.ContainsKey(key))
                {
                    if (revision != cutRevision) { revision = cutRevision; grid.Restart(); }
                    if (pendingChunks.Count == 0 && grid.Sample(true))
                    {
                        landscape.Add(key, grid.Publish(transform, ground));
                        break;
                    }
                    yield return null;
                }
                yield return null;
            }
        }

        sealed class IslandGrid
        {
            readonly Vector2Int key;
            readonly int segments;
            readonly Vector3 origin;
            readonly Vector3[] vertices;
            readonly Vector2[] uv;
            int cursor;
            static readonly int[] coarse = Indices(Segments), fine = Indices(RiverSegments);

            internal IslandGrid(Vector2Int key)
            {
                this.key = key;
                segments = SegmentsFor(key.x, key.y);
                origin = new Vector3(key.x * CellSize - HalfWorld, 0, key.y * CellSize - HalfWorld);
                vertices = new Vector3[(segments+1)*(segments+1)];
                uv = new Vector2[vertices.Length];
            }

            static int[] Indices(int n)
            {
                var indices = new int[n*n*6];
                int i = 0;
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        int a = z*(n+1)+x, b = a+n+1;
                        indices[i++] = a; indices[i++] = b; indices[i++] = a+1;
                        indices[i++] = a+1; indices[i++] = b; indices[i++] = b+1;
                    }
                return indices;
            }

            internal void Restart() => cursor = 0;

#if UNITY_EDITOR
            internal void Write(System.IO.BinaryWriter target)
            {
                target.Write(segments);
                for (int i=0; i<vertices.Length; i++)
                {
                    target.Write(vertices[i].y);
                    target.Write(uv[i].x);
                    target.Write(uv[i].y);
                }
            }
#endif
            internal void Read(float[] input)
            {
                float step=CellSize/segments;
                int side=segments+1;
                for (int i=0; i<vertices.Length; i++)
                {
                    vertices[i]=new Vector3((i%side)*step,input[3*i],(i/side)*step);
                    uv[i]=new Vector2(input[3*i+1],input[3*i+2]);
                }
            }

            internal bool Sample(bool budgeted)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + .00125;
                float step = CellSize / segments;
                while (cursor < vertices.Length)
                {
                    int x = cursor % (segments+1), z = cursor / (segments+1);
                    float wx = origin.x + x*step, wz = origin.z + z*step;
                    vertices[cursor] = new Vector3(x*step, VertexHeight(wx,wz,x,z,segments), z*step);
                    uv[cursor] = new Vector2(Mathf.Min(64f,River.Distance(wx,wz)),
                        Mathf.PerlinNoise((wx+2400)*.013f,(wz+2400)*.013f));
                    cursor++;
                    if (budgeted && (cursor & 63) == 0 && Time.realtimeSinceStartupAsDouble >= deadline)
                        return false;
                }
                return true;
            }

            internal Chunk Publish(Transform parent, Material mat)
            {
                var mesh = new Mesh { name = "Island grid", vertices = vertices, uv = uv };
                mesh.triangles = segments == Segments ? coarse : fine;
                mesh.RecalculateNormals();
                var go = new GameObject("IslandCell_" + key.x + "_" + key.y);
                go.transform.SetParent(parent, false);
                go.transform.position = origin;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return new Chunk { gameObject = go, mesh = mesh, vertices = vertices, surface = renderer };
            }
        }

        Chunk BuildChunk(int cellX, int cellZ)
        {
            if (!ground) return BuildLegacyChunk(cellX,cellZ);
            var key = new Vector2Int(cellX,cellZ);
            if (!landscape.TryGetValue(key, out var chunk))
            {
                var grid = new IslandGrid(key);
                grid.Sample(false);
                chunk = grid.Publish(transform, ground);
                landscape.Add(key,chunk);
            }
            if (!chunk.collider) chunk.collider = chunk.gameObject.AddComponent<MeshCollider>();
            if (chunk.collider.sharedMesh != chunk.mesh) chunk.collider.sharedMesh = chunk.mesh;
            chunk.collider.enabled = true;
            if (chunk.surface && AdaptiveGraphics.ActiveQuality>=2) chunk.surface.shadowCastingMode=ShadowCastingMode.On;
            terrain.Add(chunk.collider);
            return chunk;
        }

        Chunk BuildLegacyChunk(int cellX, int cellZ)
        {
            float originX = -HalfWorld + cellX * CellSize;
            float originZ = -HalfWorld + cellZ * CellSize;
            int segments = SegmentsFor(cellX, cellZ);
            int side = segments + 1;
            var vertices = new Vector3[side * side];
            var uv = new Vector2[vertices.Length];
            var grassTriangles = new List<int>(segments * segments * 6);
            var bankTriangles = new List<int>();
            var sandTriangles = new List<int>();
            var rockTriangles = new List<int>();
            var allTriangles = new List<int>(segments * segments * 6);
            float step = CellSize / segments;

            for (int z = 0; z <= segments; z++)
            {
                for (int x = 0; x <= segments; x++)
                {
                    int index = z * side + x;
                    float wx = originX + x * step;
                    float wz = originZ + z * step;
                    vertices[index] = new Vector3(x * step, VertexHeight(wx, wz, x, z, segments), z * step);
                    uv[index] = new Vector2(x / (float)segments, z / (float)segments);
                }
            }

            for (int z = 0; z < segments; z++)
                for (int x = 0; x < segments; x++)
                {
                    int a = z * side + x;
                    int b = a + side;
                    float wx = originX + (x + .5f) * step;
                    float wz = originZ + (z + .5f) * step;
                    float radius = new Vector2(wx / HalfWorld, wz / HalfWorld).magnitude;
                    float h = HeightAt(wx, wz);
                    List<int> target = radius > .965f && radius < 1.035f
                        ? sandTriangles : h > 42f ? rockTriangles
                        : River.Distance(wx, wz) < 15f ? bankTriangles : grassTriangles;
                    target.Add(a); target.Add(b); target.Add(a + 1);
                    target.Add(a + 1); target.Add(b); target.Add(b + 1);
                    allTriangles.Add(a); allTriangles.Add(b); allTriangles.Add(a + 1);
                    allTriangles.Add(a + 1); allTriangles.Add(b); allTriangles.Add(b + 1);
                }

            var mesh = new Mesh { name = "IslandTerrain_" + cellX + "_" + cellZ };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.subMeshCount = 4;
            mesh.SetTriangles(grassTriangles, 0, false);
            mesh.SetTriangles(sandTriangles, 1, false);
            mesh.SetTriangles(rockTriangles, 2, false);
            mesh.SetTriangles(bankTriangles, 3, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // Keep a single-submesh collision mesh so every biome remains solid.
            var colliderMesh = new Mesh { name = mesh.name + "_Collider" };
            colliderMesh.vertices = vertices;
            colliderMesh.triangles = allTriangles.ToArray();
            colliderMesh.RecalculateBounds();

            var go = new GameObject("IslandCell_" + cellX + "_" + cellZ);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(originX, 0f, originZ);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { terrainMaterial, sandMaterial, rockMaterial, bankMaterial };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            var solid = go.AddComponent<MeshCollider>();
            solid.sharedMesh = colliderMesh;
            terrain.Add(solid);

            return new Chunk { gameObject = go, mesh = mesh, colliderMesh = colliderMesh, vertices=vertices, collider=solid };
        }

        public static float SampleHeight(float x, float z) { return HeightAt(x, z); }

        static readonly Dictionary<Vector2Int, int> segmentCache = new Dictionary<Vector2Int, int>();

        static int SegmentsFor(int cellX, int cellZ)
        {
            var key = new Vector2Int(cellX, cellZ);
            int result;
            if (segmentCache.TryGetValue(key, out result)) return result;
            // fine grid when the river passes through (or right next to) the cell
            float x = -HalfWorld + (cellX + .5f) * CellSize, z = -HalfWorld + (cellZ + .5f) * CellSize;
            result = Segments;
            float half = CellSize * .5f + 20f;
            for (float dz = -half; dz <= half && result == Segments; dz += 10f)
                for (float dx = -half; dx <= half; dx += 10f)
                    if (River.Distance(x + dx, z + dz) < 14f) { result = RiverSegments; break; }
            segmentCache[key] = result;
            return result;
        }

        /// Border vertices of fine cells follow the coarse neighbour so no cracks open (except at the river,
        /// where the neighbour is fine as well).
        static float VertexHeight(float wx, float wz, int x, int z, int segments)
        {
            bool edgeX = x == 0 || x == segments, edgeZ = z == 0 || z == segments;
            int ratio = segments / Segments;
            if (ratio > 1 && (edgeX || edgeZ) && River.Distance(wx, wz) > 35f)
            {
                int along = edgeX ? z : x;
                float t = (along % ratio) / (float)ratio;
                if (t > 0f)
                {
                    float back = t * (CellSize / Segments), ahead = (1f - t) * (CellSize / Segments);
                    float a = edgeX ? HeightAt(wx, wz - back) : HeightAt(wx - back, wz);
                    float b = edgeX ? HeightAt(wx, wz + ahead) : HeightAt(wx + ahead, wz);
                    return Mathf.Lerp(a, b, t);
                }
            }
            return HeightAt(wx, wz);
        }

        /// Sample the same cell-local vertices and stitched edges as BuildChunk and SetCut.
        public static float MeshHeight(float x, float z)
        {
            int cellX = WorldToCell(x), cellZ = WorldToCell(z);
            int segments = SegmentsFor(cellX, cellZ);
            float originX = cellX * CellSize - HalfWorld, originZ = cellZ * CellSize - HalfWorld;
            float step = CellSize / segments;
            float gx = (x - originX) / step, gz = (z - originZ) / step;
            int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
            if (ix == segments && x <= HalfWorld) ix--;
            if (iz == segments && z <= HalfWorld) iz--;
            float fx = gx - ix, fz = gz - iz;
            float x0 = originX + ix * step, z0 = originZ + iz * step;
            float x1 = originX + (ix + 1) * step, z1 = originZ + (iz + 1) * step;
            float h10 = VertexHeight(x1, z0, ix + 1, iz, segments);
            float h01 = VertexHeight(x0, z1, ix, iz + 1, segments);
            if (fx + fz <= 1f)
            {
                float h00 = VertexHeight(x0, z0, ix, iz, segments);
                return h00 + (h10 - h00) * fx + (h01 - h00) * fz;
            }
            float h11 = VertexHeight(x1, z1, ix + 1, iz + 1, segments);
            return h11 + (h01 - h11) * (1f - fx) + (h10 - h11) * (1f - fz);
        }

        static float[] padLevels;
        static byte[] ridges;
        internal static void LoadRanges()
        {
            var file = Resources.Load<TextAsset>("Real/Ranges");
            ridges = file != null ? file.bytes : null;
            padLevels = null;
        }

        // Two heightfields sampled from the supplied landscapes, with a soft perimeter.
        static float Relief(float x, float z, int offset)
        {
            if (ridges == null || ridges.Length != 32768 || Mathf.Abs(x)>=1f || Mathf.Abs(z)>=1f) return 0;
            float u=(x+1)*63.5f, v=(z+1)*63.5f;
            int a=Mathf.Min((int)u,126), b=Mathf.Min((int)v,126), i=offset+b*128+a;
            float h=Mathf.Lerp(Mathf.Lerp(ridges[i],ridges[i+1],u-a),
                               Mathf.Lerp(ridges[i+128],ridges[i+129],u-a),v-b);
            float fade=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1f,x*x+z*z));
            return fade*(.2f+.8f*h/255f);
        }

        // HeightAt is also used for cells streamed in after the impact.
        static readonly List<PowerField.CastState> cuts=new List<PowerField.CastState>(8);
        const float CutRadius=24f;

        internal void SetCut(PowerField.CastState cut,bool add)
        {
            if(add) cuts.Add(cut);
            else if(!cuts.Remove(cut)) return;
            cutRevision++;
            foreach(var pair in ground ? landscape : loaded)
            {
                var cell=pair.Value;
                var origin=cell.gameObject.transform.position;
                float x=cut.point.x-origin.x,z=cut.point.z-origin.z;
                float margin=CutRadius+CellSize/Segments;
                if(x < -margin || x>CellSize+margin || z < -margin || z>CellSize+margin) continue;
                var v=cell.vertices;
                int segments=SegmentsFor(pair.Key.x,pair.Key.y);
                bool dirty=false;
                for(int i=0;i<v.Length;i++)
                {
                    if(Mathf.Abs(v[i].x-x)>margin || Mathf.Abs(v[i].z-z)>margin) continue;
                    float h=VertexHeight(origin.x+v[i].x,origin.z+v[i].z,i%(segments+1),i/(segments+1),segments);
                    if(Mathf.Approximately(h,v[i].y)) continue;
                    v[i].y=h; dirty=true;
                }
                if(!dirty) continue;
                bool resident = cell.collider && cell.collider.enabled;
                if (cell.collider) cell.collider.sharedMesh = null;
                cell.mesh.vertices=v;
                cell.mesh.RecalculateNormals();
                cell.mesh.RecalculateBounds();
                if (!cell.colliderMesh)
                {
                    if (resident) cell.collider.sharedMesh = cell.mesh;
                    continue;
                }
                cell.colliderMesh.vertices=v;
                cell.colliderMesh.RecalculateBounds();
                cell.collider.sharedMesh=cell.colliderMesh;
            }
        }

        /// Natural terrain with a level pad under every building.
        static float HeightAt(float x, float z)
        {
            var sites = GameBootstrap.Layout;
            if (padLevels == null)
            {
                var levels = new float[sites.Length];
                for (int i = 0; i < sites.Length; i++) levels[i] = NaturalHeight(sites[i].x, sites[i].z);
                padLevels = levels;
            }
            float height = NaturalHeight(x, z);
            for (int i = 0; i < sites.Length; i++)
            {
                float dx = x - sites[i].x, dz = z - sites[i].z;
                if (dx * dx + dz * dz >= 75f * 75f) continue;
                // flat radius covers the building plus one coarse terrain triangle
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(44f, 75f, Mathf.Sqrt(dx * dx + dz * dz)));
                height = Mathf.Lerp(height, padLevels[i], w);
            }
            height = IslandDistrictBuilder.RoadBed(x,z,height);
            float original=height;
            foreach(var cut in cuts)
            {
                float dx=x-cut.point.x,dz=z-cut.point.z;
                float d2=dx*dx+dz*dz;
                if(d2>=CutRadius*CutRadius || original<cut.point.y-1.5f) continue;
                float depth=Mathf.Clamp(original-cut.point.y+1.5f,0,4);
                float weight=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,CutRadius,Mathf.Sqrt(d2)));
                height=Mathf.Min(height,original-depth*weight);
            }
            return height;
        }

        internal static float NaturalHeight(float x, float z)
        {
            float nx = x / HalfWorld;
            float nz = z / HalfWorld;
            float radius = Mathf.Sqrt(nx * nx + nz * nz);

            float broadNoise = Mathf.PerlinNoise((x + 3100f) * .0011f, (z + 1700f) * .0011f);
            float detailNoise = Mathf.PerlinNoise((x - 900f) * .0032f, (z + 2400f) * .0032f);
            float rolling = 4f + broadNoise * 13f + detailNoise * 3.5f;

            float ridgeX = x / 520f;
            float ridgeZ = (z - 1510f) / 360f;
            float mountainRidge = Mathf.Exp(-(ridgeX * ridgeX) - (ridgeZ * ridgeZ)) * 105f;
            float inlandBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .82f, radius));
            mountainRidge += 145f*Relief((x+280f)/690f,(z-1280f)/475f,0)
                           + 164f*Relief((x-1280f)/510f,(z+175f)/620f,16384);
            float height = (rolling + mountainRidge) * inlandBlend;

            // Fold exposed uplands along warped contours. Apply before pads,
            // river incision and road grading so all consumers share one surface.
            if (height > 34f)
            {
                float ridge = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(
                    52f + x*.009f + detailNoise*1.7f, 37f + z*.005f + broadNoise*2f) - 1f);
                float relief = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(34f,104f,height));
                height += relief * (ridge*ridge - .48f) * 23f;
            }

            // Broken headlands above the beach. The tidal edge, estuary and
            // district grading retain their existing ownership of the shoreline.
            if (radius > .84f && radius < .95f)
            {
                float shelf = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.84f,.914f,radius))
                    * Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.95f,.921f,radius));
                float bluff = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.42f,.7f,
                    Mathf.PerlinNoise(93f+x*.004f,71f+z*.004f)));
                float strata = Mathf.PerlinNoise(74f+x*.024f+detailNoise,23f+z*.016f);
                float mouth = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(25f,95f,River.Distance(x,z)));
                height += shelf * bluff * mouth * (16f + 38f*strata);
            }

            // Broad, navigable level pads for the planned major districts.
            height = Flatten(height, x, z, 0f, 0f, 430f, 0f);              // Central city
            height = Flatten(height, x, z, -1250f, 900f, 330f, 8f);        // Airport
            height = Flatten(height, x, z, 1450f, -1050f, 300f, 1.5f);     // Harbor
            height = Flatten(height, x, z, -1450f, -1150f, 330f, 6f);      // Military base
            height = Flatten(height, x, z, 1050f, 1050f, 270f, 4f);        // East village
            height = Flatten(height, x, z, -950f, -250f, 245f, 3f);        // West village

            height = River.Carve(height, x, z);

            float land = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.91f, 1.045f, radius));
            return Mathf.Lerp(-14f, height, land);
        }

        static float Flatten(float height, float x, float z, float centerX, float centerZ, float radius, float level)
        {
            float distance = Vector2.Distance(new Vector2(x, z), new Vector2(centerX, centerZ));
            float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius * .72f, radius, distance));
            return Mathf.Lerp(height, level, weight);
        }

        void OnDestroy()
        {
            foreach (var pair in landscape.Count > 0 ? landscape : loaded)
            {
                if (pair.Value.collider) terrain.Remove(pair.Value.collider);
                if (pair.Value.gameObject != null) Destroy(pair.Value.gameObject);
                if (pair.Value.mesh != null) Destroy(pair.Value.mesh);
                if (pair.Value.colliderMesh != null) Destroy(pair.Value.colliderMesh);
            }
            canopy?.Release();
            if (ground) Destroy(ground);
            landscape.Clear();
            cuts.Clear();
            loaded.Clear();
        }
    }
}
