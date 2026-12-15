using UnityEngine;

namespace WarZone
{
    /// سماء زرقاء متدرجة مع غيوم خفيفة: قبة تتبع الكاميرا (بلا ضباب، تُرسم أولاً خلف كل شيء).
    public class SkyDome : MonoBehaviour
    {
        public static readonly Color Horizon = new Color(.74f, .83f, .92f);
        static readonly Color Zenith = new Color(.14f, .38f, .85f);
        const float MinEl = -12f, MaxEl = 90f;
        const int TexW = 256, TexH = 128;

        public static void Create(Transform parent)
        {
            if (parent != null && parent.Find("SkyDome") != null) return;
            var g = new GameObject("SkyDome");
            if (parent != null) g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = BuildMesh();
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = BuildMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            g.AddComponent<SkyDome>();
        }

        static Material BuildMaterial()
        {
            Shader sh = Shader.Find("UI/Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return Gfx.Mat(Horizon, .1f);
            var m = new Material(sh);
            var tex = BuildTexture();
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            m.renderQueue = 1000;
            return m;
        }

        // تدرج أزرق + غيوم (ضوضاء Perlin دورية حول الأفق)
        static Texture2D BuildTexture()
        {
            var px = new Color32[TexW * TexH];
            for (int y = 0; y < TexH; y++)
            {
                float v = y / (float)(TexH - 1);
                float el = Mathf.Lerp(MinEl, MaxEl, v);
                float k = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Max(el, 0f) * Mathf.Deg2Rad)), .55f);
                Color baseCol = Color.Lerp(Horizon, Zenith, k);
                float fade = Mathf.Clamp01((el - 6f) / 20f) * (1f - Mathf.Clamp01((el - 65f) / 25f) * .5f);
                for (int x = 0; x < TexW; x++)
                {
                    float a = x / (float)TexW * Mathf.PI * 2f;
                    float cx = Mathf.Cos(a) * 2.2f + 10f, cz = Mathf.Sin(a) * 2.2f + v * 5f + 3f;
                    float n = .65f * Mathf.PerlinNoise(cx, cz) + .35f * Mathf.PerlinNoise(cx * 2.1f + 7f, cz * 2.1f + 3f);
                    float cloud = Mathf.Clamp01((n - .53f) / .22f) * fade * .85f;
                    Color c = Color.Lerp(baseCol, new Color(.97f, .98f, 1f), cloud);
                    c.a = 1f;
                    px[y * TexW + x] = c;
                }
            }
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Mesh BuildMesh()
        {
            const int seg = 48, ring = 24; const float R = 450f;
            var v = new Vector3[(seg + 1) * (ring + 1)]; var uv = new Vector2[v.Length];
            for (int y = 0; y <= ring; y++)
            {
                float t = y / (float)ring;
                float el = Mathf.Lerp(MinEl, MaxEl, t) * Mathf.Deg2Rad;
                for (int x = 0; x <= seg; x++)
                {
                    float a = x / (float)seg * Mathf.PI * 2f;
                    int i = y * (seg + 1) + x;
                    v[i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * R;
                    uv[i] = new Vector2(x / (float)seg, t);
                }
            }
            var tr = new int[seg * ring * 6]; int q = 0;
            for (int y = 0; y < ring; y++)
                for (int x = 0; x < seg; x++)
                {
                    int a = y * (seg + 1) + x, b = a + seg + 1;
                    // ترتيب يواجه الداخل (الكاميرا داخل القبة)
                    tr[q++] = a; tr[q++] = a + 1; tr[q++] = b;
                    tr[q++] = a + 1; tr[q++] = b + 1; tr[q++] = b;
                }
            var mesh = new Mesh { name = "SkyDome", vertices = v, uv = uv, triangles = tr };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * R * 3f);
            return mesh;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.position = cam.transform.position;
        }
    }
}
