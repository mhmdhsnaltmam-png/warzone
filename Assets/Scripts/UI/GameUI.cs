using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone
{
    /// الواجهة بالكامل تُبنى من الكود: أزرار لمس، HUD، إعدادات، شاشة الموت — بالعربية
    public class GameUI : MonoBehaviour
    {
        PlayerController pc; CameraRig rig; WeaponSystem ws; Health hp;
        Font font; Sprite circle, ring; Transform cv; RectTransform safe;
        readonly System.Collections.Generic.List<GameObject> flightHide = new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<Image> enemyDots = new System.Collections.Generic.List<Image>();
        bool flight; Text statsTxt, mapTitle, grenadeTxt; GameObject flightRoot; RectTransform miniMap; Image playerDot;
        const float MiniMapRange = 250f;
        readonly Color accent = new Color(1f, .62f, .1f), dark = new Color(0, 0, 0, .45f), light = new Color(1, 1, 1, .22f);

        RectTransform healthFill, armorFill; Text healthTxt, armorTxt, ammoTxt, nameTxt, msgTxt;
        Image vignette; Image[] slotImgs; Text[] slotTxt;
        Image sprintImg, crouchImg, proneImg, aimImg, fpsImg30, fpsImg60; Image[] qImgs;
        RectTransform[] cross = new RectTransform[4]; GameObject crossRoot, hitMarker, pausePanel, deadPanel;
        Image[] hitBars; float hitT, dmgT, lastHp = 100f; Color hitCol;
        readonly Vector3 spawn = new Vector3(0, .05f, -10f);

        public void Init(PlayerController p, CameraRig r, WeaponSystem w, Health h)
        {
            pc = p; rig = r; ws = w; hp = h;
            font = Resources.Load<Font>("Fonts/ArabicFont");
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans Arabic", "Noto Naskh Arabic", "Droid Arabic Naskh", "Arial", "Roboto" }, 40);
            circle = MakeCircle(); ring = MakeRing();
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem"); es.transform.SetParent(transform);
                es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>();
            }
            var go = new GameObject("Canvas"); go.transform.SetParent(transform, false);
            var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay;
            var cs = go.AddComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920, 1080); cs.matchWidthOrHeight = .5f;
            go.AddComponent<GraphicRaycaster>(); cv = go.transform;

            BuildControls(); BuildHud(); BuildPause(); BuildDead();
            ws.Changed += RefreshWeapon; ws.HitMarker += OnHit; hp.Changed += OnHealth; hp.Died += OnDied;
            ApplySettings(); RefreshWeapon(); OnHealth(hp);
        }

        // ---------- أدوات بناء ----------
        Sprite MakeCircle()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f));
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(n / 2f - d)));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
        }

        Sprite MakeRing()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f));
                    float outer = Mathf.Clamp01(n / 2f - d), inner = Mathf.Clamp01(d - (n / 2f - 5f));
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Min(outer, inner)));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f));
        }

        /// وضع الطيران: إخفاء أزرار القتال الأرضي (تبقى عصا الحركة وسحب الكاميرا)
        public void SetFlight(bool f)
        {
            flight = f;
            if (flightRoot != null) flightRoot.SetActive(f);
            foreach (var g in flightHide) if (g != null) g.SetActive(!f);
            if (ammoTxt != null) ammoTxt.gameObject.SetActive(!f);
            if (nameTxt != null) nameTxt.gameObject.SetActive(!f);
            if (crossRoot != null && f) crossRoot.SetActive(false);
        }

        RectTransform Rt(string n, Transform parent, Vector2 amin, Vector2 amax, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = amin; rt.anchorMax = amax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }
        RectTransform Stretch(string n, Transform parent) => Rt(n, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image Img(RectTransform rt, Color c, Sprite sp = null, bool ray = false)
        {
            var i = rt.gameObject.AddComponent<Image>(); i.color = c; i.sprite = sp; i.raycastTarget = ray; return i;
        }
        Text Txt(RectTransform rt, string s, int size, Color col)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.color = col; t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false; t.text = ArabicText.Fix(s);
            return t;
        }
        void SetT(Text t, string s) { t.text = ArabicText.Fix(s); }

        TouchButton CBtn(Transform parent, string label, Vector2 anchor, Vector2 pos, float size, int fs, out Image img)
        {
            var rt = Rt(label, parent, anchor, anchor, pos, new Vector2(size, size));
            img = Img(rt, dark, circle, true);
            var rg = Img(Stretch("Ring", rt), new Color(1, 1, 1, .8f), ring);
            var tb = rt.gameObject.AddComponent<TouchButton>();
            Txt(Stretch("T", rt), label, fs, Color.white);
            flightHide.Add(rt.gameObject);
            return tb;
        }

        Button PBtn(Transform parent, string label, Vector2 pos, Vector2 size, Action act, out Image img)
        {
            var rt = Rt(label, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, size);
            img = Img(rt, new Color(1, 1, 1, .2f), null, true);
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.onClick.AddListener(() => act());
            Txt(Stretch("T", rt), label, 34, Color.white);
            return b;
        }

        void MakeSlider(Transform parent, string label, float y, float min, float max, float val, Action<float> cb)
        {
            var c = new Vector2(.5f, .5f);
            Txt(Rt("L", parent, c, c, new Vector2(0, y + 45), new Vector2(700, 50)), label, 34, Color.white);
            var rt = Rt("Slider", parent, c, c, new Vector2(0, y), new Vector2(640, 40));
            Img(rt, Color.clear, null, true);
            var bg = Rt("Bg", rt, new Vector2(0, .5f), new Vector2(1, .5f), Vector2.zero, new Vector2(0, 10)); Img(bg, light);
            var fa = Rt("FillArea", rt, new Vector2(0, .5f), new Vector2(1, .5f), Vector2.zero, new Vector2(0, 10));
            var fill = Stretch("Fill", fa); Img(fill, accent);
            var ha = Stretch("HandleArea", rt); ha.offsetMin = new Vector2(20, 0); ha.offsetMax = new Vector2(-20, 0);
            var hd = Rt("Handle", ha, new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(44, 44));
            var hi = Img(hd, Color.white, circle, true);
            var sl = rt.gameObject.AddComponent<Slider>();
            sl.fillRect = fill; sl.handleRect = hd; sl.targetGraphic = hi; sl.minValue = min; sl.maxValue = max; sl.value = val;
            sl.onValueChanged.AddListener(v => cb(v));
        }

        // ---------- أزرار اللمس ----------
        void BuildControls()
        {
            var look = Stretch("LookArea", cv); Img(look, Color.clear, null, true);
            look.gameObject.AddComponent<TouchButton>().onDrag = d => rig.AddLook(d);

            safe = Stretch("Safe", cv);
            Rect sa = Screen.safeArea;
            safe.anchorMin = new Vector2(sa.xMin / Screen.width, sa.yMin / Screen.height);
            safe.anchorMax = new Vector2(sa.xMax / Screen.width, sa.yMax / Screen.height);
            safe.offsetMin = safe.offsetMax = Vector2.zero;

            // عصا الحركة
            var zone = Rt("JoyZone", safe, Vector2.zero, new Vector2(.45f, .7f), Vector2.zero, Vector2.zero);
            Img(zone, Color.clear, null, true);
            var c = new Vector2(.5f, .5f);
            var b = Rt("Base", zone, c, c, new Vector2(-150, -120), new Vector2(260, 260)); Img(b, new Color(1, 1, 1, .12f), circle);
            var h = Rt("Handle", b, c, c, Vector2.zero, new Vector2(110, 110)); Img(h, new Color(1, 1, 1, .4f), circle);
            var joy = zone.gameObject.AddComponent<TouchJoystick>(); joy.zone = zone; joy.baseRt = b; joy.handle = h;
            pc.joystick = joy;

            Vector2 BR = new Vector2(1, 0), BL = new Vector2(0, 0), TC = new Vector2(.5f, 1), TR = new Vector2(1, 1);
            Image tmp;
            // يمين: النار كبير في الزاوية، وحوله الأزرار الثانوية بتناسق (قوس)
            var fire = CBtn(safe, "نار", BR, new Vector2(-200, 200), 200, 42, out tmp);
            tmp.color = new Color(.85f, .18f, .12f, .6f);
            fire.onDown = () => ws.PressFire(true); fire.onUp = () => ws.PressFire(false); fire.onDrag = d => rig.AddLook(d);
            CBtn(safe, "قفز", BR, new Vector2(-95, 440), 110, 28, out tmp).onDown = () => pc.Jump();
            CBtn(safe, "تصويب", BR, new Vector2(-300, 400), 110, 26, out aimImg).onDown = () => ws.ToggleAim();
            CBtn(safe, "تلقيم", BR, new Vector2(-440, 190), 110, 26, out tmp).onDown = () => ws.Reload();
            CBtn(safe, "قنبلة", BR, new Vector2(-440, 400), 110, 26, out tmp).onDown = () => ws.ThrowGrenade();
            // يسار: فوق العصا بمحاذاة واحدة
            CBtn(safe, "جري", BL, new Vector2(95, 470), 100, 26, out sprintImg).onDown = () => pc.ToggleSprint();
            CBtn(safe, "انحناء", BL, new Vector2(215, 470), 100, 24, out crouchImg).onDown = () => pc.ToggleCrouch();
            CBtn(safe, "انبطاح", BL, new Vector2(335, 470), 100, 24, out proneImg).onDown = () => pc.ToggleProne();
            // أعلى اليمين
            CBtn(safe, "إعدادات", TR, new Vector2(-70, -70), 90, 20, out tmp).onDown = () => SetPause(true);
            CBtn(safe, "المنظور", TR, new Vector2(-175, -70), 90, 20, out tmp).onDown = () => rig.ToggleView();

            // خانات الأسلحة
            slotImgs = new Image[ws.slots.Length]; slotTxt = new Text[ws.slots.Length];
            for (int i = 0; i < ws.slots.Length; i++)
            {
                int k = i;
                var rt = Rt("Slot" + i, safe, TC, TC, new Vector2((i - (ws.slots.Length - 1) / 2f) * 118, -42), new Vector2(110, 50));
                slotImgs[i] = Img(rt, dark, null, true); flightHide.Add(rt.gameObject);
                rt.gameObject.AddComponent<TouchButton>().onDown = () => ws.Select(k);
                slotTxt[i] = Txt(Stretch("T", rt), ws.slots[i].s.nameAr, 18, Color.white);
            }
            BuildFlightControls();
        }

        TouchButton FlightBtn(Transform parent, string label, Vector2 anchor, Vector2 pos, float size, int fs)
        {
            Image img;
            var button = CBtn(parent, label, anchor, pos, size, fs, out img);
            flightHide.Remove(button.gameObject);
            return button;
        }

        void BuildFlightControls()
        {
            flightRoot = Stretch("FlightControls", safe).gameObject;
            Vector2 BR = new Vector2(1, 0);
            var fire = FlightBtn(flightRoot.transform, "نار جوية", BR, new Vector2(-190, 205), 150, 28);
            fire.onDown = () => { if (UavFlight.Active != null) UavFlight.Active.SetGunHeld(true); };
            fire.onUp = () => { if (UavFlight.Active != null) UavFlight.Active.SetGunHeld(false); };
            FlightBtn(flightRoot.transform, "صاروخ", BR, new Vector2(-350, 400), 105, 22).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.LaunchMissile(); };
            FlightBtn(flightRoot.transform, "مسح", BR, new Vector2(-230, 400), 105, 22).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.Scan(); };
            FlightBtn(flightRoot.transform, "قفل هدف", BR, new Vector2(-110, 400), 105, 20).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.ToggleTargetLock(); };
            FlightBtn(flightRoot.transform, "قنبلة", BR, new Vector2(-350, 270), 105, 22).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.DropBomb(); };
            FlightBtn(flightRoot.transform, "تكبير", BR, new Vector2(-230, 270), 105, 22).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.ToggleZoom(); };
            FlightBtn(flightRoot.transform, "كاميرا", BR, new Vector2(-110, 270), 105, 22).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.ToggleCamera(); };
            FlightBtn(flightRoot.transform, "خروج", new Vector2(0, 1), new Vector2(80, -80), 90, 20).onDown = () => { if (UavFlight.Active != null) UavFlight.Active.ExitFlight(); };
            flightRoot.SetActive(false);
        }

        // ---------- HUD ----------
        void BuildHud()
        {
            Vector2 TL = new Vector2(0, 1), BC = new Vector2(.5f, 0), C = new Vector2(.5f, .5f);
            healthFill = Bar("Health", TL, new Vector2(240, -50), new Color(.85f, .15f, .15f, .9f), out healthTxt);
            armorFill = Bar("Armor", TL, new Vector2(240, -88), new Color(.2f, .55f, .95f, .9f), out armorTxt);

            statsTxt = Txt(Rt("Stats", safe, TL, TL, new Vector2(240, -126), new Vector2(380, 34)), "", 22, new Color(1, 1, 1, .9f));
            grenadeTxt = Txt(Rt("Grenades", safe, TL, TL, new Vector2(240, -164), new Vector2(380, 30)), "", 20, new Color(1f, .8f, .3f));

            miniMap = Rt("MiniMap", safe, Vector2.one, Vector2.one, new Vector2(-120, -220), new Vector2(200, 200));
            Img(miniMap, new Color(.02f, .05f, .07f, .78f));
            var vline = Rt("MapV", miniMap, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(1, 168)); Img(vline, new Color(1, 1, 1, .15f));
            var hline = Rt("MapH", miniMap, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(168, 1)); Img(hline, new Color(1, 1, 1, .15f));
            var edge = Rt("MapRing", miniMap, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(170, 170)); Img(edge, new Color(1, 1, 1, .45f), ring);
            mapTitle = Txt(Rt("MapTitle", miniMap, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -14), new Vector2(170, 28)), "الأعداء 0", 18, Color.white);
            playerDot = Img(Rt("PlayerDot", miniMap, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(14, 14)), new Color(.3f, 1f, .45f), circle);
            ammoTxt = Txt(Rt("Ammo", safe, BC, BC, new Vector2(0, 95), new Vector2(400, 90)), "", 70, Color.white);
            nameTxt = Txt(Rt("WName", safe, BC, BC, new Vector2(0, 165), new Vector2(400, 50)), "", 32, new Color(1, 1, 1, .8f));
            msgTxt = Txt(Rt("Msg", safe, C, C, new Vector2(0, -130), new Vector2(500, 60)), "جارٍ إعادة التلقيم...", 36, accent);
            msgTxt.enabled = false;

            crossRoot = Rt("Cross", cv, C, C, Vector2.zero, Vector2.zero).gameObject;
            for (int i = 0; i < 4; i++)
            {
                cross[i] = Rt("c" + i, crossRoot.transform, C, C, Vector2.zero, i < 2 ? new Vector2(4, 18) : new Vector2(18, 4));
                Img(cross[i], new Color(1, 1, 1, .9f));
            }
            var hm = Rt("Hit", cv, C, C, Vector2.zero, new Vector2(40, 40)); hitMarker = hm.gameObject; hitBars = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var r = Rt("b" + i, hm, C, C, Vector2.zero, new Vector2(34, 4));
                r.localRotation = Quaternion.Euler(0, 0, i == 0 ? 45 : -45); hitBars[i] = Img(r, Color.white);
            }
            hitMarker.SetActive(false);
            vignette = Img(Stretch("Vignette", cv), new Color(.8f, 0, 0, 0));
        }

        RectTransform Bar(string n, Vector2 anchor, Vector2 pos, Color col, out Text txt)
        {
            var bg = Rt(n, safe, anchor, anchor, pos, new Vector2(380, 28)); Img(bg, dark);
            var fill = Stretch("Fill", bg); Img(fill, col);
            txt = Txt(Stretch("T", bg), "", 22, Color.white);
            return fill;
        }

        void UpdateMiniMap()
        {
            if (miniMap == null || pc == null) return;
            Vector3 center = pc.transform.position;
            if (UavFlight.Active != null && UavFlight.Active.Flying) center = UavFlight.Active.transform.position;
            int used = 0;
            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.IsDead) continue;
                Vector3 d = e.transform.position - center; d.y = 0f;
                if (d.sqrMagnitude > MiniMapRange * MiniMapRange) continue;
                while (used >= enemyDots.Count)
                {
                    var dot = Img(Rt("EnemyDot", miniMap, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(11, 11)), new Color(1f, .2f, .16f), circle);
                    enemyDots.Add(dot);
                }
                var marker = enemyDots[used++];
                marker.gameObject.SetActive(true);
                marker.rectTransform.anchoredPosition = new Vector2(d.x, d.z) / MiniMapRange * 78f;
            }
            for (int i = used; i < enemyDots.Count; i++) enemyDots[i].gameObject.SetActive(false);
            SetT(mapTitle, "الأعداء " + used);
        }

        // ---------- الإعدادات ----------
        void BuildPause()
        {
            pausePanel = Stretch("Pause", cv).gameObject; Img(pausePanel.GetComponent<RectTransform>(), new Color(0, 0, 0, .8f), null, true);
            var p = pausePanel.transform; Image tmp;
            Txt(Rt("Title", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 400), new Vector2(600, 80)), "الإعدادات", 64, accent);
            MakeSlider(p, "حساسية الكاميرا", 280, .3f, 2.5f, CameraRig.Sens, v => CameraRig.Sens = v);
            MakeSlider(p, "مجال الرؤية", 150, 60f, 100f, rig.baseFov, v => { rig.baseFov = v; PlayerPrefs.SetFloat("fov", v); });
            Txt(Rt("QL", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 50), new Vector2(700, 50)), "جودة الرسومات", 34, Color.white);
            string[] qn = { "منخفضة", "متوسطة", "عالية", "فائقة" }; qImgs = new Image[4];
            for (int i = 0; i < 4; i++) { int k = i; PBtn(p, qn[i], new Vector2(-330 + i * 220, -20), new Vector2(200, 70), () => SetQuality(k), out qImgs[i]); }
            Txt(Rt("FL", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -110), new Vector2(700, 50)), "معدل الإطارات", 34, Color.white);
            PBtn(p, "30", new Vector2(-110, -180), new Vector2(200, 70), () => SetFps(30), out fpsImg30);
            PBtn(p, "60", new Vector2(110, -180), new Vector2(200, 70), () => SetFps(60), out fpsImg60);
            PBtn(p, "استئناف", new Vector2(-220, -330), new Vector2(380, 80), () => SetPause(false), out tmp);
            PBtn(p, "إعادة اللعبة", new Vector2(220, -330), new Vector2(380, 80), () => { SetPause(false); Respawn(); }, out tmp);
            pausePanel.SetActive(false);
        }

        void BuildDead()
        {
            deadPanel = Stretch("Dead", cv).gameObject; Img(deadPanel.GetComponent<RectTransform>(), new Color(.25f, 0, 0, .75f), null, true);
            var c = new Vector2(.5f, .5f); Image tmp;
            Txt(Rt("T", deadPanel.transform, c, c, new Vector2(0, 100), new Vector2(800, 120)), "لقد قُتلت", 100, Color.white);
            PBtn(deadPanel.transform, "إعادة المحاولة", new Vector2(0, -80), new Vector2(420, 90), Respawn, out tmp);
            deadPanel.SetActive(false);
        }

        void SetPause(bool on)
        {
            pausePanel.SetActive(on); Time.timeScale = on ? 0f : 1f; ws.PressFire(false);
            if (on) { SetQuality(PlayerPrefs.GetInt("q", 1), false); SetFps(PlayerPrefs.GetInt("fps", 30), false); }
        }

        void ApplySettings() { SetQuality(PlayerPrefs.GetInt("q", 1), true); SetFps(PlayerPrefs.GetInt("fps", 30), true); }

        void SetQuality(int i, bool apply = true)
        {
            i = Mathf.Clamp(i, 0, 3);
            PlayerPrefs.SetInt("q", i);
            for (int k = 0; k < 4; k++) if (qImgs != null && qImgs[k] != null) qImgs[k].color = k == i ? accent : new Color(1, 1, 1, .2f);
            if (!apply) return;
            QualitySettings.SetQualityLevel(Mathf.RoundToInt(i / 3f * (QualitySettings.names.Length - 1)), true);
            QualitySettings.shadowDistance = new[] { 25f, 45f, 80f, 120f }[i];
            QualitySettings.shadows = i == 0 ? ShadowQuality.Disable : i == 1 ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.pixelLightCount = i == 0 ? 0 : i == 1 ? 1 : 2;
            QualitySettings.antiAliasing = i >= 2 ? 2 : 0;
            if (Application.platform == RuntimePlatform.Android)
                QualitySettings.resolutionScalingFixedDPIFactor = new[] { .65f, .8f, .9f, 1f }[i];
        }

        void SetFps(int v, bool apply = true)
        {
            PlayerPrefs.SetInt("fps", v);
            if (fpsImg30 != null) { fpsImg30.color = v == 30 ? accent : new Color(1, 1, 1, .2f); fpsImg60.color = v == 60 ? accent : new Color(1, 1, 1, .2f); }
            if (apply) Application.targetFrameRate = v;
        }

        void Respawn()
        {
            deadPanel.SetActive(false); pc.enabled = true; ws.enabled = true;
            hp.Init(100f, 50f); ws.ResetAmmo(); pc.Teleport(spawn); rig.yaw = 0; rig.pitch = 0;
        }

        // ---------- أحداث ----------
        void RefreshWeapon()
        {
            var c = ws.Current; if (c == null) return;
            ammoTxt.text = c.mag + " / " + c.reserve;
            SetT(nameTxt, c.s.nameAr);
            for (int i = 0; i < slotImgs.Length; i++) slotImgs[i].color = i == ws.index ? new Color(accent.r, accent.g, accent.b, .7f) : dark;
        }

        void OnHealth(Health h)
        {
            if (h.health < lastHp) dmgT = 1f;
            lastHp = h.health;
            healthFill.anchorMax = new Vector2(Mathf.Clamp01(h.health / h.maxHealth), 1);
            armorFill.anchorMax = new Vector2(h.maxArmor > 0 ? Mathf.Clamp01(h.armor / h.maxArmor) : 0, 1);
            SetT(healthTxt, "الصحة " + Mathf.CeilToInt(h.health));
            SetT(armorTxt, "الدرع " + Mathf.CeilToInt(h.armor));
        }

        void OnHit(bool kill)
        {
            hitT = .25f; hitCol = kill ? new Color(1, .2f, .2f) : Color.white; hitMarker.SetActive(true);
            foreach (var b in hitBars) b.color = hitCol;
        }

        void OnDied(Health h, GameObject src)
        {
            deadPanel.SetActive(true); pc.enabled = false; ws.PressFire(false); ws.enabled = false;
        }

        void Update()
        {
            UpdateMiniMap();
            if (grenadeTxt != null) SetT(grenadeTxt, "قنابل " + ws.Grenades);
            float dt = Time.unscaledDeltaTime;
            float g = 12f + ws.ComputeSpread() * 10f;
            cross[0].anchoredPosition = new Vector2(0, g + 9); cross[1].anchoredPosition = new Vector2(0, -g - 9);
            cross[2].anchoredPosition = new Vector2(-g - 9, 0); cross[3].anchoredPosition = new Vector2(g + 9, 0);
            crossRoot.SetActive(!flight && !(ws.Aiming && ws.Current != null && ws.Current.s.scope));
            SetT(statsTxt, "الأعداء " + EnemyAI.AliveCount + "    القتلى " + EnemyAI.Kills + "    الموجة " + EnemyDirector.Wave);

            if (hitT > 0f) { hitT -= dt; if (hitT <= 0f) hitMarker.SetActive(false); }
            if (dmgT > 0f) dmgT = Mathf.MoveTowards(dmgT, 0f, dt * 1.5f);
            vignette.color = new Color(.8f, 0, 0, dmgT * .45f);
            msgTxt.enabled = ws.Reloading;

            Color on = new Color(accent.r, accent.g, accent.b, .65f);
            sprintImg.color = pc.sprinting ? on : dark;
            crouchImg.color = pc.stance == Stance.Crouch ? on : dark;
            proneImg.color = pc.stance == Stance.Prone ? on : dark;
            aimImg.color = ws.Aiming ? on : dark;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F)) ws.PressFire(true);
            if (Input.GetKeyUp(KeyCode.F)) ws.PressFire(false);
            if (Input.GetKeyDown(KeyCode.R)) ws.Reload();
            if (Input.GetKeyDown(KeyCode.Q)) ws.ToggleAim();
            if (Input.GetKeyDown(KeyCode.V)) rig.ToggleView();
            if (Input.GetKeyDown(KeyCode.Escape)) SetPause(!pausePanel.activeSelf);
            for (int i = 0; i < ws.slots.Length; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) ws.Select(i);
#endif
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) PlayerPrefs.Save();
        }

        void OnApplicationQuit()
        {
            PlayerPrefs.Save();
        }
    }
}
