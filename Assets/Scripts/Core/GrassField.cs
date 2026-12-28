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
        readonly Matrix4x4[] batch = new Matrix4x4[1023];
        readonly List<CombineInstance> parts = new List<CombineInstance>(40);
        bool instanced, changed;
        int batchSize;
        Mesh clump;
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
            var tex = Resources.Load<Texture2D>("Forest/grass_blades");
            clump = ModelLoader.Load("grass");
            if (shader == null || tex == null || clump == null) { enabled = false; return; }
            var up = new Vector3[clump.vertexCount];
            for (int i = 0; i < up.Length; i++) up[i] = Vector3.up;   // light blades like the ground under them
            clump.normals = up;
            material = new Material(shader) { name = "Grass" };
            material.SetTexture("_BaseMap", tex);
            material.SetFloat("_Cutoff", .35f);
            material.SetFloat("_Grass",1f);
            instanced = SystemInfo.supportsInstancing && shader.isSupported;
            material.enableInstancing = instanced;
            if (instanced)
                for (int i = 0; i < 36; i++) unused.Push(new Patch());
        }

        void Update()
        {
            if (!player) return;
            Vector3 p = player.position;
            if (Time.unscaledTime >= nextPlan) { nextPlan = Time.unscaledTime + .25f; Plan(p); }
            float start = Time.realtimeSinceStartup;
            while (pending.Count > 0 && Time.realtimeSinceStartup - start < .002f)
            {
                var key = pending[pending.Count - 1];
                pending.RemoveAt(pending.Count - 1);
                if (!cells.ContainsKey(key)) Build(key);
            }
            if (!instanced) return;
            if (changed)
            {
                batchSize = 0;
                foreach (var patch in patches.Values)
                {
                    System.Array.Copy(patch.transforms, 0, batch, batchSize, patch.count);
                    batchSize += patch.count;
                }
                changed = false;
            }
            if (batchSize != 0)
                Graphics.DrawMeshInstanced(clump,0,material,batch,batchSize,null,ShadowCastingMode.Off,
                    true,gameObject.layer,null,LightProbeUsage.Off);
        }

        void Plan(Vector3 p)
        {
            int q = AdaptiveGraphics.ActiveQuality;
            float range = q >= 3 ? 34f : q == 2 ? 27f : q == 1 ? 18f : 0f;
            if (range>0f && p.y>25f && p.y-IslandTerrainStreamer.MeshHeight(p.x,p.z)>25f) range=0f;
            var p2 = new Vector2(p.x, p.z);

            stale.Clear();
            foreach (var kv in cells)
                if (range <= 0f || (Center(kv.Key) - p2).magnitude > range + 10f) stale.Add(kv.Key);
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
        }

        static Vector2 Center(Vector2Int k) { return new Vector2((k.x + .5f) * CellSize, (k.y + .5f) * CellSize); }

        void Build(Vector2Int key)
        {
            parts.Clear();
            // Fall back to a combined cell on non-instancing hardware or when the batch is full.
            var patch = instanced && unused.Count > 0 && patches.Count < batch.Length / 36 ? unused.Pop() : null;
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
                    float size = .9f + rnd.Next() * .8f, yaw = rnd.Next() * 360f;
                    if (ForestField.HardSurface(x, z) || River.Distance(x, z) < 12f) continue;
                    float y = terrain ? terrain.VegetationHeight(x,z) : IslandTerrainStreamer.MeshHeight(x,z);
                    if (y < -.6f || y > 42f) continue;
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
