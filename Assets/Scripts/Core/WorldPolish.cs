using UnityEngine;

namespace WarZone
{
    /// يُطبَّق تلقائياً بعد بناء العالم: سماء زرقاء + ضباب سماوي + عشب للأرض + غابات + الطائرة القابلة للقيادة.
    public sealed class WorldPolish : MonoBehaviour
    {
        bool applied, groundPatched;
        float nextGround;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindFirstObjectByType<WorldPolish>() != null) return;
            new GameObject("WorldPolish").AddComponent<WorldPolish>();
        }

        void Update()
        {
            if (!applied)
            {
                var root = GameObject.Find("WarZoneRoot");
                if (root == null || GameObject.Find("Player") == null || Camera.main == null) return;
                Apply(root.transform);
                applied = true;
            }
            if (!groundPatched && Time.unscaledTime >= nextGround)
            {
                nextGround = Time.unscaledTime + .5f;
                groundPatched = PatchGround();
            }
        }

        void Apply(Transform root)
        {
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = SkyDome.Horizon;
            if (cam.farClipPlane < 900f) cam.farClipPlane = 900f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = .0018f;
            RenderSettings.fogColor = new Color(.72f, .81f, .90f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.52f, .62f, .78f);
            RenderSettings.ambientEquatorColor = new Color(.46f, .50f, .50f);
            RenderSettings.ambientGroundColor = new Color(.28f, .27f, .22f);

            SkyDome.Create(root);
            if (root.GetComponent<TreeField>() == null) root.gameObject.AddComponent<TreeField>();

            // الطائرة: مركونة جنوب ساحة البداية على أرض مستوية
            float py = IslandTerrainStreamer.SampleHeight(0f, -50f);
            PlaneFlight.Create(root, new Vector3(0f, py, -50f), 0f);
        }

        // عشب متكرر بدل لون الأرض البيج المسطّح
        bool PatchGround()
        {
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.name.StartsWith("IslandCell")) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0 || mats[0] == null) continue;
                var m = mats[0];
                var tex = GrassTexture();
                m.mainTexture = tex;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                var tint = new Color(.95f, 1f, .92f);
                m.color = tint;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
                return true;
            }
            return false;
        }

        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + s * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535f;
            }
        }

        static float Tile(float u, float v, int L, int seed)
        {
            float fx = u * L, fy = v * L;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
            int x1 = (x0 + 1) % L, y1 = (y0 + 1) % L;
            x0 %= L; y0 %= L;
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        static Texture2D grass;
        static Texture2D GrassTexture()
        {
            if (grass != null) return grass;
            const int N = 128;
            var px = new Color32[N * N];
            Color dark = new Color(.15f, .29f, .10f), light = new Color(.31f, .47f, .17f), dry = new Color(.46f, .42f, .22f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    float n = .5f * Tile(u, v, 4, 1) + .3f * Tile(u, v, 16, 2) + .2f * Tile(u, v, 64, 3);
                    Color c = Color.Lerp(dark, light, n);
                    float patch = Mathf.Clamp01((Tile(u, v, 6, 9) - .68f) / .2f) * .4f;
                    c = Color.Lerp(c, dry, patch);
                    c.a = 1f;
                    px[y * N + x] = c;
                }
            grass = new Texture2D(N, N, TextureFormat.RGBA32, true);
            grass.wrapMode = TextureWrapMode.Repeat;
            grass.filterMode = FilterMode.Bilinear;
            grass.anisoLevel = 2;
            grass.SetPixels32(px);
            grass.Apply(true, false);
            return grass;
        }
    }
}
