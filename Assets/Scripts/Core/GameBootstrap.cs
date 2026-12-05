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
            Application.targetFrameRate = PlayerPrefs.GetInt("fps", 30);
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

            var ugo = new GameObject("GameUI"); ugo.transform.SetParent(root);
            ugo.AddComponent<GameUI>().Init(pc, rig, ws, hp);

            var dgo = new GameObject("EnemyDirector"); dgo.transform.SetParent(root);
            dgo.AddComponent<EnemyDirector>().Init(root, pc, hp);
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

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground"; ground.transform.SetParent(root);
            ground.transform.localScale = new Vector3(45, 1, 45);
            var gTex = Resources.Load<Texture2D>("Tex/ground");
            if (gTex != null)
            {
                var gm = Gfx.NewMat(Color.white, .05f);
                gm.mainTexture = gTex; gm.mainTextureScale = new Vector2(110f, 110f);
                ground.GetComponent<Renderer>().sharedMaterial = gm;
            }
            else ground.GetComponent<Renderer>().sharedMaterial = Gfx.Mat(new Color(.62f, .52f, .36f), .05f);

            // حدود الخريطة
            for (int i = 0; i < 4; i++)
            {
                bool x = i < 2; float s = (i % 2 == 0 ? 1 : -1) * 227f;
                Gfx.Prim(PrimitiveType.Cube, root, x ? new Vector3(s, 4, 0) : new Vector3(0, 4, s),
                    x ? new Vector3(4, 8, 460) : new Vector3(460, 8, 4), new Color(.3f, .3f, .32f), true);
            }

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

        static readonly float[] RoadCoords = { -150f, -30f, 30f, 150f };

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

        /// تنظيم شبيه بـ PUBG: بلدات صغيرة (مبنى رئيسي + مبانٍ حوله) تفصل بينها صحراء مفتوحة وأربعة طرق رئيسية.
        static void BuildKitCity(Transform root, System.Random rnd)
        {
            var city = new GameObject("City").transform; city.SetParent(root, false);
            var placed = new System.Collections.Generic.List<(Vector2 p, float r)>();

            // المراكز (البلدات)
            foreach (var e in Enterables)
            {
                string hres = e.res; float hsize = e.size;
                if (!GlbLoader.Available(hres))
                {   // ملف ثقيل/غير موجود: استبدله بمصنع أو كراج
                    bool g = (e.gx + e.gz) % 2 == 0;
                    hres = g ? "Bld_Garage" : "Bld_Factory"; hsize = g ? 26f : 38f;
                    if (!GlbLoader.Available(hres)) continue;
                }
                var pos = new Vector3(e.gx * 60, 0, e.gz * 60);
                PlaceProp(city, hres, hsize, pos, 0f, 130f);
                placed.Add((new Vector2(pos.x, pos.z), hsize * .5f));
                // مبانٍ مساعدة حول المركز (ما عدا الحمام الصغير)
                if (hsize < 20f) continue;
                int want = 3, tries = 0;
                while (want > 0 && tries++ < 60)
                {
                    string fill = rnd.Next(3) == 0 ? "Bld_Garage" : "Bld_Factory";
                    if (!GlbLoader.Available(fill)) break;
                    float fs = fill == "Bld_Garage" ? 22f : 30f;
                    float ang = (float)rnd.NextDouble() * 6.283f, dist = hsize * .5f + fs * .5f + 8f + (float)rnd.NextDouble() * 22f;
                    var fp = new Vector2(pos.x + Mathf.Cos(ang) * dist, pos.z + Mathf.Sin(ang) * dist);
                    if (Mathf.Abs(fp.x) > 190f || Mathf.Abs(fp.y) > 190f || OnRoad(fp.x, fp.y, fs * .5f)) continue;
                    bool ok = true;
                    foreach (var q in placed) if (Vector2.Distance(q.p, fp) < q.r + fs * .5f + 5f) { ok = false; break; }
                    if (!ok) continue;
                    PlaceProp(city, fill, fs, new Vector3(fp.x, 0, fp.y), rnd.Next(4) * 90f, 110f);
                    placed.Add((fp, fs * .5f)); want--;
                }
            }

            // أحياء خاصة (حلبة السباق ومبنى HK)
            if (GlbLoader.Available("Prop_Track")) GlbLoader.Spawn("Prop_Track", 52f, city, new Vector3(-120, .07f, 120), 0f, false);
            if (GlbLoader.Available("Building_HK")) GlbLoader.Spawn("Building_HK", 44f, city, new Vector3(120, 0, -120), 0f);

            // أشجار متفرقة بعيدة عن الطرق والمباني
            int trees = 0, tt = 0;
            while (trees < 45 && tt++ < 400)
            {
                float x = -200f + (float)rnd.NextDouble() * 400f, z = -200f + (float)rnd.NextDouble() * 400f;
                if (new Vector2(x, z).magnitude < 25f || OnRoad(x, z, 4f)) continue;
                bool ok = true;
                foreach (var q in placed) if (Vector2.Distance(q.p, new Vector2(x, z)) < q.r + 6f) { ok = false; break; }
                if (!ok) continue;
                string rt = "Tree_" + (rnd.Next(4) + 1);
                if (GlbLoader.Available(rt)) GlbLoader.Spawn(rt, 8f, city, new Vector3(x, 0, z), rnd.Next(360), false, true);
                else KitModels.Spawn("Buildings", "tree_large", 6f, city, new Vector3(x, 0, z), rnd.Next(360), false);
                trees++;
            }
        }

        // مبانٍ مهجورة قابلة للدخول (تُحمَّل عند الاقتراب فقط). المفتاح: خلية الشبكة.
        static readonly (int gx, int gz, string res, float size)[] Enterables =
        {
            (2, 2, "Bld_School", 44f), (-2, -2, "Bld_Warehouse", 44f), (3, 0, "Bld_Factory", 44f),
            (-3, 0, "Bld_Garage", 30f), (0, 3, "Bld_WarehouseInt", 44f), (0, -3, "Bld_Street", 110f),
            (-3, -3, "Bld_Bathroom", 12f),
        };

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
        string live = ""; float nextInfo;
        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string c, string st, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
                msg = c + "\n" + (st.Length > 300 ? st.Substring(0, 300) : st);
        }
        void OnGUI()
        {
            var hud = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 38), fontStyle = FontStyle.Bold };
            hud.normal.textColor = Color.white;
            GUI.Label(new Rect(Screen.width * .07f, Screen.height * .12f, 500, Screen.height * .08f),
                "Enemies: " + EnemyAI.AliveCount + "   Kills: " + EnemyAI.Kills + "   Wave: " + EnemyDirector.Wave, hud);
            var small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 55) };
            small.normal.textColor = Color.green;
            if (Time.unscaledTime > nextInfo)
            {
                nextInfo = Time.unscaledTime + .5f;
                int vis = 0; foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.isVisible) vis++;
                var c = Camera.main;
                var pcx = Object.FindFirstObjectByType<PlayerController>();
                live = " J=" + (pcx != null ? pcx.JumpPresses : -1) + " G=" + (pcx != null && pcx.GroundedNow ? 1 : 0) + " vis=" + vis + " cam=" + (c != null ? c.transform.position.ToString("F0") : "null");
            }
            GUI.Label(new Rect(10, Screen.height - Screen.height / 14f, Screen.width - 20, Screen.height / 14f), Info + live, small);
            var bs = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(14, Screen.height / 40) };
            if (GUI.Button(new Rect(Screen.width * .5f - 120, Screen.height * .12f, 240, Screen.height * .09f),
                    Gfx.Unlit ? "Mode: UNLIT (tap=LIT)" : "Mode: LIT (tap=UNLIT)", bs))
                Gfx.ToggleShaders();
            var wsys = Object.FindFirstObjectByType<WeaponSystem>();
            if (wsys != null && wsys.Current != null && wsys.Current.model != null)
            {
                var gf = wsys.Current.model.GetComponent<GunFlip>();
                if (gf != null)
                {
                    float bw = 200, bh = Screen.height * .08f, by = Screen.height * .22f;
                    if (GUI.Button(new Rect(Screen.width * .5f - bw - 6, by, bw, bh), "Gun: flip dir", bs)) gf.Toggle(1);
                    if (GUI.Button(new Rect(Screen.width * .5f + 6, by, bw, bh), "Gun: flip up", bs)) gf.Toggle(2);
                }
            }
            {
                float tw = Screen.width * .2f, th = Screen.height * .08f, ty = Screen.height * .31f;
                var tpc = Object.FindFirstObjectByType<PlayerController>();
                if (tpc != null)
                {
                    if (GUI.Button(new Rect(Screen.width * .5f - tw * 1.5f - 8, ty, tw, th), "TP: Showcase", bs)) tpc.Teleport(new Vector3(0, 1.2f, -12));
                    if (GUI.Button(new Rect(Screen.width * .5f - tw * .5f, ty, tw, th), "TP: HK city", bs)) tpc.Teleport(new Vector3(120, 1.2f, -80));
                    if (GUI.Button(new Rect(Screen.width * .5f + tw * .5f + 8, ty, tw, th), "TP: Start", bs)) tpc.Teleport(new Vector3(0, 1.2f, 0));
                }
            }
            if (msg.Length == 0) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 45), wordWrap = true };
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(10, Screen.height * .35f, Screen.width - 20, Screen.height * .6f), msg, style);
        }
    }
}
