using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// Island trees and rocks: clustered forests + scattered singles + rock clusters.
    /// Tree trunks and rocks have colliders so players can take cover behind them.
    /// Everything is placed away from roads and districts, on land, on gentle slopes.
    public static class IslandNature
    {
        // ===== Settings (tune here) =====
        const int ForestCount = 16;            // number of forest clusters
        const int TreesPerForestMin = 22;
        const int TreesPerForestMax = 42;
        const int ScatteredTrees = 90;         // lone trees outside forests
        const int ScatteredRocks = 70;         // lone rocks
        const int RockClusters = 14;           // groups of 3-6 rocks
        const bool TreeColliders = true;       // set false if enemies get stuck on trunks
        const bool RockColliders = true;
        const float HalfWorld = 1750f;
        const float TreeSpacing = 4.5f;

        static System.Random rnd;
        static List<Vector4> roads;            // (ax, az, bx, bz)
        static List<Vector3> avoid;            // (cx, cz, radius)

        public static void Build(Transform parent, List<Renderer> renderers, List<Collider> colliders,
            List<Vector4> roadSegments, List<Vector3> avoidZones)
        {
            roads = roadSegments; avoid = avoidZones;
            rnd = new System.Random(2412);
            var root = new GameObject("IslandNature").transform;
            root.SetParent(parent, false);

            var leafA = Gfx.Mat(new Color(.13f, .29f, .13f), .04f);
            var leafB = Gfx.Mat(new Color(.20f, .36f, .16f), .04f);
            bool kit = KitModels.Available("Buildings", "tree_large");
            var placed = new List<Vector2>();
            int idx = 0;

            // 0) أشجار حول ساحة البداية حتى تُرى من أول لحظة (المنطقة مستوية فلا تصلها الغابات أدناه)
            int near = 0;
            for (int tries = 0; near < 110 && tries < 1500; tries++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float r = 42f + (float)rnd.NextDouble() * 230f;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                if (!ClearNearStart(x, z)) continue;
                if (PlaceTree(root, x, z, placed, kit, idx, leafA, leafB, renderers, colliders, true)) { near++; idx++; }
            }

            // 1) Forest clusters
            for (int f = 0; f < ForestCount; f++)
            {
                Vector2 c;
                if (!FindSpot(out c, 3f, 34f, .45f, 45f)) continue;
                float radius = 40f + (float)rnd.NextDouble() * 70f;
                int want = rnd.Next(TreesPerForestMin, TreesPerForestMax + 1);
                int ok = 0;
                for (int tries = 0; ok < want && tries < want * 6; tries++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float r = Mathf.Sqrt((float)rnd.NextDouble()) * radius;
                    float x = c.x + Mathf.Cos(a) * r, z = c.y + Mathf.Sin(a) * r;
                    if (PlaceTree(root, x, z, placed, kit, idx, leafA, leafB, renderers, colliders)) { ok++; idx++; }
                }
            }

            // 2) Scattered lone trees
            for (int i = 0; i < ScatteredTrees; i++)
            {
                Vector2 p;
                if (!FindSpot(out p, 1.5f, 40f, .6f, 14f)) continue;
                if (PlaceTree(root, p.x, p.y, placed, kit, idx, leafA, leafB, renderers, colliders)) idx++;
            }

            // 3) Rocks: a few irregular low-poly shapes, reused with random scale/rotation
            var rockMeshes = new Mesh[5];
            for (int i = 0; i < rockMeshes.Length; i++) rockMeshes[i] = MakeRock(900 + i * 37);
            var rockMats = new[]
            {
                Gfx.Mat(new Color(.34f, .35f, .33f), .06f),
                Gfx.Mat(new Color(.42f, .40f, .36f), .06f),
                Gfx.Mat(new Color(.28f, .29f, .29f), .06f)
            };

            for (int i = 0; i < ScatteredRocks; i++)
            {
                Vector2 p;
                if (!FindSpot(out p, .8f, 38f, 1.4f, 10f)) continue;
                PlaceRock(root, p.x, p.y, 1.4f + (float)rnd.NextDouble() * 3.6f, rockMeshes, rockMats, renderers, colliders);
            }
            for (int k = 0; k < RockClusters; k++)
            {
                Vector2 c;
                if (!FindSpot(out c, .8f, 38f, 1.0f, 12f)) continue;
                int n = rnd.Next(3, 7);
                for (int j = 0; j < n; j++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float r = (float)rnd.NextDouble() * 12f;
                    float x = c.x + Mathf.Cos(a) * r, z = c.y + Mathf.Sin(a) * r;
                    if (NearRoad(x, z, 10f) || InAvoid(x, z)) continue;
                    PlaceRock(root, x, z, 1.2f + (float)rnd.NextDouble() * 4.2f, rockMeshes, rockMats, renderers, colliders);
                }
            }
        }

        // ---------- Trees ----------
        static bool PlaceTree(Transform root, float x, float z, List<Vector2> placed, bool kit, int idx,
            Material leafA, Material leafB, List<Renderer> renderers, List<Collider> colliders, bool nearStart = false)
        {
            if (!nearStart && !Valid(x, z, 1.5f, 40f, .6f, 14f)) return false;
            for (int i = 0; i < placed.Count; i++)
            {
                float dx = placed[i].x - x, dz = placed[i].y - z;
                if (dx * dx + dz * dz < TreeSpacing * TreeSpacing) return false;
            }
            float y = IslandTerrainStreamer.SampleHeight(x, z);
            float size = (2.4f + (float)rnd.NextDouble() * 2.2f) * 2.2f;      // crown width in metres
            float yaw = (float)rnd.NextDouble() * 360f;

            GameObject t = null;
            if (kit)
                t = KitModels.Spawn("Buildings", idx % 3 == 0 ? "tree_small" : "tree_large", size, root,
                    new Vector3(x, y, z), yaw, false);

            if (t != null)
            {
                renderers.AddRange(t.GetComponentsInChildren<Renderer>(true));
                if (TreeColliders) AddTrunk(t, colliders);
            }
            else
            {
                float s = size * .45f;
                var tree = new GameObject("IslandTree").transform;
                tree.SetParent(root, false);
                tree.position = new Vector3(x, y, z);
                Gfx.Prim(PrimitiveType.Cylinder, tree, new Vector3(0, s * .62f, 0),
                    new Vector3(.22f, s * .62f, .22f), new Color(.25f, .16f, .09f), TreeColliders);
                var crown = Gfx.Prim(PrimitiveType.Sphere, tree, new Vector3(0, s * 1.55f, 0),
                    new Vector3(s * 1.05f, s * 1.35f, s * 1.05f),
                    idx % 2 == 0 ? new Color(.13f, .29f, .13f) : new Color(.20f, .36f, .16f), false);
                crown.GetComponent<Renderer>().sharedMaterial = idx % 2 == 0 ? leafA : leafB;
                renderers.AddRange(tree.GetComponentsInChildren<Renderer>(true));
                colliders.AddRange(tree.GetComponentsInChildren<Collider>(true));
            }
            placed.Add(new Vector2(x, z));
            return true;
        }

        /// بعيداً عن الطرق والمباني وممر إقلاع الطائرة.
        static bool ClearNearStart(float x, float z)
        {
            if (NearRoad(x, z, 12f)) return false;
            if (Mathf.Abs(x) < 26f && z < -15f) return false;                 // ممر الإقلاع
            foreach (float rc in GameBootstrap.RoadCoords)
                if (Mathf.Abs(x - rc) < 11f || Mathf.Abs(z - rc) < 11f) return false;
            foreach (var b in GameBootstrap.Layout)
            {
                float dx = x - b.x, dz = z - b.z, keep = b.size * .6f + 8f;
                if (dx * dx + dz * dz < keep * keep) return false;
            }
            float tx = x + 120f, tz = z - 120f, hx = x - 120f, hz = z + 120f;   // الحلبة ومبنى HK
            return tx * tx + tz * tz > 34f * 34f && hx * hx + hz * hz > 30f * 30f;
        }

        static void AddTrunk(GameObject tree, List<Collider> colliders)
        {
            var r = tree.GetComponentInChildren<Renderer>();
            if (r == null) return;
            Bounds b = r.bounds;
            float rad = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * .05f, .22f, .55f);
            var cap = tree.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = rad;
            cap.height = Mathf.Max(b.size.y * .9f, rad * 2.5f);
            cap.center = new Vector3(0f, cap.height * .5f, 0f);
            colliders.Add(cap);
        }

        // ---------- Rocks ----------
        static void PlaceRock(Transform root, float x, float z, float size, Mesh[] meshes, Material[] mats,
            List<Renderer> renderers, List<Collider> colliders)
        {
            float y = IslandTerrainStreamer.SampleHeight(x, z);
            if (y < .8f || y > 38f) return;
            var mesh = meshes[rnd.Next(meshes.Length)];
            var sc = new Vector3(size * (1.1f + (float)rnd.NextDouble() * .5f),
                                 size * (.7f + (float)rnd.NextDouble() * .5f),
                                 size * (1.0f + (float)rnd.NextDouble() * .5f));
            var go = new GameObject("Rock");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(x, y + sc.y * .36f, z);      // partly buried
            go.transform.rotation = Quaternion.Euler((float)rnd.NextDouble() * 12f - 6f,
                (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 12f - 6f);
            go.transform.localScale = sc;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats[rnd.Next(mats.Length)];
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderers.Add(mr);
            if (RockColliders)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
                colliders.Add(mc);
            }
        }

        /// Low-poly flat-shaded rock: a flattened, randomly bumped sphere (about 60 triangles).
        static Mesh MakeRock(int seed)
        {
            var r = new System.Random(seed);
            const int seg = 8, ring = 4;
            var g = new Vector3[ring + 1, seg];
            for (int i = 0; i <= ring; i++)
            {
                float lat = Mathf.Lerp(-90f, 90f, i / (float)ring) * Mathf.Deg2Rad;
                for (int s = 0; s < seg; s++)
                {
                    float lon = s / (float)seg * Mathf.PI * 2f;
                    float rad = (i == 0 || i == ring) ? .85f : .75f + (float)r.NextDouble() * .5f;
                    var d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    g[i, s] = new Vector3(d.x * rad, d.y * rad * .7f, d.z * rad);
                }
            }
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i < ring; i++)
                for (int s = 0; s < seg; s++)
                {
                    int s1 = (s + 1) % seg;
                    Vector3 a = g[i, s], b = g[i + 1, s], c = g[i + 1, s1], d2 = g[i, s1];
                    AddTri(verts, tris, a, b, c);
                    AddTri(verts, tris, a, c, d2);
                }
            var mesh = new Mesh { name = "Rock" + seed };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void AddTri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-8f) return;                         // degenerate (at the poles)
            if (Vector3.Dot(n, a + b + c) < 0f) { Vector3 tmp = b; b = c; c = tmp; }   // face outward
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        // ---------- Placement helpers ----------
        static bool FindSpot(out Vector2 p, float minY, float maxY, float maxSlope, float roadClear)
        {
            for (int i = 0; i < 80; i++)
            {
                float x = ((float)rnd.NextDouble() * 2f - 1f) * (HalfWorld - 120f);
                float z = ((float)rnd.NextDouble() * 2f - 1f) * (HalfWorld - 120f);
                if (Valid(x, z, minY, maxY, maxSlope, roadClear)) { p = new Vector2(x, z); return true; }
            }
            p = Vector2.zero;
            return false;
        }

        static bool Valid(float x, float z, float minY, float maxY, float maxSlope, float roadClear)
        {
            float y = IslandTerrainStreamer.SampleHeight(x, z);
            if (y < minY || y > maxY) return false;
            if (Slope(x, z) > maxSlope) return false;
            if (InAvoid(x, z)) return false;
            if (NearRoad(x, z, roadClear)) return false;
            return true;
        }

        static float Slope(float x, float z)
        {
            float h0 = IslandTerrainStreamer.SampleHeight(x, z);
            float hx = IslandTerrainStreamer.SampleHeight(x + 4f, z);
            float hz = IslandTerrainStreamer.SampleHeight(x, z + 4f);
            return Mathf.Max(Mathf.Abs(hx - h0), Mathf.Abs(hz - h0)) / 4f;
        }

        static bool InAvoid(float x, float z)
        {
            for (int i = 0; i < avoid.Count; i++)
            {
                float dx = x - avoid[i].x, dz = z - avoid[i].y;
                if (dx * dx + dz * dz < avoid[i].z * avoid[i].z) return true;
            }
            return false;
        }

        static bool NearRoad(float x, float z, float clear)
        {
            for (int i = 0; i < roads.Count; i++)
            {
                Vector4 s = roads[i];
                float abx = s.z - s.x, abz = s.w - s.y;
                float len2 = abx * abx + abz * abz;
                float t = len2 < .0001f ? 0f : Mathf.Clamp01(((x - s.x) * abx + (z - s.y) * abz) / len2);
                float px = s.x + abx * t - x, pz = s.y + abz * t - z;
                if (px * px + pz * pz < clear * clear) return true;
            }
            return false;
        }
    }
}
