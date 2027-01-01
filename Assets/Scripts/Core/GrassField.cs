using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Grass clumps in a small radius around the player, one combined mesh per 16 m cell.
    public sealed class GrassField : MonoBehaviour
    {
        const float CellSize = 16f;
        const float Spacing = 2.7f;

        readonly Dictionary<Vector2Int, GameObject> cells = new Dictionary<Vector2Int, GameObject>();
        readonly List<Vector2Int> pending = new List<Vector2Int>();
        readonly List<Vector2Int> stale = new List<Vector2Int>();
        // Reuse both cell placements and the 1023-instance submission buffer.
        sealed class Patch
        {
            internal readonly Matrix4x4[] transforms = new Matrix4x4[36];
            internal int count;
        }
        readonly Dictionary<Vector2Int, Patch> patches = new Dictionary<Vector2Int, Patch>(36);
        readonly Stack<Patch> unused = new Stack<Patch>(36);
        // Pool the two submissions separately. 28 cells * 36 clumps fit in one draw.
        const int PerDraw = 28*36;
        readonly Matrix4x4[] batch = new Matrix4x4[PerDraw];
        readonly Matrix4x4[] overflow = new Matrix4x4[PerDraw];
        Vector2 planCenter;
        float visibleRadius;
        bool nearDetail;
        Vector2 lastEye;
        System.Comparison<Vector2Int> compareCells;
        int FartherFirst(Vector2Int a, Vector2Int b) =>
            (Center(b)-planCenter).sqrMagnitude.CompareTo((Center(a)-planCenter).sqrMagnitude);
        readonly List<CombineInstance> parts = new List<CombineInstance>(40);
        bool instanced, changed;
        int batchSize;
        Mesh clump, gravel;
        Material gravelSurface;
        readonly Matrix4x4[] stones = new Matrix4x4[256];
        int stoneCount;

        // A chipped cap with a buried lower ring. Shared across all streamed patches.
        static Mesh GravelMesh()
        {
            const int sides = 7;
            var v = new Vector3[2*sides+1];
            var uv = new Vector2[v.Length];
            var colors = new Color32[v.Length];
            var indices = new int[sides*9];
            for (int i=0; i<sides; i++)
            {
                float a = i*Mathf.PI*2f/sides;
                var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)) * (i%2==0 ? .94f : .77f);
                v[i] = radial - Vector3.up*.55f;
                v[i+sides] = radial*.79f + Vector3.up*(.23f+.13f*(i%3));
                int j=(i+1)%sides, k=i*9;
                indices[k]=i; indices[k+1]=i+sides; indices[k+2]=j;
                indices[k+3]=j; indices[k+4]=i+sides; indices[k+5]=j+sides;
                indices[k+6]=i+sides; indices[k+7]=2*sides; indices[k+8]=j+sides;
            }
            v[2*sides] = new Vector3(.19f,.6f,-.08f);
            for (int i=0; i<v.Length; i++)
            {
                uv[i]=new Vector2(.5f+.48f*v[i].x,.5f+.48f*v[i].z);
                colors[i]=i<sides ? new Color32(135,124,112,255) : new Color32(255,237,210,255);
            }
            var mesh = new Mesh { name="Streamed gravel", vertices=v, uv=uv, colors32=colors, triangles=indices };
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
        Material material;
        Transform player;
        IslandTerrainStreamer terrain;
        internal void BindPlayer(PlayerController owner)
        {
            terrain = GetComponent<IslandTerrainStreamer>();
            player = owner ? owner.transform : null;
        }

        float nextPlan;

        void Start()
        {
            var shader = Resources.Load<Shader>("Shaders/ForestFoliage");
            var tex = Resources.Load<Texture2D>("Forest/sedges");
            clump = ModelLoader.Load("sedgeFan");
            if (shader == null || tex == null || clump == null) { enabled = false; return; }
            var up = new Vector3[clump.vertexCount];
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;   // light blades like the ground under them
            clump.normals = up;
            // Bake a bend mask before combining cells. Atlas V selects a row, not height.
            var positions = clump.vertices;
            var tint = clump.colors32;
            float invHeight = 1f / Mathf.Max(.001f, clump.bounds.size.y);
            for (int i = 0; i < positions.Length; i++)
                tint[i].a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(positions[i].y * invHeight));
            clump.colors32 = tint;
            material = new Material(shader) { name = "Grass" };
            material.SetTexture("_BaseMap", tex);
            material.SetFloat("_Cutoff", .35f);
            material.SetFloat("_Grass",1f);
            instanced = SystemInfo.supportsInstancing && shader.isSupported;
            material.enableInstancing = instanced;
            if (instanced)
            {
                for (int i = 0; i < 56; i++) unused.Push(new Patch());
                var stoneMap = Resources.Load<Texture2D>("Forest/slate");
                if (stoneMap)
                {
                    gravel = GravelMesh();
                    gravelSurface = new Material(shader) { name="Gravel", enableInstancing=true };
                    gravelSurface.SetTexture("_BaseMap",stoneMap);
                    gravelSurface.SetFloat("_Cutoff",0f);
                }
            }
        }

        void Update()
        {
            if (!player) return;
            Vector3 p = PlayerController.StreamAt(player);
            if (Time.unscaledTime >= nextPlan) { nextPlan = Time.unscaledTime + .25f; Plan(p); }
            double start = Time.realtimeSinceStartupAsDouble;
            double budget = Time.unscaledDeltaTime > .021f ? .00032 : .0007;
            while (pending.Count > 0 && Time.realtimeSinceStartupAsDouble - start < budget)
            {
                var key = pending[pending.Count - 1];
                pending.RemoveAt(pending.Count - 1);
                if (!cells.ContainsKey(key)) Build(key);
            }
            if (!instanced) return;
            var eye = CameraRig.I && CameraRig.I.cam ? CameraRig.I.cam.transform.position : p;
            var eyeXZ = new Vector2(eye.x,eye.z);
            if (changed || (lastEye-eyeXZ).sqrMagnitude >= 4f)
            {
                lastEye = eyeXZ;
                batchSize = stoneCount = 0;
                bool drawStones = gravel && visibleRadius > 4f && AdaptiveGraphics.KeepNearDetail;
                float rangeSq = visibleRadius*visibleRadius;
                float stoneRangeSq = Mathf.Min(400f, (visibleRadius-4f)*(visibleRadius-4f));
                foreach (var patch in patches.Values)
                {
                    // Prefetched clumps should not pay vertex/wind costs while still invisible.
                    for (int j = 0; j < patch.count; j++)
                    {
                        Matrix4x4 clumpPose = patch.transforms[j];
                        float dx = clumpPose.m03-eye.x, dz = clumpPose.m23-eye.z;
                        if (dx*dx+dz*dz > rangeSq) continue;
                        // Use the clump's sampled terrain anchor and heading. No extra
                        // height queries, objects or gameplay colliders in this pass.
                        if (drawStones && stoneCount < stones.Length && dx*dx+dz*dz < stoneRangeSq)
                        {
                            float radius = .105f * Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.36f*stoneRangeSq,stoneRangeSq,dx*dx+dz*dz));
                            var rock = clumpPose;
                            rock.m00 *= radius; rock.m20 *= radius;
                            rock.m11 *= radius;
                            rock.m02 *= radius*.68f; rock.m22 *= radius*.68f;
                            // Stay near the sampled point but avoid the centre of the blade tuft.
                            rock.m03 += rock.m00*.65f;
                            rock.m23 += rock.m20*.65f;
                            rock.m13 += .03f;
                            if (radius > .005f) stones[stoneCount++] = rock;
                        }
                        if (batchSize < PerDraw) batch[batchSize] = clumpPose;
                        else overflow[batchSize-PerDraw] = clumpPose;
                        batchSize++;
                    }
                }
                changed = false;
            }
            if (stoneCount > 0)
                Graphics.DrawMeshInstanced(gravel,0,gravelSurface,stones,stoneCount,null,ShadowCastingMode.Off,
                    true,gameObject.layer,null,LightProbeUsage.Off);
            if (batchSize != 0)
                Graphics.DrawMeshInstanced(clump,0,material,batch,Mathf.Min(batchSize,PerDraw),null,ShadowCastingMode.Off,
                    true,gameObject.layer,null,LightProbeUsage.Off);
            if (batchSize > PerDraw)
                Graphics.DrawMeshInstanced(clump,0,material,overflow,batchSize-PerDraw,null,ShadowCastingMode.Off,
                    true,gameObject.layer,null,LightProbeUsage.Off);
        }

        void Plan(Vector3 p)
        {
            int q = AdaptiveGraphics.ActiveQuality;
            if (instanced && CameraRig.I && CameraRig.I.cam)
            {
                Vector3 cameraPoint = CameraRig.I.cam.transform.position;
                // Don't let an airborne aircraft camera move streaming away from the character.
                if ((cameraPoint-p).sqrMagnitude < 144f) { p.x = cameraPoint.x; p.z = cameraPoint.z; }
            }
            float range = q >= 3 ? 34f : q == 2 ? 27f : q == 1 ? 18f : AdaptiveGraphics.KeepNearDetail ? 12f : 0f;
            if (range>0f && p.y>25f && p.y-IslandTerrainStreamer.MeshHeight(p.x,p.z)>25f) range=0f;
            if (visibleRadius != range + 4f || nearDetail != AdaptiveGraphics.KeepNearDetail) changed = true;
            nearDetail = AdaptiveGraphics.KeepNearDetail;
            visibleRadius = range + 4f;
            // Load the whole cell before its nearest corner reaches the visible radius.
            if (range > 0f && instanced) range += CellSize * .71f + 2f;
            var p2 = new Vector2(p.x, p.z);

            stale.Clear();
            foreach (var kv in cells)
                if (range <= 0f || (Center(kv.Key) - p2).magnitude > range + (instanced ? 5f : 10f)) stale.Add(kv.Key);
            foreach (var key in stale) Remove(key);

            pending.Clear();
            if (range <= 0f) return;
            int cx = Mathf.FloorToInt(p.x / CellSize), cz = Mathf.FloorToInt(p.z / CellSize);
            int r = Mathf.CeilToInt(range / CellSize);
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var key = new Vector2Int(cx + dx, cz + dz);
                    if (!cells.ContainsKey(key) && (Center(key) - p2).magnitude <= range) pending.Add(key);
                }
            planCenter = p2;
            if (compareCells == null) compareCells = FartherFirst;
            pending.Sort(compareCells);
        }

        static Vector2 Center(Vector2Int k) { return new Vector2((k.x + .5f) * CellSize, (k.y + .5f) * CellSize); }

        void Build(Vector2Int key)
        {
            parts.Clear();
            // Fall back to a combined cell on non-instancing hardware or when the batch is full.
            var patch = instanced && unused.Count > 0 && patches.Count < 2 * PerDraw / 36 ? unused.Pop() : null;
            if (patch != null) patch.count = 0;
            var rnd = new FoliageNoise(key.x * 92837111 ^ key.y * 689287499);
            var origin = new Vector3(key.x * CellSize, 0f, key.y * CellSize);
            int n = Mathf.RoundToInt(CellSize / Spacing);
            float step = CellSize / n;
            for (int gz = 0; gz < n; gz++)
                for (int gx = 0; gx < n; gx++)
                {
                    float x = origin.x + (gx + rnd.Next()) * step;
                    float z = origin.z + (gz + rnd.Next()) * step;
                    float size = .74f + rnd.Next() * .55f, yaw = rnd.Next() * 360f;
                    if (ForestField.HardSurface(x, z) || River.Distance(x, z) < 12f) continue;
                    float y = terrain ? terrain.VegetationHeight(x,z) : IslandTerrainStreamer.MeshHeight(x,z);
                    if (y < -.6f || y > 123f) continue;
                    float growth = Mathf.PerlinNoise(200f + x*.085f, 200f + z*.085f);
                    size *= Mathf.SmoothStep(.78f, 1.25f, Mathf.InverseLerp(.27f, .73f, growth));
                    if (patch != null)
                    {
                        patch.transforms[patch.count++] = Matrix4x4.TRS(new Vector3(x,y-.03f,z),
                            Quaternion.Euler(0f,yaw,0f),new Vector3(size*1.7f,size,size*1.7f));
                        continue;
                    }
                    parts.Add(new CombineInstance
                    {
                        mesh = clump,
                        transform = Matrix4x4.TRS(new Vector3(x, y - .03f, z) - origin, Quaternion.Euler(0f, yaw, 0f),
                            new Vector3(size * 1.7f, size, size * 1.7f))
                    });
                }

            if (patch != null)
            {
                if (patch.count > 0) { patches.Add(key,patch); changed = true; }
                else unused.Push(patch);
                cells[key] = null;
                return;
            }
            if (parts.Count == 0) { cells[key] = null; return; }
            var mesh = new Mesh { name = "Grass" };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.UploadMeshData(true);
            var go = new GameObject("GrassCell");
            go.transform.SetParent(transform, false);
            go.transform.position = origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            cells[key] = go;
        }

        void OnDestroy()
        {
            foreach (var go in cells.Values)
                if (go) Destroy(go.GetComponent<MeshFilter>().sharedMesh);
            if (gravel) Destroy(gravel);
            if (gravelSurface) Destroy(gravelSurface);
            if (material) Destroy(material);
            if (clump) Destroy(clump);
        }

        void Remove(Vector2Int key)
        {
            if (patches.TryGetValue(key, out var patch))
            {
                unused.Push(patch);
                patches.Remove(key);
                changed = true;
            }
            var go = cells[key];
            if (go != null) { Destroy(go.GetComponent<MeshFilter>().sharedMesh); Destroy(go); }
            cells.Remove(key);
        }
    }
}
