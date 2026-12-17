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
            Application.targetFrameRate = PlayerPrefs.GetInt("fps", 60);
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
            root.gameObject.AddComponent<AdaptiveGraphics>();
            new GameObject("ErrorOverlay").AddComponent<ErrorOverlay>().transform.SetParent(root);
            BuildWorld(root);
            BuildPlayer(root);
            var cp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            ErrorOverlay.Info = "RP=" + (cp == null ? "NONE" : cp.name) + " shader=" + Gfx.LastShaderName +
                " renderers=" + Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length +
                "";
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
            var hp = pgo.AddComponent<Health>(); hp.Init(100f, 50f);

            var sgo = new GameObject("Soldier"); sgo.transform.SetParent(pgo.transform, false);
            var sm = sgo.AddComponent<SoldierModel>(); sm.Build(pc);
            Gfx.SetLayer(pgo, 2);   // Ignore Raycast: لا تصيب الرصاصات اللاعب نفسه

            var rig = cam.gameObject.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            rig.Init(pc, sm, cam);

            var ws = pgo.AddComponent<WeaponSystem>(); ws.Init(pc, rig);

            var cgo = new GameObject("WeaponCrates"); cgo.transform.SetParent(root);
            cgo.AddComponent<WeaponCrates>().Init(pc, hp, ws);

            var ugo = new GameObject("GameUI"); ugo.transform.SetParent(root);
            ugo.AddComponent<GameUI>().Init(pc, rig, ws, hp);

            var dgo = new GameObject("EnemyDirector"); dgo.transform.SetParent(root);
            dgo.AddComponent<EnemyDirector>().Init(root, pc, hp);

            var ngo = new GameObject("NetLobby"); ngo.transform.SetParent(root);
            ngo.AddComponent<WarZone.Net.NetLobby>();
        }

        // ---------------- العالم ----------------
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

            // مبانٍ: مجسمات GLB الحقيقية فقط (حُذفت مباني Kenney القديمة والمكعبات الاحتياطية)
            BuildKitCity(root);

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
            JetFlight.Create(root, new Vector3(0f, 0f, -48f), 180f);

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

        static void PlaceProp(Transform parent, string res, float size, Vector3 pos, float yaw, float near)
        {
            var g = new GameObject("Bld_" + res); g.transform.SetParent(parent, false);
            g.transform.position = pos;
            var p = g.AddComponent<ProximityProp>();
            p.res = res; p.size = size; p.near = near; p.collider = true; p.enterable = true; p.yaw = yaw;
        }

        /// Twenty buildings spread over the island, each on a forest clearing (see ForestField.PlotCenter).
        public static readonly (string res, float size, float x, float z, float yaw)[] Layout =
        {
            ("Bld_House1", 10f, -280f, 40f, 90f),
            ("Bld_Brick", 20f, 120f, 200f, 180f),
            ("Bld_House3", 10f, -200f, -200f, 45f),
            ("Bld_Office", 19.5f, 200f, -120f, 270f),
            ("Bld_House2", 9f, -440f, 360f, 0f),
            ("Bld_House4", 9f, 440f, 200f, 270f),
            ("Bld_Brick", 20f, 360f, -440f, 0f),
            ("Bld_House1", 10f, -360f, -520f, 180f),
            ("Bld_House3", 10f, -680f, 680f, 90f),
            ("Bld_Office", 19.5f, 760f, 520f, 180f),
            ("Bld_House2", 9f, -1080f, 760f, 270f),
            ("Bld_House4", 9f, 1240f, 200f, 90f),
            ("Bld_House1", 10f, -1240f, -600f, 0f),
            ("Bld_House4", 9f, -760f, -840f, 90f),
            ("Bld_House2", 9f, 680f, -760f, 180f),
            ("Bld_House3", 10f, 1000f, -440f, 270f),
            ("Bld_Brick", 20f, -360f, 1080f, 180f),
            ("Bld_Office", 19.5f, -680f, 1240f, 90f),
            ("Bld_House1", 10f, 1160f, 840f, 270f),
            ("Bld_House2", 9f, -200f, -1240f, 0f),
            // twenty climbable control towers around the island
            ("Bld_Tower", 10.8f, -120f, -120f, 0f),
            ("Bld_Tower", 10.8f, 1000f, 1240f, 135f),
            ("Bld_Tower", 10.8f, 1480f, -600f, 270f),
            ("Bld_Tower", 10.8f, -760f, 1400f, 45f),
            ("Bld_Tower", 10.8f, 200f, -1560f, 180f),
            ("Bld_Tower", 10.8f, -1560f, 120f, 315f),
            ("Bld_Tower", 10.8f, -1080f, -1160f, 90f),
            ("Bld_Tower", 10.8f, 840f, 200f, 225f),
            ("Bld_Tower", 10.8f, 40f, 840f, 0f),
            ("Bld_Tower", 10.8f, 600f, -680f, 135f),
            ("Bld_Tower", 10.8f, -760f, 520f, 270f),
            ("Bld_Tower", 10.8f, -920f, -360f, 45f),
            ("Bld_Tower", 10.8f, -280f, -920f, 180f),
            ("Bld_Tower", 10.8f, 1480f, 600f, 315f),
            ("Bld_Tower", 10.8f, 1000f, -1240f, 90f),
            ("Bld_Tower", 10.8f, -1400f, 760f, 225f),
            ("Bld_Tower", 10.8f, -1480f, -600f, 0f),
            ("Bld_Tower", 10.8f, -520f, -1480f, 135f),
            ("Bld_Tower", 10.8f, 680f, 760f, 270f),
            ("Bld_Tower", 10.8f, 280f, 280f, 45f),
        };

        static void BuildKitCity(Transform root)
        {
            var city = new GameObject("City").transform; city.SetParent(root, false);
            foreach (var b in Layout)
            {
                if (!GlbLoader.Available(b.res)) continue;
                bool tower = b.res == "Bld_Tower";
                // the tower sits a little lower so that its first step stays easy to walk onto
                float y = IslandTerrainStreamer.SampleHeight(b.x, b.z) + (tower ? -.1f : .05f);
                PlaceProp(city, b.res, b.size, new Vector3(b.x, y, b.z), b.yaw, tower ? 420f : 260f);
            }

            // حلبة السباق
            if (GlbLoader.Available("Prop_Track")) GlbLoader.Spawn("Prop_Track", 52f, city, new Vector3(-120, .07f, 120), 0f, false);
        }

        // مبانٍ مهجورة قابلة للدخول (تُحمَّل عند الاقتراب فقط). المفتاح: خلية الشبكة.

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

    /// يعرض آخر خطأ يحدث أثناء اللعب بخط صغير أحمر (للتشخيص على الجهاز).
    public class ErrorOverlay : MonoBehaviour
    {
        string msg = "";
        public static string Info = "";
        public static string WeaponInfo = "";
        string live = ""; float nextInfo;
        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string c, string st, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
                msg = c + "\n" + (st.Length > 300 ? st.Substring(0, 300) : st);
        }
        bool dev;
        void OnGUI()
        {
            float W = Screen.width, H = Screen.height;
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
            if (msg.Length == 0) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 45), wordWrap = true };
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(10, Screen.height * .35f, Screen.width - 20, Screen.height * .6f), msg, style);
        }

    }
}
