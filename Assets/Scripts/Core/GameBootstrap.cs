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
            HeadlandSurvey.Load();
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
            root.gameObject.AddComponent<Fleet>();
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

            // The terrain carries asphalt, shoulders and runway. Bridges have separate decks.
            // مبانٍ: مجسمات GLB الحقيقية فقط (حُذفت مباني Kenney القديمة والمكعبات الاحتياطية)
            BuildKitCity(root);

            BuildCars(root);
            YemenBeacon.Build(root);
            RiverLaunch.Spawn(root, 2, River.Centre(-60f)-7.25f, -60f, 186f);
            RiverLaunch.Spawn(root, 3, River.Centre(-262f)+7.25f, -262f, -16f);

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

        static void PlaceProp(Transform parent, IslandSkyline skyline, string res, float size, Vector3 pos, float yaw, float near)
        {
            var g = new GameObject("Bld_" + res); g.transform.SetParent(parent, false);
            g.transform.position = pos;
            var p = g.AddComponent<ProximityProp>();
            p.res = res; p.size = size; p.near = res.StartsWith("Nb_") ? 330f : near; p.createCollider = true; p.enterable = true; p.yaw = yaw;
            p.exterior = skyline.Attach(p);
        }

        /// Imported buildings spread over the island, in immutable loot order. Locations generated by bake_headlands.py.
        public static readonly (string res, float size, float x, float z, float yaw)[] Layout =
        {
            ("Bld_House1", 10f, -59f, 63f, 90f),
            ("Bld_Brick", 20f, -76f, -61f, 180f),
            ("Bld_House3", 10f, -120f, -103f, 45f),
            ("Bld_Office", 19.5f, -118f, -6f, 270f),
            ("Bld_House2", 9f, 192f, 61f, 0f),
            ("Bld_House4", 9f, -59f, -116f, 270f),
            ("Bld_Brick", 20f, 1108f, 992f, 0f),
            ("Bld_House1", 10f, -327f, -42f, 180f),
            ("Bld_House3", 10f, -1218f, 889f, 90f),
            ("Bld_Office", 19.5f, 482f, -856f, 180f),
            ("Bld_House2", 9f, -1216f, -1010f, 270f),
            ("Bld_House4", 9f, 1444f, -910f, 90f),
            ("Bld_House1", 10f, -802f, -254f, 0f),
            ("Bld_House4", 9f, 1162f, 1010f, 90f),
            ("Bld_House2", 9f, -309f, 150f, 180f),
            ("Bld_House3", 10f, -1122f, 919f, 270f),
            ("Bld_Brick", 20f, 536f, -850f, 180f),
            ("Bld_Office", 19.5f, -1198f, -1232f, 90f),
            ("Bld_House1", 10f, 1288f, -856f, 270f),
            ("Bld_House2", 9f, -964f, -362f, 0f),
            // twenty climbable control towers around the island
            ("Bld_Tower", 10.8f, -61f, 116f, 0f),
            ("Bld_Tower", 10.8f, -1170f, 739f, 135f),
            ("Bld_Tower", 10.8f, -369f, 0f, 270f),
            ("Bld_Tower", 10.8f, 758f, -796f, 45f),
            ("Bld_Tower", 10.8f, -808f, -284f, 180f),
            ("Bld_Tower", 10.8f, 982f, 1076f, 315f),
            ("Bld_Tower", 10.8f, -1282f, -1058f, 90f),
            ("Bld_Tower", 10.8f, 1402f, -1006f, 225f),
            ("Bld_Tower", 10.8f, -1002f, 889f, 0f),
            ("Bld_Tower", 10.8f, -399f, -96f, 135f),
            ("Bld_Tower", 10.8f, 596f, -694f, 270f),
            ("Bld_Tower", 10.8f, -1024f, -152f, 45f),
            ("Bld_Tower", 10.8f, 940f, 1004f, 180f),
            ("Bld_Tower", 10.8f, -1132f, -1238f, 315f),
            ("Bld_Tower", 10.8f, 1390f, -796f, 90f),
            ("Bld_Tower", 10.8f, -1050f, 883f, 225f),
            ("Bld_Tower", 10.8f, -363f, -108f, 0f),
            ("Bld_Tower", 10.8f, 710f, -790f, 135f),
            ("Bld_Tower", 10.8f, -1072f, -278f, 270f),
            ("Bld_Tower", 10.8f, 970f, 824f, 45f),
            ("Bld_House1", 10f, -916f, -368f, 0f),
            ("Bld_Brick", 20f, 1072f, 902f, 90f),
            ("Bld_Brick", 20f, -321f, 60f, 90f),
            ("Bld_House3", 10f, -1182f, 829f, 180f),
            ("Bld_Office", 19.5f, 650f, -958f, 270f),
            ("Bld_House4", 9f, -1024f, -1082f, 0f),
            ("Bld_House2", 9f, 1342f, -964f, 90f),
            ("Bld_House3", 10f, -862f, -146f, 180f),
            ("Bld_Office", 19.5f, 994f, 914f, 270f),
            ("Bld_House4", 9f, -393f, 120f, 0f),
            ("Bld_House2", 9f, -1158f, 937f, 90f),
            ("Bld_Office", 19.5f, 566f, -952f, 270f),
            ("Bld_House4", 9f, -1198f, -1184f, 0f),
            ("Bld_House2", 9f, 1330f, -940f, 90f),
            ("Bld_House4", 9f, -958f, -104f, 0f),
            ("Bld_House2", 9f, 940f, 896f, 90f),
            ("Bld_House1", 10f, -273f, 48f, 180f),
            ("Bld_Brick", 20f, -1278f, 829f, 270f),
            ("Bld_House2", 9f, 596f, -898f, 90f),
            ("Bld_House1", 10f, -1060f, -1184f, 180f),
            ("Bld_Brick", 20f, 1462f, -1012f, 270f),
            // hangars, villas and enterable buildings (Nb_*) spread over the island
            ("Nb_TwoStory", 14.85f, -1072f, -194f, 270f),
            ("Nb_HangarGreen", 34.0f, 1456f, -820f, 90f),
            ("Nb_HangarRust", 34.0f, 674f, -754f, 270f),
            ("Nb_TwoStory", 14.85f, -1224f, 829f, 180f),
            ("Nb_Navy", 32.0f, 662f, -682f, 270f),
            ("Nb_Garage", 14.94f, -1102f, -1226f, 90f),
            ("Nb_Outpost", 15.4f, 1366f, -1012f, 0f),
            ("Nb_HangarRed", 34.0f, -1104f, 805f, 90f),
            ("Nb_TowerE", 12.5f, 1510f, -802f, 180f),
            ("Nb_Station", 15.44f, -321f, 6f, 270f),
            ("Nb_HangarTeal", 34.0f, 548f, -766f, 180f),
            ("Nb_Garage", 14.94f, 710f, -868f, 0f),
            ("Nb_Restaurant", 18.0f, -1234f, -1040f, 270f),
            ("Nb_HangarRed", 34.0f, 1486f, -940f, 270f),
            ("Nb_Gas", 25.5f, -862f, -290f, 270f),
            ("Nb_Station", 15.44f, 1072f, 1076f, 0f),
            ("Nb_HangarGreen", 34.0f, -1186f, -1064f, 180f),
            ("Nb_HangarGray", 34.0f, 1384f, -934f, 270f),
            ("Nb_HangarGray", 34.0f, 656f, -880f, 90f),
            ("Nb_Villa", 15.6f, -1210f, -974f, 270f),
            ("Nb_Outpost", 15.4f, 1504f, -838f, 270f),
            ("Nb_Blue", 15.46f, -1030f, -284f, 0f),
            ("Nb_Station", 15.44f, 1084f, 1034f, 270f),
            ("Nb_Santorini", 30.0f, -267f, -30f, 0f),
            ("Nb_Green", 13.18f, -1104f, 943f, 180f),
            ("Nb_HangarTeal", 34.0f, 1354f, -838f, 90f),
            ("Nb_Gas", 25.5f, -1288f, -1142f, 90f),
            ("Nb_Container", 13.48f, 1552f, -826f, 180f),
            ("Nb_Clinic", 15.4f, -904f, -152f, 270f),
            ("Nb_Clinic", 15.4f, 1054f, 998f, 0f),
            ("Nb_TowerE", 12.5f, -1182f, 991f, 90f),
            ("Nb_Garage", 14.94f, -1218f, 949f, 180f),
            ("Nb_Restaurant", 18.0f, 488f, -790f, 90f),
            ("Nb_Terracotta", 34.0f, -1204f, -1136f, 0f),
            ("Nb_Restaurant", 18.0f, 1552f, -922f, 90f),
            ("Nb_Container", 13.48f, -988f, -254f, 0f),
            ("Nb_HangarRust", 34.0f, -1084f, -1064f, 180f),
            ("Nb_Garden", 30.0f, -399f, -42f, 90f),
            ("Nb_VillaE", 13.4f, -1050f, 943f, 180f),
            ("Nb_Villa", 15.6f, 752f, -874f, 0f),
            ("Nb_TwoStory", 14.85f, -1018f, -1142f, 90f),
            ("Nb_Blue", 15.46f, 1474f, -748f, 270f),
            ("Nb_Container", 13.48f, -862f, -188f, 270f),
            ("Nb_Garden", 30.0f, 994f, 1010f, 0f),
            ("Nb_Green", 13.18f, -405f, 156f, 0f),
            ("Nb_Blue", 15.46f, -1230f, 787f, 0f),
            ("Nb_VillaE", 13.4f, 710f, -904f, 90f),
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
                    if (UiKit.Button(new Rect(px, y, tw, bh), "City")) tpc.Teleport(new Vector3(-345, 1.2f, 30));
                    if (UiKit.Button(new Rect(px + tw + gap, y, tw, bh), "Village")) tpc.Teleport(new Vector3(-940, 13.2f, -230));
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
            // Keep the diagnostic line opt-in on the review player.
#if !WZ_REVIEW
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
#endif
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
