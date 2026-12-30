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

        static readonly int CloudField = Shader.PropertyToID("_WZCloudField");
        static readonly int CloudGain = Shader.PropertyToID("_WZCloudGain");
        int cloudTier = -1;
        static readonly int DuskId = Shader.PropertyToID("_WZDusk");
        static readonly int SunDirId = Shader.PropertyToID("_SunDir");
        static readonly int HorizonId = Shader.PropertyToID("_Horizon");
        static readonly int ZenithId = Shader.PropertyToID("_Zenith");
        Light sunlight;
        float dusk = -1f;
        bool sunset;
        internal Color AirColor { get; private set; }
        internal float AirDensity { get; private set; }

        internal void ToggleTrainingLight()
        {
            if (Net.NetLobby.InRoom)
            {
                Net.NetLobby.Toast("الإضاءة موحّدة في الجولة");
                return;
            }
            sunset = !sunset;
        }

        // Reuse the synchronized round clock, including late joins. No messages per light change.
        internal void SampleLight()
        {
            float elapsed = Net.NetLobby.RouteElapsed;
            float target = Net.NetLobby.InRoom ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(45f,270f,elapsed)) :
                sunset ? 1f : 0f;
            float next = Net.NetLobby.InRoom ? target : Mathf.MoveTowards(dusk, target, Time.deltaTime * .32f);
            if (Mathf.Abs(next - dusk) > .0002f || (next != dusk && (next == 0f || next == 1f)))
                ApplyLight(next);
        }

        void ApplyLight(float t)
        {
            dusk = t;
            AirColor = Color.Lerp(Horizon, new Color(.88f,.68f,.57f), t);
            AirDensity = Mathf.Lerp(.00128f,.00155f,t);
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(.52f,.6f,.72f),new Color(.44f,.48f,.66f),t);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.42f,.44f,.47f),new Color(.36f,.39f,.51f),t);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(.29f,.26f,.22f),new Color(.26f,.23f,.26f),t);
            Shader.SetGlobalFloat(DuskId,t);
            if (!sunlight) return;
            sunlight.transform.rotation = Quaternion.Euler(Mathf.Lerp(26f,9f,t),-42f + 18f*t,0f);
            // More angular contrast at grazing incidence, with cool skylight in occluded areas.
            sunlight.intensity = Mathf.Lerp(1.14f,1.12f,t);
            sunlight.color = Color.Lerp(new Color(1f,.915f,.795f),new Color(1f,.69f,.4f),t);
            if (!sky || !clouds) return;
            sky.SetVector(SunDirId,-sunlight.transform.forward);
            sky.SetColor(HorizonId,AirColor);
            sky.SetColor(ZenithId,Color.Lerp(Zenith,new Color(.13f,.23f,.46f),t));
        }

        public static SkyDome Create(Transform parent, Camera camera, Light sun)
        {
            if (camera == null || sun == null) return null;
            var g = new GameObject("SkyDome");
            g.transform.SetParent(parent, false);
            var dome = g.AddComponent<SkyDome>();
            dome.viewer = camera.transform;
            dome.sunlight = sun;
            g.transform.position = dome.viewer.position;
            var shader = Resources.Load<Shader>("Sky/SkyHDR");
            if (shader != null && shader.isSupported)
            {
                dome.clouds = CloudNoise();
                dome.sky = new Material(shader);
                dome.sky.SetTexture("_MainTex", dome.clouds);
                Shader.SetGlobalTexture(CloudField,dome.clouds);
            }
            else
            {
                var fallback = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (fallback == null) { dome.ApplyLight(0f); return dome; }
                dome.sky = new Material(fallback);
            }
            dome.sky.renderQueue = dome.clouds ? 2500 : 1000;
            dome.sphere = BuildMesh();
            g.AddComponent<MeshFilter>().sharedMesh = dome.sphere;
            var renderer = g.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = dome.sky;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            dome.ApplyLight(0f);
            return dome;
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
            int tier=AdaptiveGraphics.ActiveQuality;
            if (tier!=cloudTier)
            {
                cloudTier=tier;
                Shader.SetGlobalFloat(CloudGain,clouds && tier>=2 ? .17f : 0f);
            }
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(DuskId,0f);
            Shader.SetGlobalFloat(CloudGain,0f);
            Shader.SetGlobalTexture(CloudField,null);
            if (clouds != null) Destroy(clouds);
            if (sky != null) Destroy(sky);
            if (sphere != null) Destroy(sphere);
        }
    }
}
