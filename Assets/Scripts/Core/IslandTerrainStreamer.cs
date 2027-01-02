using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// The full island is visible. Physics follows the existing 3x3 residency window.
    public sealed class IslandTerrainStreamer : MonoBehaviour
    {
        const int CellsPerAxis = 8;
        const int Segments = 80; // 6.25 m spacing. Shared edge samples across all tiles.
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
        HeadlandHorizon horizon;
        Material asphalt;
        int lastX = int.MinValue;
        int lastZ = int.MinValue;
        float refreshAt;

        void Start()
        {
            BuildMaterials();
            BuildWater();
            River.BuildWater(transform);

            horizon = new HeadlandHorizon(transform, ground, terrainMaterial);
            RefreshChunks(true);
            if (AdaptiveGraphics.HardwareCeiling >= 2)
            {
                canopy = new IslandCanopy();
                StartCoroutine(FillHorizon());
            }
        }

        // The respawn point is on x=0, shared by two physics tiles.
        internal bool SupportsSpawn(Vector3 p)
        {
            for (int x=-1; x<=1; x+=2)
                for (int z=-1; z<=1; z+=2)
                {
                    var k=new Vector2Int(WorldToCell(p.x+x),WorldToCell(p.z+z));
                    if (!loaded.TryGetValue(k,out var c) || !c.collider || !c.collider.enabled) return false;
                }
            return true;
        }

        static readonly Unity.Profiling.ProfilerMarker BuildChunkMarker = new Unity.Profiling.ProfilerMarker("WarZone.IslandTerrainStreamer.BuildChunk");

        void Update()
        {
            if (!player) return;

            RecoverPlayerIfFallen();
            // Crossing a tile normally has 500 metres of preload. A teleport has none.
            int cx = WorldToCell(PlayerController.StreamAt(player).x), cz = WorldToCell(PlayerController.StreamAt(player).z);
            bool cold = !loaded.ContainsKey(new Vector2Int(cx,cz));
            if (cx != lastX || cz != lastZ)
            {
                // Avoid unloading three neighbours on every step across a street on a seam.
                float dx = Mathf.Abs(PlayerController.StreamAt(player).x - ((lastX+.5f)*CellSize-HalfWorld));
                float dz = Mathf.Abs(PlayerController.StreamAt(player).z - ((lastZ+.5f)*CellSize-HalfWorld));
                if (dx>CellSize*.5f+16f || dz>CellSize*.5f+16f || !loaded.ContainsKey(new Vector2Int(cx,cz)))
                    RefreshChunks(false);
            }

            // A cold refresh has already built and cooked one mesh this frame.
            if (!cold && pendingChunks.Count != 0)
            {
                var next = pendingChunks.Peek();
                bool ready = true;
                if (ground && !loaded.ContainsKey(next))
                {
                    preparing ??= new IslandGrid(next);
                    float dx=Mathf.Abs(PlayerController.StreamAt(player).x-((next.x+.5f)*CellSize-HalfWorld));
                    float dz=Mathf.Abs(PlayerController.StreamAt(player).z-((next.y+.5f)*CellSize-HalfWorld));
                    bool urgent=Mathf.Max(dx,dz)<CellSize*.5f+40f;
                    ready=preparing.Sample(urgent ? int.MaxValue : 1700);
                }
                if (ready)
                {
                    pendingChunks.Dequeue();
                    if (!loaded.ContainsKey(next)) loaded.Add(next,BuildChunk(next.x,next.y,preparing));
                    preparing=null;
                }
            }
            if (Time.unscaledTime < refreshAt) return;
            refreshAt = Time.unscaledTime + RefreshInterval;
            canopy?.Cull(PlayerController.StreamAt(player));
            if (ground)
            {
                var mode=AdaptiveGraphics.ActiveQuality>=2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                foreach (var c in loaded.Values)
                    if (c.surface && c.surface.shadowCastingMode!=mode) c.surface.shadowCastingMode=mode;
            }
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
            terrainMaterial = WorldSurface.Load("HeadlandDuff");
            if (!terrainMaterial)
            {
                terrainMaterial = Gfx.NewMat(new Color(.93f,.98f,.86f),.08f);
                if (terrainMaterial)
                {
                    terrainMaterial.mainTexture = Resources.Load<Texture2D>("Forest/slate");
                    terrainMaterial.mainTextureScale = Vector2.one * (CellSize / 5f);
                }
                else terrainMaterial = Gfx.Mat(new Color(.35f,.43f,.25f),.05f);
            }

            bankMaterial = Gfx.NewMat(new Color(.9f, .9f, .9f), .2f);
            Texture2D bank = Resources.Load<Texture2D>("Forest/slate");
            if (bankMaterial != null && bank != null)
            {
                bankMaterial.mainTexture = bank;
                bankMaterial.mainTextureScale = new Vector2(CellSize / 4f, CellSize / 4f);
                bank.anisoLevel = 4;
            }
            else bankMaterial = Gfx.Mat(new Color(.3f, .25f, .18f), .2f);

            sandMaterial = WorldSurface.Load("HeadlandShingle");
            if (!sandMaterial) sandMaterial = Gfx.Mat(new Color(.72f,.63f,.44f),.08f);
            rockMaterial = WorldSurface.Load("HeadlandSlate");
            if (!rockMaterial)
            {
                rockMaterial = Gfx.NewMat(new Color(.80f,.76f,.66f),.09f);
                var ground = Resources.Load<Texture2D>("Forest/slate");
                if (rockMaterial && ground)
                {
                    rockMaterial.mainTexture = ground;
                    rockMaterial.mainTextureScale = Vector2.one * (CellSize / 5f);
                }
                else rockMaterial = Gfx.Mat(new Color(.34f,.36f,.37f),.06f);
            }
            ground = WorldSurface.IslandGround(terrainMaterial, rockMaterial, sandMaterial, bank);
            if (!ground) asphalt = Gfx.Mat(new Color(.18f,.17f,.16f),.18f);
            waterMaterial = Gfx.Mat(new Color(.035f,.32f,.40f),.88f);
        }

        void BuildWater()
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Island_Ocean";
            water.AddComponent<OceanAmbience>();
            water.transform.SetParent(transform, false);
            water.transform.position = new Vector3(0f, River.Ocean, 0f);
            water.transform.localScale = new Vector3(520f, 1f, 520f);
            var collider = water.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var renderer = water.GetComponent<Renderer>();
            if (renderer != null && waterMaterial != null)
            {
                renderer.sharedMaterial = waterMaterial;
                water.AddComponent<WaterSurface>().Bind(renderer as MeshRenderer,waterMaterial,new Color(.035f,.32f,.40f));
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        void RefreshChunks(bool force)
        {
            if (player == null) return;
            int cx = WorldToCell(PlayerController.StreamAt(player).x);
            int cz = WorldToCell(PlayerController.StreamAt(player).z);
            if (!force && cx == lastX && cz == lastZ) return;
            lastX = cx;
            lastZ = cz;

            wanted.Clear();
            if (PlayerController.RemoteView)
                wanted.Add(new Vector2Int(WorldToCell(player.position.x),WorldToCell(player.position.z)));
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
                horizon.Show(remove[i],true);
                // Bound the lifetime of high detail meshes and cooked colliders on long drives.
                if (chunk.surface) chunk.surface.enabled = false;
                if (chunk.collider) chunk.collider.enabled = false;
                if (chunk.gameObject != null) Destroy(chunk.gameObject);
                if (chunk.mesh != null) Destroy(chunk.mesh);
                if (chunk.colliderMesh != null) Destroy(chunk.colliderMesh);
                loaded.Remove(remove[i]);
            }

            preparing=null;
            pendingChunks.Clear();
            var center = new Vector2Int(cx,cz);
            if (!loaded.ContainsKey(center)) loaded.Add(center,BuildChunk(cx,cz));
            // Queue the closest tile edges first, including the opposite side of a seam.
            remove.Clear();
            foreach (var cell in wanted)
                if (!loaded.ContainsKey(cell)) remove.Add(cell);
            Vector3 p = PlayerController.StreamAt(player);
            while (remove.Count > 0)
            {
                int best=0;
                float nearest=float.PositiveInfinity;
                for (int i=0;i<remove.Count;i++)
                {
                    float dx=Mathf.Max(0,Mathf.Abs((remove[i].x+.5f)*CellSize-HalfWorld-p.x)-CellSize*.5f);
                    float dz=Mathf.Max(0,Mathf.Abs((remove[i].y+.5f)*CellSize-HalfWorld-p.z)-CellSize*.5f);
                    float d=dx*dx+dz*dz;
                    if (d<nearest) { nearest=d; best=i; }
                }
                pendingChunks.Enqueue(remove[best]);
                remove.RemoveAt(best);
            }
        }

        internal float VegetationHeight(float x, float z)
        {
            var key=new Vector2Int(WorldToCell(x),WorldToCell(z));
            if (!loaded.TryGetValue(key,out var cell)) return MeshHeight(x,z);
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

        // Canopy creation yields to collision streaming. Far terrain is already present.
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

                canopy.Build(transform,CellSize,key);
                done.Add(key);
                yield return null;
            }
        }

        internal static Vector2 SurfaceUv(float x,float z) =>
            new Vector2(Mathf.Min(64f,River.Distance(x,z)), Mathf.PerlinNoise((x+2400)*.013f,(z+2400)*.013f));

        // At tile boundaries the two triangulations have different neighbors.
        // Use the same central difference on both sides so sunlight does not reveal the seam.
        internal static void MatchEdges(Mesh mesh,Vector3[] vertices,Vector3 origin)
        {
            var normals = mesh.normals;
            const float d = CellSize/Segments;
            for (int i=0; i<vertices.Length; i++)
            {
                Vector3 p = vertices[i];
                if (p.x>0 && p.x<CellSize && p.z>0 && p.z<CellSize) continue;
                p += origin;
                normals[i] = new Vector3(NaturalHeight(p.x-d,p.z)-NaturalHeight(p.x+d,p.z),
                    2*d,NaturalHeight(p.x,p.z-d)-NaturalHeight(p.x,p.z+d)).normalized;
            }
            mesh.normals = normals;
        }

        IslandGrid preparing;
        sealed class IslandGrid
        {
            readonly Vector2Int key;
            readonly int segments;
            readonly Vector3 origin;
            readonly Vector3[] vertices;
            readonly Vector2[] uv;
            static readonly int[] full = Indices(Segments);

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

            int cursor;
            internal bool Sample(int budget)
            {
                float step = CellSize / segments;
                for (; cursor < vertices.Length && budget>0; cursor++,budget--)
                {
                    int x = cursor % (segments+1), z = cursor / (segments+1);
                    float wx = origin.x + x*step, wz = origin.z + z*step;
                    vertices[cursor] = new Vector3(x*step, VertexHeight(wx,wz,x,z,segments), z*step);
                    uv[cursor] = SurfaceUv(wx,wz);
                }
                return cursor==vertices.Length;
            }

            internal Chunk Publish(Transform parent, Material mat)
            {
                var mesh = new Mesh { name = "Island grid", vertices = vertices, uv = uv };
                mesh.triangles = full;
                mesh.RecalculateNormals();
                MatchEdges(mesh,vertices,origin);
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

        Chunk BuildChunk(int cellX, int cellZ, IslandGrid prepared=null)
        {
            using var markerScope = BuildChunkMarker.Auto();
            horizon.Show(new Vector2Int(cellX,cellZ),false);
            if (!ground) return BuildLegacyChunk(cellX,cellZ);
            var key = new Vector2Int(cellX,cellZ);
            var grid = prepared ?? new IslandGrid(key);
            grid.Sample(int.MaxValue);
            var chunk = grid.Publish(transform, ground);
            chunk.collider = chunk.gameObject.AddComponent<MeshCollider>();
            chunk.collider.sharedMesh = chunk.mesh;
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
            var pavedTriangles = new List<int>();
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

                    float h = HeightAt(wx, wz);
                    List<int> target = HeadlandSurvey.Paved(wx,wz) ? pavedTriangles : h < -.2f && River.Distance(wx,wz)>18f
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
            mesh.subMeshCount = 5;
            mesh.SetTriangles(grassTriangles, 0, false);
            mesh.SetTriangles(sandTriangles, 1, false);
            mesh.SetTriangles(rockTriangles, 2, false);
            mesh.SetTriangles(bankTriangles, 3, false);
            mesh.SetTriangles(pavedTriangles, 4, false);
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
            renderer.sharedMaterials = new[] { terrainMaterial, sandMaterial, rockMaterial, bankMaterial, asphalt };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            var solid = go.AddComponent<MeshCollider>();
            solid.sharedMesh = colliderMesh;
            terrain.Add(solid);

            return new Chunk { gameObject = go, mesh = mesh, colliderMesh = colliderMesh, vertices=vertices, collider=solid, surface=renderer };
        }

        public static float SampleHeight(float x, float z) => MeshHeight(x,z);

        static int SegmentsFor(int cx,int cz) => Segments;
        static float VertexHeight(float wx,float wz,int x,int z,int segments) => HeightAt(wx,wz);

        /// Sample the same cell-local vertices and stitched edges as BuildChunk and SetCut.
        public static float MeshHeight(float x, float z)
        {
            if (cuts.Count == 0) return NaturalHeight(x,z);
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

        static readonly List<PowerField.CastState> cuts=new List<PowerField.CastState>(8);
        const float CutRadius=24f;

        internal void SetCut(PowerField.CastState cut,bool add)
        {
            if(add) cuts.Add(cut);
            else if(!cuts.Remove(cut)) return;
            foreach(var pair in loaded)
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
                MatchEdges(cell.mesh,v,origin);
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
            float height = NaturalHeight(x,z);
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

        internal static float NaturalHeight(float x, float z) => HeadlandSurvey.Height(x,z);

        void OnDestroy()
        {
            foreach (var pair in loaded)
            {
                if (pair.Value.collider) terrain.Remove(pair.Value.collider);
                if (pair.Value.gameObject != null) Destroy(pair.Value.gameObject);
                if (pair.Value.mesh != null) Destroy(pair.Value.mesh);
                if (pair.Value.colliderMesh != null) Destroy(pair.Value.colliderMesh);
            }
            horizon?.Release();
            canopy?.Release();
            if (ground) Destroy(ground);
            cuts.Clear();
            loaded.Clear();
        }
    }
}
