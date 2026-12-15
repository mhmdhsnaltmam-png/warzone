using UnityEngine;

namespace WarZone
{
    /// قبة السماء: تتبع الكاميرا (بلا ضباب، تُرسم أولاً خلف كل شيء).
    /// إذا وُجدت صورة HDRI في Assets/Resources/Sky/ تُستخدم بدل التدرج الأزرق،
    /// وإلا يبقى التدرج القديم كما هو (لا يتعطل شيء إن غاب الملف).
    public class SkyDome : MonoBehaviour
    {
        public static readonly Color Horizon = new Color(.74f, .83f, .92f);
        static readonly Color Zenith = new Color(.16f, .40f, .86f);

        // ===== إعدادات السماء (غيّرها هنا فقط) =====
        /// اسم ملف السماء المستخدمة، داخل Assets/Resources/Sky/ وبدون الامتداد.
        /// للتبديل: اكتب "treetop_balcony_2k" بدل "meadow_2k".
        const string ActiveSky = "meadow_2k";
        /// تُستخدم إذا لم يوجد ملف ActiveSky.
        const string FallbackSky = "treetop_balcony_2k";
        /// سطوع السماء (1 = طبيعي، أكبر = أسطع، أصغر = أغمق).
        const float Exposure = 1f;
        /// تدوير السماء حول المحور الرأسي بالدرجات (لتغيير مكان الشمس).
        const float YawDegrees = 0f;

        public static void Create(Transform parent)
        {
            var g = new GameObject("SkyDome"); g.transform.SetParent(parent, false);

            // 1) نحاول سماء HDRI (تحتاج الصورة + الشيدر معاً، وأن يكون الشيدر مدعوماً)
            Material m = null;
            var tex = LoadSky();
            if (tex != null)
            {
                var skyShader = Resources.Load<Shader>("Sky/SkyHDR");
                if (skyShader != null && skyShader.isSupported)
                {
                    m = new Material(skyShader);
                    m.SetTexture("_MainTex", tex);
                    m.SetFloat("_Exposure", Exposure);
                }
            }
            bool hdri = m != null;

            var mf = g.AddComponent<MeshFilter>(); mf.sharedMesh = BuildMesh(hdri);
            var mr = g.AddComponent<MeshRenderer>();

            // 2) وإلا التدرج القديم كما كان
            if (m == null)
            {
                var sh = Shader.Find("UI/Default"); if (sh == null) sh = Shader.Find("Sprites/Default"); if (sh == null) sh = Shader.Find("Unlit/Texture");
                m = sh != null ? new Material(sh) : Gfx.Mat(Horizon, .1f);
            }
            m.renderQueue = 1000;
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            g.AddComponent<SkyDome>();
        }

        static Texture LoadSky()
        {
            var t = Resources.Load<Texture>("Sky/" + ActiveSky);
            if (t == null) t = Resources.Load<Texture>("Sky/" + FallbackSky);
            return t;
        }

        static Mesh BuildMesh(bool equirect)
        {
            // دقة أعلى عند HDRI حتى لا تتشوه الصورة على القبة
            int seg = equirect ? 64 : 28, ring = equirect ? 24 : 14; const float R = 450f;
            var v = new Vector3[(seg + 1) * (ring + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length];
            float uOff = YawDegrees / 360f;
            for (int y = 0; y <= ring; y++)
            {
                float elDeg = Mathf.Lerp(-12f, 90f, y / (float)ring);                  // من تحت الأفق قليلاً إلى القمة
                float el = elDeg * Mathf.Deg2Rad;
                float k = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Max(el, 0f))), .55f);
                var col = equirect ? Color.white : Color.Lerp(Horizon, Zenith, k);
                for (int x = 0; x <= seg; x++)
                {
                    float a = x / (float)seg * Mathf.PI * 2f;
                    int i = y * (seg + 1) + x;
                    v[i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * R;
                    c[i] = col;
                    // equirectangular: u يعكس الاتجاه لأن الكاميرا داخل الكرة، v من -90 إلى +90
                    uv[i] = equirect ? new Vector2(1f - x / (float)seg + uOff, (elDeg + 90f) / 180f) : new Vector2(.5f, .5f);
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
