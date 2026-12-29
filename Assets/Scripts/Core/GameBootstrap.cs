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
            IslandTerrainStreamer.LoadRanges();
            Sfx.PrepareDetails();
            FootprintPool.Prepare(root);
            root.gameObject.AddComponent<SurfaceMarks>();
            var birds = Resources.Load<AudioClip>("Audio/ForestLoop");
            if (birds != null)
            {
                var forest = root.gameObject.AddComponent<AudioSource>();
                forest.clip = birds;
                forest.loop = true;
                forest.spatialBlend = 0f;
                forest.volume = .48f;
                forest.priority = 110;
                forest.Play();
            }
            BuildWorld(root);
            if (graphics) graphics.BindSun(RenderSettings.sun);
            BuildPlayer(root);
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
            cam.backgroundColor = SkyDome.Horizon;
            var daylight = SkyDome.Create(root, cam, RenderSettings.sun);
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            Fx.BindListener(cam.transform);
            cam.gameObject.AddComponent<ShoreView>().Bind(cam);
            var storm=new GameObject("Zone weather");
            storm.transform.SetParent(root,false);
            storm.AddComponent<StormView>().Bind(cam.transform, daylight);

            var pgo = new GameObject("Player");
            pgo.transform.SetParent(root);
            pgo.transform.position = new Vector3(0, .05f, -10f);
            var pc = pgo.AddComponent<PlayerController>();
            root.GetComponent<IslandTerrainStreamer>().BindPlayer(pc);
            root.GetComponent<IslandDistrictBuilder>().BindPlayer(pc);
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
            ugo.AddComponent<GameUI>().Init(pc, rig, ws, hp, daylight);

            GunLookFix.BindLocal(ws);
            WarZone.Net.NetWeaponSync.BindLocal(pc, ws, pgo.GetComponent<AnimalCompanion>());

            var dgo = new GameObject("EnemyDirector"); dgo.transform.SetParent(root);
            dgo.AddComponent<EnemyDirector>().Init(root, pc, hp);

            var ngo = new GameObject("NetLobby"); ngo.transform.SetParent(root);
            ngo.AddComponent<WarZone.Net.NetLobby>();
            pc.BoardTransport();
        }

        // ---------------- العالم ----------------
        static void BuildWorld(Transform root)
        {


            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var g = new GameObject("Sun"); g.transform.SetParent(root);
                sun = g.AddComponent<Light>(); sun.type = LightType.Directional;
            }
            RenderSettings.sun = sun;
            sun.shadowStrength = .78f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = .00148f; RenderSettings.fogColor = SkyDome.Horizon;

            // Stream a 4 km island foundation around the player instead of the old 450 m boxed test floor.
            root.gameObject.AddComponent<IslandTerrainStreamer>();
            root.gameObject.AddComponent<IslandDistrictBuilder>();

            // طرق
            var road = new Color(.1f, .1f, .11f);
            var roadZ = WorldSurface.Load("Asphalt_02");
            var roadX = roadZ;
            var rTex = roadZ ? null : Resources.Load<Texture2D>("Tex/road");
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

            BuildCars(root);
            YemenBeacon.Build(root);
            RiverLaunch.Spawn(root, 2, 66.8f, -60f, 174f);
            RiverLaunch.Spawn(root, 3, 98f, -262f, -16f);

            // أهداف تدريب
            foreach (var p in new[] { new Vector3(-8, 0, 18), new Vector3(0, 0, 24), new Vector3(8, 0, 30), new Vector3(-14, 0, 32),
                                      new Vector3(30, 0, 60), new Vector3(30, 0, 100), new Vector3(30, 0, 140) })
                Dummy(root, p);

            ShowcaseProps.Build(root);
            JetFlight.Create(root, new Vector3(0f, 0f, -48f), 180f);

            // براميل متفجرة
            foreach (var p in new[] { new Vector3(4, 0, 20), new Vector3(5, 0, 20.9f), new Vector3(-12, 0, 26), new Vector3(14, 0, 6) })
            {
                var bar = GlbLoader.Spawn("Crate_4", .9f, root, p, 0f);
                if (bar == null) continue;
                bar.name = "Barrel";
                bar.AddComponent<Health>().Init(30f, 0f);
                bar.AddComponent<ExplosiveBarrel>();
            }
        }

        // Shared by world generation and both tactical maps to prevent coordinate drift.
        public static readonly float[] RoadCoords = { -150f, -30f, 30f, 150f };

        static void PlaceProp(Transform parent, IslandSkyline skyline, string res, float size, Vector3 pos, float yaw, float near)
        {
            var g = new GameObject("Bld_" + res); g.transform.SetParent(parent, false);
            g.transform.position = pos;
            var p = g.AddComponent<ProximityProp>();
            p.res = res; p.size = size; p.near = res.StartsWith("Nb_") ? 330f : near; p.createCollider = true; p.enterable = true; p.yaw = yaw;
            p.exterior = skyline.Attach(p);
        }

        /// Imported buildings spread over the island, each on a forest clearing (see ForestField.PlotCenter).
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
            ("Bld_House1", 10f, -120f, 200f, 0f),
            ("Bld_Brick", 20f, 280f, 40f, 90f),
            ("Bld_Brick", 20f, -1320f, 920f, 90f),
            ("Bld_House3", 10f, -1160f, 920f, 180f),
            ("Bld_Office", 19.5f, -1240f, 1080f, 270f),
            ("Bld_House4", 9f, -1480f, 920f, 0f),
            ("Bld_House2", 9f, -1400f, 1080f, 90f),
            ("Bld_House3", 10f, 1400f, -1080f, 180f),
            ("Bld_Office", 19.5f, 1480f, -920f, 270f),
            ("Bld_House4", 9f, 1320f, -920f, 0f),
            ("Bld_House2", 9f, 1240f, -1080f, 90f),
            ("Bld_Office", 19.5f, -1400f, -1080f, 270f),
            ("Bld_House4", 9f, -1240f, -1160f, 0f),
            ("Bld_House2", 9f, -1480f, -920f, 90f),
            ("Bld_House4", 9f, 1080f, 1080f, 0f),
            ("Bld_House2", 9f, 920f, 1080f, 90f),
            ("Bld_House1", 10f, 1000f, 920f, 180f),
            ("Bld_Brick", 20f, 1240f, 1080f, 270f),
            ("Bld_House2", 9f, -920f, -200f, 90f),
            ("Bld_House1", 10f, -1080f, -280f, 180f),
            ("Bld_Brick", 20f, -1080f, -120f, 270f),
            // hangars, villas and enterable buildings (Nb_*) spread over the island
            ("Nb_TwoStory", 14.85f, -730f, -160f, 270f),
            ("Nb_HangarGreen", 34.0f, 530f, -160f, 90f),
            ("Nb_HangarRust", 34.0f, -220f, 330f, 270f),
            ("Nb_TwoStory", 14.85f, 70f, -500f, 180f),
            ("Nb_Navy", 32.0f, -870f, -840f, 270f),
            ("Nb_Garage", 14.94f, -730f, 280f, 90f),
            ("Nb_Outpost", 15.4f, -1070f, 530f, 0f),
            ("Nb_HangarRed", 34.0f, -1120f, -390f, 90f),
            ("Nb_TowerE", 12.5f, 530f, -1230f, 180f),
            ("Nb_Station", 15.44f, -730f, -1130f, 270f),
            ("Nb_HangarTeal", 34.0f, -450f, 630f, 180f),
            ("Nb_Garage", 14.94f, -500f, -400f, 0f),
            ("Nb_Restaurant", 18.0f, 560f, -950f, 270f),
            ("Nb_HangarRed", 34.0f, -860f, -630f, 270f),
            ("Nb_Gas", 25.5f, -720f, -550f, 270f),
            ("Nb_Station", 15.44f, -550f, -490f, 0f),
            ("Nb_HangarGreen", 34.0f, -650f, 210f, 180f),
            ("Nb_HangarGray", 34.0f, 420f, -1100f, 270f),
            ("Nb_HangarGray", 34.0f, -550f, -150f, 90f),
            ("Nb_Villa", 15.6f, 480f, 80f, 270f),
            ("Nb_Outpost", 15.4f, 470f, -260f, 270f),
            ("Nb_Blue", 15.46f, -190f, -1080f, 0f),
            ("Nb_Station", 15.44f, 1240f, 490f, 270f),
            ("Nb_Santorini", 30.0f, -980f, -490f, 0f),
            ("Nb_Green", 13.18f, 420f, -560f, 180f),
            ("Nb_HangarTeal", 34.0f, -680f, -1020f, 90f),
            ("Nb_Gas", 25.5f, -860f, 570f, 90f),
            ("Nb_Container", 13.48f, 240f, 680f, 180f),
            ("Nb_Clinic", 15.4f, -60f, -1030f, 270f),
            ("Nb_Clinic", 15.4f, -50f, 600f, 0f),
            ("Nb_TowerE", 12.5f, -180f, -440f, 90f),
            ("Nb_Garage", 14.94f, -110f, -1310f, 180f),
            ("Nb_Restaurant", 18.0f, 870f, 460f, 90f),
            ("Nb_Terracotta", 34.0f, -1110f, -740f, 0f),
            ("Nb_Restaurant", 18.0f, -330f, -1200f, 90f),
            ("Nb_Container", 13.48f, 840f, 580f, 0f),
            ("Nb_HangarRust", 34.0f, -970f, 390f, 180f),
            ("Nb_Garden", 30.0f, 60f, 450f, 90f),
            ("Nb_VillaE", 13.4f, -70f, -540f, 180f),
            ("Nb_Villa", 15.6f, -650f, -380f, 0f),
            ("Nb_TwoStory", 14.85f, 1120f, 540f, 90f),
            ("Nb_Blue", 15.46f, -1200f, -160f, 270f),
            ("Nb_Container", 13.48f, 90f, -1120f, 270f),
            ("Nb_Garden", 30.0f, -930f, 930f, 0f),
            ("Nb_Green", 13.18f, 710f, -620f, 0f),
            ("Nb_Blue", 15.46f, -610f, -610f, 0f),
            ("Nb_VillaE", 13.4f, 50f, -660f, 90f),
        };

        static void BuildKitCity(Transform root)
        {
            var city = new GameObject("City").transform; city.SetParent(root, false);
            var skyline = city.gameObject.AddComponent<IslandSkyline>();
            foreach (var b in Layout)
            {
                if (!GlbLoader.Available(b.res)) continue;
                bool tower = b.res == "Bld_Tower";
                // the tower sits a little lower so that its first step stays easy to walk onto
                float y = IslandTerrainStreamer.SampleHeight(b.x, b.z) + (tower ? -.1f : .05f);
                PlaceProp(city, skyline, b.res, b.size, new Vector3(b.x, y, b.z), b.yaw, tower ? 420f : 260f);
            }

            // حلبة السباق
            if (GlbLoader.Available("Prop_Track")) GlbLoader.Spawn("Prop_Track", 52f, city, new Vector3(-120, .07f, 120), 0f, false);
        }

        // مبانٍ مهجورة قابلة للدخول (تُحمَّل عند الاقتراب فقط). المفتاح: خلية الشبكة.

        static void BuildCars(Transform root)
        {
            var cars = new GameObject("Cars").transform;
            cars.SetParent(root, false);
            if (GlbLoader.Available("Car_Bugatti"))
            {
                void Park(byte slot, float x, float z, float yaw)
                {
                    float y = IslandTerrainStreamer.MeshHeight(x,z);
                    var car = GlbLoader.Spawn("Car_Bugatti",4.5f,cars,new Vector3(x,y,z),yaw);
                    if (car != null) car.AddComponent<TrainingCar>().SetCarSlot(slot);
                }
                Park(0,27.2f,-60f,0f);
                Park(1,32.8f,60f,180f);
                Park(4,-30f,-76f,0f);
                Park(5,-30f,64f,180f);
                Park(6,150f,-85f,0f);
            }
        }

        static void Dummy(Transform root, Vector3 pos)
        {
            var g = GlbLoader.Spawn("Enemy_Soldier2", 1.78f, root, pos, 180f, false, true);
            if (g == null) return;
            g.AddComponent<Health>().Init(100f, 0f);
            var hit = g.AddComponent<BoxCollider>();
            hit.center = Vector3.up * .74f;
            hit.size = new Vector3(.52f, 1.48f, .32f);
            var head = new GameObject("Head").transform;
            head.SetParent(g.transform, false);
            head.localPosition = Vector3.up * 1.62f;
            head.gameObject.AddComponent<SphereCollider>().radius = .15f;
            g.AddComponent<Target>();
        }
    }

    /// يعرض آخر خطأ يحدث أثناء اللعب بخط صغير أحمر (للتشخيص على الجهاز).
    public class ErrorOverlay : MonoBehaviour
    {
        string msg = "";
        public static string Info = "";
        PlayerController tpc;
        WeaponSystem wsys;
        GameObject cachedModel;
        GunFlip gf;
        GUIStyle weaponStyle, errorStyle;
        string weaponLine = "", weaponInfo = "";
        int visibleAtOpen;
        internal void Bind(PlayerController player, WeaponSystem weapons)
        {
            tpc = player;
            wsys = weapons;
        }

        internal void Show()
        {
            dev = true;
            nextInfo = -1f;
            visibleAtOpen = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r && r.isVisible) visibleAtOpen++;
            if (wsys) wsys.RequestWeaponInfo();
        }

        internal void SetWeaponInfo(string value)
        {
            weaponInfo = value;
            weaponLine = "WPN " + value;
        }
        string live = ""; float nextInfo;
        void OnEnable() { Application.logMessageReceived += OnLog; }
        void OnDisable() { Application.logMessageReceived -= OnLog; }
        void OnLog(string c, string st, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
                msg = c + "\n" + (st.Length > 300 ? st.Substring(0, 300) : st);
        }
        bool dev;
        internal bool IsOpen => dev;
        void OnGUI()
        {
            float W = Screen.width, H = Screen.height;
            if (dev && UiKit.Button(new Rect(W * .012f, H * .46f, W * .055f, H * .07f), "X", true))
                dev = false;
            if (dev)
            {
                float pw = W * .27f, bh = H * .075f, gap = H * .012f, px = W * .075f, py = H * .30f;
                GameObject model = wsys && wsys.Current != null ? wsys.Current.model : null;
                if (cachedModel != model)
                {
                    cachedModel = model;
                    gf = model ? model.GetComponent<GunFlip>() : null;
                }
                int rows = 5 + (gf != null ? 1 : 0);
                float lw = W * .78f; // عرض اللوحة وسطري المعلومات؛ الأزرار تبقى بعرضها الأصلي pw
                UiKit.Panel(new Rect(px - 8, py - 8, lw + 16, rows * (bh + gap) + 8));
                float y = py;
                if (UiKit.Button(new Rect(px, y, pw, bh), Gfx.Unlit ? "Shader: UNLIT" : "Shader: LIT")) Gfx.ToggleShaders();
                y += bh + gap;
                if (tpc != null && !Net.NetLobby.InRoom)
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
                    live = Info + "FPS " + AdaptiveGraphics.AverageFps + "/" + AdaptiveGraphics.TargetFps + " Q " +
                        AdaptiveGraphics.ActiveQuality + "/" + AdaptiveGraphics.RequestedQuality + " HW " +
                        AdaptiveGraphics.HardwareCeiling + " vis@open " + visibleAtOpen;
                    if (live.Length > 60) live = live.Substring(0, 60);
                }
                UiKit.Label(new Rect(px, y, lw, bh), live, Color.green);
                y += bh + gap;
                UiKit.Label(new Rect(px, y, lw, bh), weaponInfo.Length == 0 ? "WPN: -" : weaponInfo, Color.cyan);
            }
            // سطر تشخيص صغير ظاهر دائماً (بدون زر) لمعرفة سبب اختفاء السلاح مع البدلات
            if (!dev && weaponInfo.Length > 0)
            {
                if (weaponStyle == null)
                {
                    weaponStyle = new GUIStyle(GUI.skin.label);
                    weaponStyle.normal.textColor = Color.cyan;
                }
                weaponStyle.fontSize = Mathf.Max(12, Screen.height / 55);
                GUI.Label(new Rect(W * .30f, H * .005f, W * .5f, H * .05f), weaponLine, weaponStyle);
            }
            if (!dev || msg.Length == 0) return;
            if (errorStyle == null)
            {
                errorStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
                errorStyle.normal.textColor = Color.red;
            }
            errorStyle.fontSize = Mathf.Max(14, Screen.height / 45);
            GUI.Label(new Rect(10, Screen.height * .35f, Screen.width - 20, Screen.height * .6f), msg, errorStyle);
        }

    }
}
