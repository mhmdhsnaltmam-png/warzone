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
        readonly List<CombineInstance> parts = new List<CombineInstance>(40);
        Mesh clump;
        Material material;
        Transform player;
        internal void BindPlayer(PlayerController owner)
        {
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
            var rnd = new System.Random(key.x * 92837111 ^ key.y * 689287499);
            var origin = new Vector3(key.x * CellSize, 0f, key.y * CellSize);
            int n = Mathf.RoundToInt(CellSize / Spacing);
            float step = CellSize / n;
            for (int gz = 0; gz < n; gz++)
                for (int gx = 0; gx < n; gx++)
                {
                    float x = origin.x + (gx + (float)rnd.NextDouble()) * step;
                    float z = origin.z + (gz + (float)rnd.NextDouble()) * step;
                    float size = .9f + (float)rnd.NextDouble() * .8f, yaw = (float)rnd.NextDouble() * 360f;
                    if (ForestField.HardSurface(x, z) || River.Distance(x, z) < 12f) continue;
                    float y = IslandTerrainStreamer.MeshHeight(x, z);
                    if (y < -.6f || y > 42f) continue;
                    parts.Add(new CombineInstance
                    {
                        mesh = clump,
                        transform = Matrix4x4.TRS(new Vector3(x, y - .03f, z) - origin, Quaternion.Euler(0f, yaw, 0f),
                            new Vector3(size * 1.7f, size, size * 1.7f))
                    });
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
            mr.receiveShadows = false;
            cells[key] = go;
        }

        void OnDestroy()
        {
            foreach (var go in cells.Values)
                if (go) Destroy(go.GetComponent<MeshFilter>().sharedMesh);
            if (material) Destroy(material);
        }

        void Remove(Vector2Int key)
        {
            var go = cells[key];
            if (go != null) { Destroy(go.GetComponent<MeshFilter>().sharedMesh); Destroy(go); }
            cells.Remove(key);
        }
    }
}
