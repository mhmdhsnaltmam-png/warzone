using UnityEngine;

namespace WarZone
{
    /// Sky dome that follows the camera (no fog, drawn first behind everything).
    /// Creates itself automatically after the scene loads. Uses an HDRI from Assets/Resources/Sky/
    /// when available (see ActiveSky), otherwise the old blue gradient.
    public class SkyDome : MonoBehaviour
    {
        public static readonly Color Horizon = new Color(.74f, .83f, .92f);
        static readonly Color Zenith = new Color(.16f, .40f, .86f);

        // ===== Sky settings (tune here) =====
        /// File name inside Assets/Resources/Sky/ without the extension. Try "treetop_balcony_2k".
        const string ActiveSky = "meadow_2k";
        /// Used when the ActiveSky file is missing.
        const string FallbackSky = "treetop_balcony_2k";
        /// Sky brightness (1 = natural, higher = brighter).
        const float Exposure = 1.08f;
        /// Rotate the sky around the vertical axis, in degrees (moves the sun position).
        const float YawDegrees = 0f;

        // Fog matched to the HDRI so distant terrain fades into the sky instead of beige.
        static readonly Color HdriFogColor = new Color(.76f, .81f, .84f);
        const float HdriFogDensity = .00148f;
        // The dome has radius 450, so the camera must be able to see at least that far.
        const float MinFarClip = 1500f;

        static bool usingHdri;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            var root = GameObject.Find("WarZoneRoot");
            Create(root != null ? root.transform : null);
        }

        public static void Create(Transform parent)
        {
            if (Object.FindFirstObjectByType<SkyDome>() != null) return;   // never create two
            var g = new GameObject("SkyDome"); g.transform.SetParent(parent, false);

            // 1) Try the HDRI sky (needs both the image and the shader).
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
            usingHdri = hdri;

            var mf = g.AddComponent<MeshFilter>(); mf.sharedMesh = BuildMesh(hdri);
            var mr = g.AddComponent<MeshRenderer>();

            // 2) Otherwise the old blue gradient.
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
            // Finer mesh with the HDRI so the image is not distorted on the dome.
            int seg = equirect ? 64 : 28, ring = equirect ? 24 : 14; const float R = 450f;
            var v = new Vector3[(seg + 1) * (ring + 1)]; var c = new Color[v.Length]; var uv = new Vector2[v.Length];
            float uOff = YawDegrees / 360f;
            for (int y = 0; y <= ring; y++)
            {
                float elDeg = Mathf.Lerp(-12f, 90f, y / (float)ring);                  // from slightly below the horizon to the zenith
                float el = elDeg * Mathf.Deg2Rad;
                float k = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Max(el, 0f))), .55f);
                var col = equirect ? Color.white : Color.Lerp(Horizon, Zenith, k);
                for (int x = 0; x <= seg; x++)
                {
                    float a = x / (float)seg * Mathf.PI * 2f;
                    int i = y * (seg + 1) + x;
                    v[i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * R;
                    c[i] = col;
                    // equirectangular: u is mirrored because the camera is inside the sphere; v runs -90..+90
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

        // Runs one frame after everything else is built, so these settings win over GameBootstrap's.
        void Start()
        {
            if (!usingHdri) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = HdriFogColor;
            RenderSettings.fogDensity = HdriFogDensity;
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = HdriFogColor;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            transform.position = cam.transform.position;
            if (cam.farClipPlane < MinFarClip) cam.farClipPlane = MinFarClip;
        }
    }
}
