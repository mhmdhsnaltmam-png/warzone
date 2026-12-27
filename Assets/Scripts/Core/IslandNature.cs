using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// Island rocks (mossy boulder model): singles, clusters, rocks near the start and along the river.
    /// Rocks are placed on land, on moderate slopes, away from roads and districts.
    public static class IslandNature
    {
        // ===== Settings (tune here) =====
        const int ScatteredRocks = 160;        // lone rocks
        const int RockClusters = 14;           // groups of 3-6 rocks
        const bool RockColliders = true;
        const float HalfWorld = 1750f;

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

            var rockMeshes = new[] { ModelLoader.Load("rock") };
            var shader = Resources.Load<Shader>("Shaders/ForestFoliage");
            var albedo = Resources.Load<Texture2D>("Forest/rock_albedo");
            if (rockMeshes[0] == null || shader == null || albedo == null) return;
            var rockMat = new Material(shader) { name = "MossyRock", enableInstancing = true };
            rockMat.SetTexture("_BaseMap", albedo);
            rockMat.SetFloat("_Cutoff", 0f);
            var rockMats = new[] { rockMat };

            // rocks the player sees right away
            for (int i = 0, placed = 0; i < 600 && placed < 70; i++)
            {
                float x = ((float)rnd.NextDouble() * 2f - 1f) * 220f, z = ((float)rnd.NextDouble() * 2f - 1f) * 220f;
                if (ForestField.Blocked(x, z)) continue;
                PlaceRock(root, x, z, .35f + (float)rnd.NextDouble() * 1.1f, rockMeshes, rockMats, renderers, colliders);
                placed++;
            }

            // boulders along both river banks
            Vector2 side = Vector2.right;
            foreach (var p in River.Walk(13f, v => side = v))
            {
                if (Mathf.Abs(p.y) > 800f) continue;
                for (int k = -1; k <= 1; k += 2)
                {
                    var q = p + side * k * (9f + (float)rnd.NextDouble() * 6f);
                    float size = .3f + (float)rnd.NextDouble() * 1.2f;
                    if (River.Distance(q.x, q.y) < 8f || ForestField.HardSurface(q.x, q.y)) continue;
                    PlaceRock(root, q.x, q.y, size, rockMeshes, rockMats, renderers, colliders);
                }
            }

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

        // ---------- Rocks ----------
        static void PlaceRock(Transform root, float x, float z, float size, Mesh[] meshes, Material[] mats,
            List<Renderer> renderers, List<Collider> colliders)
        {
            float y = IslandTerrainStreamer.MeshHeight(x, z);
            if (y < -1.8f || y > 38f) return;
            var mesh = meshes[rnd.Next(meshes.Length)];
            var sc = new Vector3(size * (.9f + (float)rnd.NextDouble() * .4f),
                                 size * (.8f + (float)rnd.NextDouble() * .4f),
                                 size * (.9f + (float)rnd.NextDouble() * .4f));
            var go = new GameObject("Rock");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(x, y + sc.y * .4f, z);      // partly buried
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
            if (InAvoid(x, z) || River.Distance(x, z) < 14f || ForestField.InPlot(x, z, 4f)) return false;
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
