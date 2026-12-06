using UnityEngine;

namespace WarZone
{
    /// سماء زرقاء متدرجة: قبة تتبع الكاميرا (بلا ضباب، تُرسم أولاً خلف كل شيء).
    public class SkyDome : MonoBehaviour
    {
        public static readonly Color Horizon = new Color(.74f, .83f, .92f);
        static readonly Color Zenith = new Color(.16f, .40f, .86f);

        public static void Create(Transform parent)
        {
            var g = new GameObject("SkyDome"); g.transform.SetParent(parent, false);
            var mf = g.AddComponent<MeshFilter>(); mf.sharedMesh = BuildMesh();
            var mr = g.AddComponent<MeshRenderer>();
            var sh = Shader.Find("UI/Default"); if (sh == null) sh = Shader.Find("Sprites/Default"); if (sh == null) sh = Shader.Find("Unlit/Texture");
            var m = sh != null ? new Material(sh) : Gfx.Mat(Horizon, .1f);
            m.renderQueue = 1000;
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            g.AddComponent<SkyDome>();
        }

        static Mesh BuildMesh()
        {
            const int seg = 28, ring = 14; const float R = 450f;
            var v = new Vector3[(seg + 1) * (ring + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length];
            for (int y = 0; y <= ring; y++)
            {
                float el = Mathf.Lerp(-12f, 90f, y / (float)ring) * Mathf.Deg2Rad;   // من تحت الأفق قليلاً إلى القمة
                float k = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Max(el, 0f))), .55f);
                var col = Color.Lerp(Horizon, Zenith, k);
                for (int x = 0; x <= seg; x++)
                {
                    float a = x / (float)seg * Mathf.PI * 2f;
                    int i = y * (seg + 1) + x;
                    v[i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * R;
                    c[i] = col; uv[i] = new Vector2(.5f, .5f);
                }
            }
            var tr = new int[seg * ring * 6]; int t = 0;
            for (int y = 0; y < ring; y++)
                for (int x = 0; x < seg; x++)
                {
                    int a = y * (seg + 1) + x, b = a + seg + 1;
                    tr[t++] = a; tr[t++] = b; tr[t++] = a + 1; tr[t++] = a + 1; tr[t++] = b; tr[t++] = b + 1;
                }
            var mesh = new Mesh { name = "SkyDome", vertices = v, colors = c, uv = uv, triangles = tr };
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
