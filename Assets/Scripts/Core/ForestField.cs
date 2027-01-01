using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Dense forest over the whole island, streamed around the player in cells.
    /// Each cell is one combined mesh (one draw call): full trees nearby, crossed-card impostors far away.
    /// Reserve clearings at actual sites, not at every unused plot on the grid.
    public sealed class ForestField : MonoBehaviour
    {
        // ===== Forest layout (tune here) =====
        const float Spacing = 5.8f;            // metres between trees (smaller = denser)
        const float CellSize = 64f;
        const float SolidReach = ColliderRange + CellSize * .71f;
        const float ColliderRange = 48f;       // trunks are solid only close to the player
        struct Tree { public Vector3 pos; public float height, yaw; public bool pine; public Color32 tint; public int seed; }

        sealed class Trunks
        {
            internal readonly GameObject root = new GameObject("ForestTrunks");
            internal readonly List<CapsuleCollider> solids = new List<CapsuleCollider>(128);
        }
        readonly Stack<Trunks> trunks = new Stack<Trunks>(9);
        readonly Stack<Cell> shells = new Stack<Cell>(16);
        sealed class Cell { public GameObject go; public Trunks col; public Mesh mesh; public MeshRenderer renderer; public int lod;
            public Cell outgoing;
            public float transition;
        }

        static readonly int Blend = Shader.PropertyToID("_TreeBlend");
        static readonly int Range = Shader.PropertyToID("_TreeRange");
        readonly List<Cell> fading = new List<Cell>(16);
        MaterialPropertyBlock blendProperties;

        // Atlas rectangles (see Tools/art/headlands_art.py)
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


        Transform player;
        IslandTerrainStreamer terrain;
        internal void BindPlayer(PlayerController owner)
        {
            terrain = GetComponent<IslandTerrainStreamer>();
            player = owner ? owner.transform : null;
            pc = owner;
        }

        PlayerController pc;
        Material material;
        ForestMotes motes;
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
            var atlas = Resources.Load<Texture2D>("Forest/headland_atlas");
            if (shader == null || !shader.isSupported || atlas == null)
            {
                Debug.LogError("[Forest] missing shader or atlas; forest disabled.");
                enabled = false;
                return;
            }
            material = new Material(shader) { name = "ForestFoliage" };
            material.SetTexture("_BaseMap", atlas);
            blendProperties = new MaterialPropertyBlock();
            if (AdaptiveGraphics.HardwareCeiling >= 2) motes = new ForestMotes(transform);

            // Build only cells within collision reach synchronously. The sorted queue
            // streams the remaining near meshes under Update's time budget.
            Plan(player ? PlayerController.StreamAt(player) : new Vector3(0f, 0f, -10f));
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if ((Center(pending[i])-planCenter).sqrMagnitude >= SolidReach*SolidReach) break;
                if (wanted[pending[i]] != 0) continue;
                Build(pending[i]);
                pending.RemoveAt(i);
            }
        }

        internal bool SupportsSpawn(Vector3 p)
        {
            if (!enabled) return true;
            for (int x=-1; x<=1; x+=2)
                for (int z=-1; z<=1; z+=2)
                {
                    var key=new Vector2Int(Mathf.FloorToInt((p.x+x)/CellSize),Mathf.FloorToInt((p.z+z)/CellSize));
                    if (!cells.TryGetValue(key,out var c) || (c.go && c.col==null)) return false;
                }
            return true;
        }

        static readonly Unity.Profiling.ProfilerMarker BuildMarker = new Unity.Profiling.ProfilerMarker("WarZone.ForestField.Build");
        static readonly Unity.Profiling.ProfilerMarker ScatterMarker = new Unity.Profiling.ProfilerMarker("WarZone.ForestField.Scatter");
        static readonly Unity.Profiling.ProfilerMarker UpdateCollidersMarker = new Unity.Profiling.ProfilerMarker("WarZone.ForestField.UpdateColliders");

        void Update()
        {
            if (!player) return;

            Vector3 p = PlayerController.StreamAt(player);
            if (Time.unscaledTime >= nextPlan ||
                (new Vector2(p.x,p.z)-planCenter).sqrMagnitude > CellSize*CellSize*.25f) { nextPlan = Time.unscaledTime + .3f; Plan(p); }

            // Spread building over frames to avoid hitches.
            AdvanceBlends();
            double deadline = Time.realtimeSinceStartupAsDouble + (Time.unscaledDeltaTime>.021f ? .00065 : .00125);
            Vector2Int? lastBuilt = null;
            while (pending.Count > 0 && Time.realtimeSinceStartupAsDouble < deadline)
            {
                var key = pending[pending.Count - 1];
                pending.RemoveAt(pending.Count - 1);
                if (wanted.ContainsKey(key)) { Build(key); lastBuilt = key; }
            }

            UpdateColliders(p,lastBuilt);
        }

        // Both tree representations use the same transition interval, including under load.
        internal static float Reach(int tier) => tier >= 3 ? 430f : tier == 2 ? 340f : 260f;
        int lastTier = -1;
        bool nearShadows;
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
            float far = Reach(q);

            motes?.Plan(p,q,pc && pc.isActiveAndEnabled && pc.GroundedNow && !pc.Dropping);
            material.SetVector(Range, new Vector4(p.x,p.z,far-128f,far-52f));
            if (lastTier != q || nearShadows != AdaptiveGraphics.CastNearTreeShadows)
            {
                nearShadows = AdaptiveGraphics.CastNearTreeShadows;
                lastTier = q;
                foreach (var cell in cells.Values)
                    if (cell.renderer && cell.lod == 0)
                        cell.renderer.shadowCastingMode = nearShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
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

        void BlendCell(Cell cell, float value)
        {
            blendProperties.SetFloat(Blend, value);
            cell.renderer.SetPropertyBlock(blendProperties);
        }

        void AdvanceBlends()
        {
            for (int i = fading.Count-1; i >= 0; i--)
            {
                var cell = fading[i];
                cell.transition += Time.deltaTime / .36f;
                if (cell.transition >= 1)
                {
                    cell.renderer.SetPropertyBlock(null);
                    Release(cell.outgoing);
                    cell.outgoing = null;
                    fading.RemoveAt(i);
                    continue;
                }
                BlendCell(cell, cell.transition);
                BlendCell(cell.outgoing, -1f-cell.transition);
            }
        }

        void RetireTrunks(Cell cell)
        {
            var group=cell.col;
            if (group==null) return;
            cell.col=null;
            group.root.SetActive(false);
            if (trunks.Count>=9) { Destroy(group.root); return; }
            group.root.transform.SetParent(transform,false);
            trunks.Push(group);
        }

        void Release(Cell cell)
        {
            if (cell == null) return;
            RetireTrunks(cell);
            cell.outgoing=null;
            cell.transition=0;
            // Only the small, frequently streamed billboards retain writable vertex buffers.
            if (cell.go && cell.renderer && cell.mesh && cell.mesh.isReadable && shells.Count<16)
            {
                cell.go.SetActive(false);
                cell.renderer.SetPropertyBlock(null);
                cell.mesh.Clear();
                shells.Push(cell);
                return;
            }
            if (cell.mesh) Destroy(cell.mesh);
            if (cell.go) { cell.go.SetActive(false); Destroy(cell.go); }
        }

        void Remove(Vector2Int key)
        {
            var c = cells[key];
            if (c.outgoing != null) { fading.Remove(c); Release(c.outgoing); }
            Release(c);
            cells.Remove(key);
        }

        // ---------- Which trees stand where ----------
        public static Vector4[] Roads => HeadlandRoutes.Roads;
        public static bool HardSurface(float x,float z) => (HeadlandSurvey.Cover(x,z) & 128)==0;
        public static bool Blocked(float x,float z) => (HeadlandSurvey.Cover(x,z) & 127)==0;
        internal static bool Grows(float x,float z,float draw) =>
            draw*127f < (HeadlandSurvey.Cover(x,z)&127);

        readonly TreeScatterSequence scatterSequence = new TreeScatterSequence();

        // Share the stand boundaries across the two independently sampled forest grids.
        internal static bool IsPine(float x, float z, float y, float kind) =>
            y > 76f || Mathf.PerlinNoise(x*.008f+43f,z*.008f+9f)+(kind-.5f)*.39f+y*.002f > .64f;

        internal static float Stature(bool pine,float size,float y) =>
            (pine ? 9f+size*14f : 7f+size*10f)*Mathf.Lerp(1f,.63f,Mathf.InverseLerp(85f,150f,y));

        void Scatter(Vector2Int key)
        {
            using var markerScope = ScatterMarker.Auto();
            trees.Clear();
            var rnd = scatterSequence;
            rnd.Reset(unchecked(key.x * 73856093 ^ key.y * 19349663 ^ 4099));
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
                    if (!Grows(x,z,(seed & 1023)/1024f)) continue;
                    if(powerField && powerField.Cleared(x,z)) continue;
                    if(Fleet.ClearOfTrees(x,z)) continue;
                    float y = terrain ? terrain.VegetationHeight(x,z) : IslandTerrainStreamer.MeshHeight(x,z);
                    if (y < -.3f || y > 150f) continue;
                    // pines and broadleaf trees grow in patches
                    bool pine = IsPine(x,z,y,kind);
                    byte v = (byte)(205 + shadeK * 50f);
                    float warm = pine ? 0f : Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.51f,.74f,
                        Mathf.PerlinNoise(17f+x*.004f,31f+z*.004f)));
                    byte red = (byte)Mathf.Min(255f,v - (seed & 15) + warm*48f);
                    byte green = (byte)(v-warm*38f);
                    byte blue = (byte)(v - ((seed >> 4) & 23) - warm*84f);
                    trees.Add(new Tree
                    {
                        pos = new Vector3(x, y - .1f, z),
                        height = Stature(pine,size,y),
                        yaw = yaw, pine = pine, seed = seed,
                        tint = new Color32(red, green, blue, 255)
                    });
                }
        }

        // ---------- Mesh building ----------
        void Build(Vector2Int key)
        {
            using var markerScope = BuildMarker.Auto();
            int lod = wanted[key];
            Scatter(key);
            if (cells.TryGetValue(key, out var old) && (old.lod < 0 || !old.renderer || trees.Count == 0))
            {
                Remove(key);
                old = null;
            }
            var cell = lod==1 && trees.Count!=0 && shells.Count>0 ? shells.Pop() : new Cell();
            cell.lod=lod;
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
                if (lod==0 && lastTier>=2 && (t.seed & 3)==0) Understory(t);
            }

            var mesh = cell.mesh ? cell.mesh : new Mesh { name = "Forest cell" };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = cell.go;
            if (!go)
            {
                go = new GameObject(mesh.name);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                cell.renderer = go.AddComponent<MeshRenderer>();
                cell.renderer.sharedMaterial = material;
            }
            go.transform.position = origin;
            go.SetActive(true);
            var mr = cell.renderer;
            mr.shadowCastingMode = lod == 0 && nearShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            cell.go = go;
            cell.mesh = mesh;
            mesh.UploadMeshData(lod == 0);
            if (old != null)
            {
                if (old.outgoing != null)
                {
                    fading.Remove(old);
                    Release(old.outgoing);
                    old.outgoing = null;
                }
                // Both LODs use the exact same scatter. Only one set of trunk colliders may exist.
                if (old.col!=null)
                {
                    cell.col = old.col;
                    cell.col.root.transform.SetParent(go.transform, false);
                    old.col = null;
                }
                old.renderer.shadowCastingMode = ShadowCastingMode.Off;
                cell.outgoing = old;
                BlendCell(old, -1f);
                BlendCell(cell, 0f);
                fading.Add(cell);
            }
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

        // Tapered stems with independent axes. Shared atlas seam duplicated once per ring.
        void Stem(Vector3 start, Vector3 end,float r,float tip,int sides,bool flare)
        {
            var axis=(end-start).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.z)>.92f ? Vector3.right : Vector3.forward).normalized;
            var v=Vector3.Cross(u,axis);
            int first=verts.Count;
            int rings=flare ? 3 : 2;
            for (int j=0;j<=sides;j++)
            {
                float phase=j*Mathf.PI*2f/sides;
                Vector3 radial=u*Mathf.Cos(phase)+v*Mathf.Sin(phase);
                for(int k=0;k<rings;k++)
                {
                    float t=k==0 ? 0f : k==rings-1 ? 1f : .16f;
                    float radius=Mathf.Lerp(r,tip,t)*(flare && k==0 ? (j%2==0 ? 1.7f : 1.22f) : 1f);
                    verts.Add(Vector3.Lerp(start,end,t)+radial*radius);
                    normals.Add((radial+axis*.06f).normalized);
                    uvs.Add(new Vector2(BarkUv.xMin+BarkUv.width*j/sides,BarkUv.yMin+BarkUv.height*t));
                    colors.Add(new Color32(243,233,218,255));
                    if(j==0 || k==0) continue;
                    int b=first+j*rings+k;
                    tris.Add(b-rings-1); tris.Add(b-rings); tris.Add(b-1);
                    tris.Add(b-1); tris.Add(b-rings); tris.Add(b);
                }
            }
        }

        void Pine(Tree t)
        {
            var rand=new FoliageNoise(t.seed);
            float h=t.height, baseY=.22f+.28f*rand.Next();
            var lean=Quaternion.Euler(0,t.yaw,0)*Vector3.forward*(h*.043f*rand.Next());
            var top=t.pos+Vector3.up*h+lean;
            Stem(t.pos-Vector3.up*(h*.04f),top,.022f*h,.003f*h,6,true);
            // Spiral whorls with folded distal sprays instead of stacked radial cones.
            int count=25+(t.seed&7);
            for(int j=0;j<count;j++)
            {
                float f=(j+rand.Next()*.6f)/count;
                float a=t.yaw*Mathf.Deg2Rad+j*2.39996f+rand.Next()*.38f;
                var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float len=h*(.24f-.185f*f)*(.8f+.37f*rand.Next());
                var root=Vector3.Lerp(t.pos,top,Mathf.Lerp(baseY,.99f,f));
                var side=Vector3.Cross(dir,Vector3.up)*len*.45f;
                var mid=root+dir*len*.58f-Vector3.up*len*(.13f+.23f*rand.Next());
                var end=mid+dir*len*.48f+Vector3.up*len*(f*.52f-.09f);
                var n=(Vector3.up+dir*.6f).normalized;
                var uv=BranchUv;uv.width*=.55f;
                Quad(root-side,root+side,mid+side,mid-side,n,uv,t.tint);
                uv.x+=uv.width;uv.width=BranchUv.width*.45f;
                Quad(mid-side,mid+side,end+side*.82f,end-side*.82f,n,uv,t.tint);
            }
        }

        void Broadleaf(Tree t)
        {
            float h=t.height;
            var rand=new FoliageNoise(t.seed);
            float fork=.29f+.23f*rand.Next();
            var axis=Quaternion.Euler(0,t.yaw,0)*Vector3.forward;
            var split=t.pos+Vector3.up*(h*fork)+axis*(h*.037f);
            Stem(t.pos-Vector3.up*(h*.048f),split,h*.024f,h*.016f,6,true);
            int arms=4+(t.seed&1);
            for (int i=0;i<arms;i++)
            {
                float a=t.yaw*Mathf.Deg2Rad+6.283185f*i/arms+rand.Next()*.5f;
                Vector3 dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Vector3 branch=split+dir*h*(.09f+rand.Next()*.105f)+
                    Vector3.up*h*((i==0 ? .83f : .59f+rand.Next()*.17f)-fork);
                Stem(split-Vector3.up*h*.018f,branch,h*.011f,h*.003f,4,false);
                // Individual crowns have a high cap and four leaning foliage sprays.
                for(int j=0;j<5;j++)
                {
                    float az=a+1.57f*j;
                    var radial=new Vector3(Mathf.Cos(az),0,Mathf.Sin(az));
                    var centre=branch+(j==4 ? Vector3.up*.083f : radial*.071f)*h;
                    var normal=(Vector3.up*(j==4 ? 1f : .2f+rand.Next()*.53f)+radial*(j==4 ? .15f : 1f)).normalized;
                    var side=Vector3.Cross(normal,Vector3.up).normalized*h*(.119f+rand.Next()*.064f);
                    var up=Vector3.Cross(side,normal);
                    Quad(centre-side-up,centre-side+up,centre+side+up,centre+side-up,normal,LeafUv,t.tint);
                }
            }
        }

        // Two to four low leaf clusters in the shade beneath a subset of real trunks.
        void Understory(Tree t)
        {
            var rnd = new FoliageNoise(t.seed ^ 1837);
            float yaw=t.yaw*Mathf.Deg2Rad;
            int leaves=2+(t.seed>>4 & 1)+(t.seed>>5 & 1);
            for (int i=0;i<leaves;i++)
            {
                yaw+=1.8f+.45f*rnd.Next();
                Vector3 outwards=new Vector3(Mathf.Cos(yaw),0f,Mathf.Sin(yaw));
                Vector3 side=Vector3.Cross(Vector3.up,outwards)*(.21f+.23f*rnd.Next());
                Vector3 root=t.pos+outwards*.31f;
                Vector3 tip=root+outwards*(.38f+.35f*rnd.Next())+Vector3.up*(.42f+.39f*rnd.Next());
                Quad(root-side,tip-side,tip+side,root+side,(Vector3.up+outwards*.45f).normalized,
                    LeafUv,new Color32(158,185,133,255));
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
        void UpdateColliders(Vector3 p, Vector2Int? lastBuilt)
        {
            using var markerScope = UpdateCollidersMarker.Auto();
            // Death alone should not tear down and rebuild the entire nearby ring.
            // Always prioritise contact distance. Stagger outer groups on approach.
            bool builtOuter=false;
            var p2 = new Vector2(p.x, p.z);
            foreach (var kv in cells)
            {
                var cell = kv.Value;
                float distanceSq = (Center(kv.Key) - p2).sqrMagnitude;
                bool want = distanceSq < SolidReach * SolidReach;
                if (want && cell.col == null && cell.go != null)
                {
                    if (distanceSq > ColliderRange * ColliderRange)
                    {
                        if (builtOuter) continue;
                        builtOuter=true;
                    }
                    // Build leaves exactly its own tree list in scratch. Reuse only
                    // for the first matching collider request in this same Update.
                    if (!lastBuilt.HasValue || lastBuilt.Value != kv.Key) Scatter(kv.Key);
                    lastBuilt = null;
                    var group = trunks.Count>0 ? trunks.Pop() : new Trunks();
                    cell.col = group;
                    group.root.SetActive(false);
                    group.root.transform.SetParent(cell.go.transform, false);
                    var origin = cell.go.transform.position;
                    for (int i = 0; i < trees.Count; i++)
                    {
                        if (i==group.solids.Count) group.solids.Add(group.root.AddComponent<CapsuleCollider>());
                        var c = group.solids[i];
                        c.enabled=true;
                        c.radius = trees[i].height * (trees[i].pine ? .022f : .024f) + .08f;
                        c.height = trees[i].height * .6f;
                        c.center = trees[i].pos - origin + Vector3.up * (c.height * .5f);
                    }
                    for (int i=trees.Count;i<group.solids.Count;i++) group.solids[i].enabled=false;
                    group.root.SetActive(true);
                }
                else if (distanceSq > (SolidReach+6f)*(SolidReach+6f)) RetireTrunks(cell);
            }
        }

        void OnDestroy()
        {
            foreach (var cell in fading) Release(cell.outgoing);
            foreach (var kv in cells) if (kv.Value.mesh != null) Destroy(kv.Value.mesh);
            foreach (var shell in shells) if (shell.mesh) Destroy(shell.mesh);
            if (material != null) Destroy(material);
        }
    }
}
