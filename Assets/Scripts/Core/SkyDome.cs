using UnityEngine;

namespace WarZone
{
    [DefaultExecutionOrder(1000)]
    public sealed class SkyDome : MonoBehaviour
    {
        public static readonly Color Horizon = new Color(.76f, .84f, .91f);
        static readonly Color Zenith = new Color(.16f, .40f, .72f);
        Transform viewer;
        Mesh sphere;
        Material sky;
        Texture2D clouds;

        public static void Create(Transform parent, Camera camera, Light sun)
        {
            if (camera == null || sun == null) return;
            var g = new GameObject("SkyDome");
            g.transform.SetParent(parent, false);
            var dome = g.AddComponent<SkyDome>();
            dome.viewer = camera.transform;
            g.transform.position = dome.viewer.position;
            var shader = Resources.Load<Shader>("Sky/SkyHDR");
            if (shader != null && shader.isSupported)
            {
                dome.clouds = CloudNoise();
                dome.sky = new Material(shader);
                dome.sky.SetTexture("_MainTex", dome.clouds);
                dome.sky.SetVector("_SunDir", -sun.transform.forward);
                dome.sky.SetColor("_Horizon", Horizon);
                dome.sky.SetColor("_Zenith", Zenith);
            }
            else
            {
                var fallback = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (fallback == null) { Destroy(g); return; }
                dome.sky = new Material(fallback);
            }
            dome.sky.renderQueue = dome.clouds ? 2500 : 1000;
            dome.sphere = BuildMesh();
            g.AddComponent<MeshFilter>().sharedMesh = dome.sphere;
            var renderer = g.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = dome.sky;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Bake periodic value noise once. Mipmaps suppress distant cloud shimmer.
        static Texture2D CloudNoise()
        {
            const int size = 256;
            var pixels = new byte[size * size];
            var random = new System.Random(731);
            var grid = new byte[size * size];
            for (int n = 8, weight = 120; n <= size; n *= 2, weight /= 2)
            {
                random.NextBytes(grid);
                int stride = size / n;
                for (int y = 0; y < size; y++)
                {
                    int row = y / stride * n, next = (row + n) % (n * n);
                    float fy = Mathf.SmoothStep(0f, 1f, (y % stride) / (float)stride);
                    for (int x = 0; x < size; x++)
                    {
                        int a = x / stride, b = (a + 1) % n;
                        float fx = Mathf.SmoothStep(0f, 1f, (x % stride) / (float)stride);
                        float v = Mathf.Lerp(Mathf.Lerp(grid[row+a], grid[row+b], fx),
                                             Mathf.Lerp(grid[next+a], grid[next+b], fx), fy);
                        pixels[y * size + x] += (byte)Mathf.RoundToInt(v * weight / 255f);
                    }
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.R8, true, true)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            tex.SetPixelData(pixels, 0);
            tex.Apply(true, true);
            return tex;
        }

        static Mesh BuildMesh()
        {
            const int seg = 48, ring = 36; const float R = 450f;
            var v = new Vector3[(seg + 1) * (ring + 1)]; var c = new Color[v.Length];
            for (int y = 0; y <= ring; y++)
            {
                float elDeg = Mathf.Lerp(-90f, 90f, y / (float)ring);
                float el = elDeg * Mathf.Deg2Rad;
                float k = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Max(el, 0f))), .55f);
                var col = Color.Lerp(Horizon, Zenith, k);
                for (int x = 0; x <= seg; x++)
                {
                    float a = x / (float)seg * Mathf.PI * 2f;
                    int i = y * (seg + 1) + x;
                    v[i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * R;
                    c[i] = col;
                }
            }
            var tr = new int[seg * ring * 6]; int t = 0;
            for (int y = 0; y < ring; y++)
                for (int x = 0; x < seg; x++)
                {
                    int a = y * (seg + 1) + x, b = a + seg + 1;
                    tr[t++] = a; tr[t++] = b; tr[t++] = a + 1; tr[t++] = a + 1; tr[t++] = b; tr[t++] = b + 1;
                }
            var mesh = new Mesh { name = "SkyDome", vertices = v, colors = c, triangles = tr };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * R * 3f);
            return mesh;
        }

        void LateUpdate()
        {
            if (viewer != null) transform.position = viewer.position;
        }

        void OnDestroy()
        {
            if (clouds != null) Destroy(clouds);
            if (sky != null) Destroy(sky);
            if (sphere != null) Destroy(sphere);
        }
    }
}
