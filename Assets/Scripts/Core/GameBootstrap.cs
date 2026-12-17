using UnityEngine;

namespace WarZone
{
    /// نقطة البداية: تبني العالم واللاعب والواجهة تلقائياً عند الضغط على Play في أي مشهد.
    /// لا حاجة لإضافة أي شيء يدوياً. (لاحقاً: نحوّل العالم إلى Prefabs ومشاهد حقيقية)
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (GameObject.Find("WarZoneRoot") != null) return;
            Time.timeScale = 1f;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.orientation = ScreenOrientation.LandscapeLeft;

            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null)
            {
                var rp = Resources.Load<UnityEngine.Rendering.RenderPipelineAsset>("WarZone_URP/WarZone_UniversalRenderPipeline");
                if (rp != null)
                {
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = rp;
                    QualitySettings.renderPipeline = rp;
                }
            }

            var root = new GameObject("WarZoneRoot").transform;
            var graphics = root.gameObject.AddComponent<AdaptiveGraphics>();
            Fx.WarmUp();
            graphics.StartCoroutine(Sfx.WarmUp());
            root.gameObject.AddComponent<OverlayToggle>();
            BuildWorld(root);
            BuildPlayer(root);
#if DEVELOPMENT_BUILD
            var cp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            ErrorOverlay.Info = "RP=" + (cp == null ? "NONE" : cp.name) + " shader=" + Gfx.LastShaderName +
                " renderers=" + Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length +
                "";
#endif
        }

        // ---------------- اللاعب ----------------
        static void BuildPlayer(Transform root)
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var cg = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = cg.AddComponent<Camera>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.78f, .72f, .62f);
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            var pgo = new GameObject("Player");
            pgo.transform.SetParent(root);
            pgo.transform.position = new Vector3(0, .05f, -10f);
            var pc = pgo.AddComponent<PlayerController>();
            pc.StartCoroutine(ProximityProp.Stream(root.GetComponentsInChildren<ProximityProp>(true), pgo.transform));
            var hp = pgo.AddComponent<Health>(); hp.Init(100f, 50f);

            var sgo = new GameObject("Soldier"); sgo.transform.SetParent(pgo.transform, false);
            var sm = sgo.AddComponent<SoldierModel>(); sm.Build(pc);
            Gfx.SetLayer(pgo, 2);   // Ignore Raycast: لا تصيب الرصاصات اللاعب نفسه

            var rig = cam.gameObject.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            rig.Init(pc, sm, cam);

            var ws = pgo.AddComponent<WeaponSystem>(); ws.Init(pc, rig);

            var ugo = new GameObject("GameUI"); ugo.transform.SetParent(root);
            ugo.AddComponent<GameUI>().Init(pc, rig, ws, hp);

            var dgo = new GameObject("EnemyDirector"); dgo.transform.SetParent(root);
            dgo.AddComponent<EnemyDirector>().Init(root, pc, hp);

            var ngo = new GameObject("NetLobby"); ngo.transform.SetParent(root);
            ngo.AddComponent<WarZone.Net.NetLobby>();
        }

        // ---------------- العالم ----------------
        static Texture2D WindowTex(bool brick)
        {
            const int n = 32;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool win = x >= 7 && x < 25 && y >= 8 && y < 26;
                    float noise = Mathf.PerlinNoise(x * .7f, y * .7f) * .08f;
                    Color wall = brick && y % 8 == 0 ? new Color(.7f, .7f, .7f) : new Color(.9f, .9f, .9f) - Color.white * noise;
                    t.SetPixel(x, y, win ? new Color(.1f, .16f, .22f) : wall);
                }
            t.Apply();
            return t;
        }

        static void BuildWorld(Transform root)
        {
            var rnd = new System.Random(7);

            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var g = new GameObject("Sun"); g.transform.SetParent(root);
                sun = g.AddComponent<Light>(); sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(38, -35, 0);
            sun.intensity = 1.3f; sun.color = new Color(1f, .9f, .72f);
            sun.shadows = LightShadows.Soft; sun.shadowStrength = .9f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.5f, .55f, .65f);
            RenderSettings.ambientEquatorColor = new Color(.42f, .4f, .38f);
            RenderSettings.ambientGroundColor = new Color(.3f, .26f, .2f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = .004f; RenderSettings.fogColor = new Color(.78f, .72f, .62f);

            // Stream a 4 km island foundation around the player instead of the old 450 m boxed test floor.
            root.gameObject.AddComponent<IslandTerrainStreamer>();
            root.gameObject.AddComponent<IslandDistrictBuilder>();

            // طرق
            var road = new Color(.1f, .1f, .11f);
            var rTex = Resources.Load<Texture2D>("Tex/road");
            Material roadZ = null, roadX = null;
            if (rTex != null)
            {
                roadZ = Gfx.NewMat(Color.white, .15f); roadZ.mainTexture = rTex; roadZ.mainTextureScale = new Vector2(2f, 75f);
                roadX = Gfx.NewMat(Color.white, .15f); roadX.mainTexture = rTex; roadX.mainTextureScale = new Vector2(75f, 2f);
            }
            foreach (float rc in RoadCoords)
            {
                var a = Gfx.Prim(PrimitiveType.Cube, root, new Vector3(rc, .02f, 0), new Vector3(12, .04f, 450), road, false, .15f);
                var b = Gfx.Prim(PrimitiveType.Cube, root, new Vector3(0, .02f, rc), new Vector3(450, .04f, 12), road, false, .15f);
                if (roadZ != null) { a.GetComponent<Renderer>().sharedMaterial = roadZ; b.GetComponent<Renderer>().sharedMaterial = roadX; }
            }

            // مبانٍ: مجسمات حقيقية (Kenney) إن وُجدت، وإلا مكعبات
            bool kitHouses = KitModels.Available("Buildings", "house_type01");
            if (kitHouses) BuildKitCity(root, rnd);
            else
            {
                var texA = WindowTex(false); var texB = WindowTex(true);
                Color[] tints = { new Color(.75f, .75f, .78f), new Color(.8f, .7f, .6f), new Color(.6f, .65f, .72f), new Color(.7f, .55f, .5f) };
                for (int gx = -3; gx <= 3; gx++)
                    for (int gz = -3; gz <= 3; gz++)
                    {
                        if (gx == 0 && gz == 0) continue;
                        float w = 22 + (float)rnd.NextDouble() * 12, d = 22 + (float)rnd.NextDouble() * 12;
                        float h = 10 + (float)rnd.NextDouble() * (rnd.Next(4) == 0 ? 50 : 22);
                        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        b.name = "Building"; b.transform.SetParent(root);
                        b.transform.position = new Vector3(gx * 60, h / 2, gz * 60);
                        b.transform.localScale = new Vector3(w, h, d);
                        var tint = tints[rnd.Next(tints.Length)];
                        var texture = rnd.Next(2) == 0 ? texA : texB;
                        b.GetComponent<Renderer>().sharedMaterial = Gfx.TexturedMat(tint, texture);
                    }
            }

            // أشجار حول الساحة
            for (int i = 0; i < 14; i++)
            {
                float z = -24 + i * 3.5f;
                foreach (float x in new[] { -27f, 27f })
                {
                    Gfx.Prim(PrimitiveType.Cylinder, root, new Vector3(x, 1.5f, z), new Vector3(.3f, 1.5f, .3f), new Color(.3f, .2f, .1f), true);
                    Gfx.Prim(PrimitiveType.Sphere, root, new Vector3(x, 4.2f, z), Vector3.one * 3.2f, new Color(.15f, .35f, .15f));
                }
            }

            // سيارات على الطرق (ديكور — القيادة في المرحلة 3)
            if (KitModels.Available("Cars", "sedan")) BuildKitCars(root, rnd);
            else
            {
                Color[] carC = { new Color(.7f, .1f, .1f), new Color(.1f, .2f, .6f), new Color(.8f, .8f, .8f), new Color(.1f, .1f, .1f) };
                float[] cz = { -50f, -95f, 70f, 115f };
                for (int i = 0; i < cz.Length; i++)
                {
                    var car = new GameObject("Car").transform; car.SetParent(root); car.position = new Vector3(30 + (i % 2 == 0 ? -2.5f : 2.5f), 0, cz[i]);
                    Gfx.Prim(PrimitiveType.Cube, car, new Vector3(0, .6f, 0), new Vector3(1.9f, .7f, 4.4f), carC[i], true, .7f, .4f);
                    Gfx.Prim(PrimitiveType.Cube, car, new Vector3(0, 1.2f, -.2f), new Vector3(1.6f, .6f, 2.2f), new Color(.1f, .15f, .2f), false, .9f);
                    foreach (var p in new[] { new Vector2(-.95f, 1.4f), new Vector2(.95f, 1.4f), new Vector2(-.95f, -1.4f), new Vector2(.95f, -1.4f) })
                    {
                        var wh = Gfx.Prim(PrimitiveType.Cylinder, car, new Vector3(p.x, .35f, p.y), new Vector3(.7f, .15f, .7f), Color.black);
                        wh.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    }
                }

            }

            // غطاء: صناديق وجدران
            var crate = new Color(.45f, .32f, .18f); var conc = new Color(.55f, .55f, .52f);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(-10, .5f, 14), Vector3.one, crate, true);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(-10, 1.5f, 14), Vector3.one, crate, true);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(12, .5f, 16), Vector3.one, crate, true);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(0, .6f, 8), new Vector3(6, 1.2f, .5f), conc, true);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(-8, .6f, -2), new Vector3(.5f, 1.2f, 6), conc, true);
            for (int k = 0; k < 6; k++)   // درج + منصة للقفز والاختباء
                Gfx.Prim(PrimitiveType.Cube, root, new Vector3(-18, .2f * (k + 1), -10 + k * .8f), new Vector3(3, .4f * (k + 1), .8f), conc, true);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(-18, 1.2f, -2.4f), new Vector3(3, 2.4f, 5), conc, true);

            // أهداف تدريب
            foreach (var p in new[] { new Vector3(-8, 0, 18), new Vector3(0, 0, 24), new Vector3(8, 0, 30), new Vector3(-14, 0, 32),
                                      new Vector3(30, 0, 60), new Vector3(30, 0, 100), new Vector3(30, 0, 140) })
                Dummy(root, p);

            ShowcaseProps.Build(root);

            // براميل متفجرة
            foreach (var p in new[] { new Vector3(4, 0, 20), new Vector3(5, 0, 20.9f), new Vector3(-12, 0, 26), new Vector3(14, 0, 6) })
            {
                var bar = Gfx.Prim(PrimitiveType.Cylinder, root, p + Vector3.up * .5f, new Vector3(.6f, .5f, .6f), new Color(.75f, .1f, .08f), true, .5f, .3f);
                bar.name = "Barrel";
                bar.AddComponent<Health>().Init(30f, 0f);
                bar.AddComponent<ExplosiveBarrel>();
            }
        }

        // Shared by world generation and both tactical maps to prevent coordinate drift.
        public static readonly float[] RoadCoords = { -150f, -30f, 30f, 150f };

        static bool OnRoad(float x, float z, float margin)
        {
            foreach (var r in RoadCoords) if (Mathf.Abs(x - r) < 6f + margin || Mathf.Abs(z - r) < 6f + margin) return true;
            return false;
        }

        static void PlaceProp(Transform parent, string res, float size, Vector3 pos, float yaw, float near)
        {
            var g = new GameObject("Bld_" + res); g.transform.SetParent(parent, false);
            g.transform.position = pos;
            var p = g.AddComponent<ProximityProp>();
            p.res = res; p.size = size; p.near = near; p.collider = true; p.enterable = true; p.yaw = yaw;
        }

        /// تنظيم شبيه بـ PUBG: عدد قليل من المباني بمواقع ثابتة ومحاذاة منتظمة، تفصل بينها مساحات مفتوحة وأربعة طرق رئيسية.
        static readonly (string res, float size, float x, float z, float yaw)[] Layout =
        {
            // شمال شرق: مجمع مصنع (واحد كبير + كراجان متناظران)
            ("Bld_Factory", 36f,   90f,  112f, 0f), ("Bld_Garage", 24f,  62f,  68f, 0f), ("Bld_Garage", 24f, 118f,  68f, 0f),
            // جنوب غرب: مجمع مماثل
            ("Bld_Factory", 36f,  -90f, -112f, 180f), ("Bld_Garage", 24f, -62f, -68f, 180f), ("Bld_Garage", 24f, -118f, -68f, 180f),
            // كراجات الأطراف
            ("Bld_Garage", 26f,  188f,  0f, 90f), ("Bld_Garage", 26f, -188f, 0f, 270f), ("Bld_Garage", 26f, 0f, 190f, 0f),
            // الشارع المهجور جنوباً، والحمام في الزاوية
            ("Bld_Street", 110f,  0f, -190f, 0f), ("Bld_Bathroom", 12f, -190f, -190f, 0f),
        };

        static void BuildKitCity(Transform root, System.Random rnd)
        {
            var city = new GameObject("City").transform; city.SetParent(root, false);
            var placed = new System.Collections.Generic.List<(Vector2 p, float r)>();
            foreach (var b in Layout)
            {
                if (!GlbLoader.Available(b.res)) continue;
                PlaceProp(city, b.res, b.size, new Vector3(b.x, 0, b.z), b.yaw, 130f);
                placed.Add((new Vector2(b.x, b.z), b.size * .5f));
            }

            // أحياء خاصة (حلبة السباق ومبنى HK)
            if (GlbLoader.Available("Prop_Track")) { GlbLoader.Spawn("Prop_Track", 52f, city, new Vector3(-120, .07f, 120), 0f, false); placed.Add((new Vector2(-120, 120), 26f)); }
            if (GlbLoader.Available("Building_HK")) { GlbLoader.Spawn("Building_HK", 44f, city, new Vector3(120, 0, -120), 0f); placed.Add((new Vector2(120, -120), 22f)); }

            // أشجار منتظمة على جانبي الطرق الرئيسية (كل 60 متراً)
            foreach (float rc in RoadCoords)
                for (float t = -180f; t <= 180f; t += 60f)
                    foreach (var pos in new[] { new Vector2(rc + 11f, t), new Vector2(t, rc - 11f) })
                    {
                        if (pos.magnitude < 25f || OnRoad(pos.x, pos.y, 4f)) continue;
                        bool ok = true;
                        foreach (var q in placed) if (Vector2.Distance(q.p, pos) < q.r + 6f) { ok = false; break; }
                        if (!ok) continue;
                        string rt = "Tree_" + (rnd.Next(4) + 1);
                        if (GlbLoader.Available(rt)) GlbLoader.Spawn(rt, 8f, city, new Vector3(pos.x, 0, pos.y), rnd.Next(360), false, true);
                        else KitModels.Spawn("Buildings", "tree_large", 6f, city, new Vector3(pos.x, 0, pos.y), rnd.Next(360), false);
                    }
        }

        // مبانٍ مهجورة قابلة للدخول (تُحمَّل عند الاقتراب فقط). المفتاح: خلية الشبكة.

        static void BuildKitCars(Transform root, System.Random rnd)
        {
            var cars = new GameObject("Cars").transform; cars.SetParent(root, false);
            string[] names = { "sedan", "suv", "taxi", "police", "van", "truck", "delivery", "hatchback-sports",
                               "firetruck", "ambulance", "garbage-truck", "suv-luxury", "sedan-sports", "race" };
            int placed = 0, tries = 0;
            while (placed < 22 && tries++ < 400)
            {
                float rc = RoadCoords[rnd.Next(RoadCoords.Length)];
                float along = -200f + (float)rnd.NextDouble() * 400f;
                                bool alongZ = rnd.Next(2) == 0;
                float lane = (rnd.Next(2) == 0 ? -2.8f : 2.8f);
                float fix = rc + lane;
                var pos = alongZ ? new Vector3(fix, 0, along) : new Vector3(along, 0, fix);
                if (pos.magnitude < 22f) continue;   // ساحة البداية
                string n = names[rnd.Next(names.Length)];
                float len = (n == "truck" || n == "firetruck" || n == "garbage-truck" || n == "delivery") ? 6.6f
                          : (n == "van" || n == "ambulance") ? 5.4f : 4.6f;
                float yaw = (alongZ ? (lane > 0 ? 0f : 180f) : (lane > 0 ? 90f : 270f)) + ((float)rnd.NextDouble() - .5f) * 10f;
                if (KitModels.Spawn("Cars", n, len, cars, pos, yaw) != null) placed++;
            }
            if (GlbLoader.Available("Car_Bugatti"))
            {
                GlbLoader.Spawn("Car_Bugatti", 4.5f, cars, new Vector3(27.2f, 0, -60f), 0f);
                GlbLoader.Spawn("Car_Bugatti", 4.5f, cars, new Vector3(32.8f, 0, 60f), 180f);
            }
        }

        static void Dummy(Transform root, Vector3 pos)
        {
            var g = new GameObject("Dummy"); g.transform.SetParent(root); g.transform.position = pos;
            g.AddComponent<Health>().Init(100f, 0f);
            Gfx.Prim(PrimitiveType.Cube, g.transform, new Vector3(0, 1.05f, 0), new Vector3(.5f, .8f, .25f), new Color(.9f, .45f, .1f), true);
            Gfx.Prim(PrimitiveType.Cube, g.transform, new Vector3(0, .35f, 0), new Vector3(.4f, .7f, .2f), new Color(.25f, .25f, .3f), true);
            var head = Gfx.Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 1.62f, 0), Vector3.one * .28f, new Color(.95f, .8f, .6f), true);
            head.name = "Head";
            g.AddComponent<Target>();
        }
    }

    internal sealed class OverlayToggle : MonoBehaviour
    {
        const string Key = "debug_overlay";
        ErrorOverlay overlay;
        int taps;
        float deadline;

        void Awake()
        {
            var panel = new GameObject("ErrorOverlay");
            panel.SetActive(false);
            panel.transform.SetParent(transform, false);
            overlay = panel.AddComponent<ErrorOverlay>();
            panel.SetActive(PlayerPrefs.GetInt(Key, 0) == 1);
        }

        void Update()
        {
            if (overlay == null || Input.touchCount == 0) return;
            Touch touch = Input.GetTouch(0);
            if (touch.phase != TouchPhase.Began) return;
            Rect area = Screen.safeArea;
            float side = Mathf.Min(area.width, area.height) * .09f;
            if (!area.Contains(touch.position) || touch.position.x > area.xMin + side ||
                touch.position.y < area.yMax - side || Input.touchCount != 1)
            {
                taps = 0;
                return;
            }
            float now = Time.unscaledTime;
            if (taps == 0 || now > deadline)
            {
                taps = 0;
                deadline = now + 2f;
            }
            if (++taps < 5) return;
            taps = 0;
            bool visible = !overlay.gameObject.activeSelf;
            overlay.gameObject.SetActive(visible);
            PlayerPrefs.SetInt(Key, visible ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// يعرض آخر خطأ يحدث أثناء اللعب بخط صغير أحمر (للتشخيص على الجهاز).
    public class ErrorOverlay : MonoBehaviour
    {
        public static string Info = "";
        public static string WeaponInfo = "";
        string msg = "";
        string live = ""; float nextInfo;
        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string c, string st, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
                msg = c + "\n" + (st.Length > 300 ? st.Substring(0, 300) : st);
        }
#if DEVELOPMENT_BUILD
        bool dev;
#endif
        void OnGUI()
        {
            float W = Screen.width, H = Screen.height;
#if DEVELOPMENT_BUILD
            // زر صغير لفتح أدوات المطوّر (الانتقال/الشادر/قلب السلاح) — مخفية افتراضياً لتبقى الشاشة نظيفة
            if ((Time.timeScale == 0f || dev) && UiKit.Button(new Rect(W * .012f, H * .46f, W * .055f, H * .07f), dev ? "X" : "DEV", dev)) dev = !dev;
            if (dev)
            {
                float pw = W * .27f, bh = H * .075f, gap = H * .012f, px = W * .075f, py = H * .30f;
                var tpc = Object.FindFirstObjectByType<PlayerController>();
                var wsys = Object.FindFirstObjectByType<WeaponSystem>();
                var gf = (wsys != null && wsys.Current != null && wsys.Current.model != null) ? wsys.Current.model.GetComponent<GunFlip>() : null;
                int rows = 5 + (gf != null ? 1 : 0);
                float lw = W * .78f; // عرض اللوحة وسطري المعلومات؛ الأزرار تبقى بعرضها الأصلي pw
                UiKit.Panel(new Rect(px - 8, py - 8, lw + 16, rows * (bh + gap) + 8));
                float y = py;
                if (UiKit.Button(new Rect(px, y, pw, bh), Gfx.Unlit ? "Shader: UNLIT" : "Shader: LIT")) Gfx.ToggleShaders();
                y += bh + gap;
                if (tpc != null)
                {
                    float tw = (pw - gap * 2f) / 3f;
                    if (UiKit.Button(new Rect(px, y, tw, bh), "Showcase")) tpc.Teleport(new Vector3(0, 1.2f, -12));
                    if (UiKit.Button(new Rect(px + tw + gap, y, tw, bh), "HK")) tpc.Teleport(new Vector3(120, 1.2f, -80));
                    if (UiKit.Button(new Rect(px + (tw + gap) * 2f, y, tw, bh), "Start")) tpc.Teleport(new Vector3(0, 1.2f, 0));
                    y += bh + gap;
                    if (UiKit.Button(new Rect(px, y, tw, bh), "Town A")) tpc.Teleport(new Vector3(90, 1.2f, 40));
                    if (UiKit.Button(new Rect(px + tw + gap, y, tw, bh), "Town B")) tpc.Teleport(new Vector3(-90, 1.2f, -40));
                    if (UiKit.Button(new Rect(px + (tw + gap) * 2f, y, tw, bh), "Street")) tpc.Teleport(new Vector3(0, 1.2f, -150));
                    y += bh + gap;
                }
                if (gf != null)
                {
                    float hw = (pw - gap) / 2f;
                    if (UiKit.Button(new Rect(px, y, hw, bh), "Gun dir")) gf.Toggle(1);
                    if (UiKit.Button(new Rect(px + hw + gap, y, hw, bh), "Gun up")) gf.Toggle(2);
                    y += bh + gap;
                }
                if (Time.unscaledTime > nextInfo)
                {
                    nextInfo = Time.unscaledTime + .5f;
                    int vis = 0; foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.isVisible) vis++;
                    live = "FPS " + AdaptiveGraphics.AverageFps + "/" + AdaptiveGraphics.TargetFps + " Q " +
                        AdaptiveGraphics.ActiveQuality + "/" + AdaptiveGraphics.RequestedQuality + " HW " +
                        AdaptiveGraphics.HardwareCeiling + " vis " + vis;
                }
                UiKit.Label(new Rect(px, y, lw, bh), (Info + live).Length > 60 ? (Info + live).Substring(0, 60) : (Info + live), Color.green);
                y += bh + gap;
                UiKit.Label(new Rect(px, y, lw, bh), WeaponInfo.Length == 0 ? "WPN: -" : WeaponInfo, Color.cyan);
            }
#else
            if (Time.unscaledTime >= nextInfo || live.Length == 0)
            {
                nextInfo = Time.unscaledTime + .5f;
                live = "FPS " + AdaptiveGraphics.AverageFps + "/" + AdaptiveGraphics.TargetFps +
                    " Q " + AdaptiveGraphics.ActiveQuality;
            }
            UiKit.Label(new Rect(W * .1f, H * .04f, W * .4f, H * .06f), live, Color.green);
#endif
            if (msg.Length == 0) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 45), wordWrap = true };
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(10, Screen.height * .35f, Screen.width - 20, Screen.height * .6f), msg, style);
        }

    }
}
