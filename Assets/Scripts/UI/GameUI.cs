using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone
{
    /// الواجهة بالكامل تُبنى من الكود: أزرار لمس، HUD، إعدادات، شاشة الموت — بالعربية
    public class GameUI : MonoBehaviour
    {
        PlayerController pc; CameraRig rig; WeaponSystem ws; Health hp; MiniDroneSystem miniDrones; Text miniDroneLabel;
        Font font; Sprite circle, ring, icePanel; Transform cv; RectTransform safe;
        Rect appliedSafeArea; Vector2Int appliedScreenSize;
        readonly System.Collections.Generic.List<GameObject> flightHide = new System.Collections.Generic.List<GameObject>();
        bool flight; Text statsTxt;
        readonly Color accent = new Color(.12f, .72f, 1f), dark = new Color(.015f, .055f, .09f, .82f), light = new Color(.12f, .5f, .72f, .3f);

        RectTransform healthFill, armorFill; Text healthTxt, armorTxt, ammoTxt, nameTxt, msgTxt;
        Image vignette; Image[] slotImgs; Text[] slotTxt;
        RectTransform radarRoot; RectTransform radarPlayer; RectTransform radarNorth; RectTransform[] radarEnemyDots = new RectTransform[24];
        Text compassTxt; RectTransform miniMapRoot; RectTransform miniMapWorld; RectTransform miniMapPlayer; RectTransform[] miniMapLandmarks = new RectTransform[7]; RectTransform[] miniMapEnemyDots = new RectTransform[12];
        GameObject islandMapPanel; RectTransform islandMapFrame; RectTransform islandMapPlayer;
        RectTransform[] islandMapEnemyDots = new RectTransform[24];
        const float RadarRange = 180f;
        const float CurrentMapHalfExtent = 2000f;
        const float CurrentMapPixels = 620f;
        Image sprintImg, crouchImg, proneImg, aimImg, fpsImgAuto, fpsImg30, fpsImg60; Image[] qImgs, outfitImgs; Button upgradeButton; Text upgradeLabel;
        RectTransform[] cross = new RectTransform[4]; GameObject crossRoot, hitMarker, pausePanel, deadPanel;
        Image[] hitBars; float hitT, dmgT, lastHp = 100f; Color hitCol;
        readonly Vector3 spawn = new Vector3(0, .05f, -10f);
        static readonly Vector2 TopRightAnchor = new Vector2(1f, 1f);

        public void Init(PlayerController p, CameraRig r, WeaponSystem w, Health h)
        {
            pc = p; rig = r; ws = w; hp = h;
            miniDrones = pc.GetComponent<MiniDroneSystem>();
            if (miniDrones == null) miniDrones = pc.gameObject.AddComponent<MiniDroneSystem>();
            font = Resources.Load<Font>("Fonts/ArabicFont");
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans Arabic", "Noto Naskh Arabic", "Droid Arabic Naskh", "Arial", "Roboto" }, 40);
            circle = MakeCircle(); ring = MakeRing(); icePanel = MakeIcePanel();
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

            BuildControls(); BuildHud(); BuildIslandMap(); BuildPause(); BuildDead();
            ws.Changed += RefreshWeapon; ws.HitMarker += OnHit; hp.Changed += OnHealth; hp.Died += OnDied;
            ApplySettings(); RefreshWeapon(); OnHealth(hp);
        }

        // ---------- أدوات بناء ----------
        // Load the supplied HUD artwork when it has been imported under Resources.
        // The procedural fallback keeps the existing HUD fully usable without the pack.
        Sprite LoadPackSprite(string resourceName, Vector4 border = default)
        {
            Sprite sprite = Resources.Load<Sprite>("WARZONE_HUD/" + resourceName);
            if (sprite != null) return sprite;

            Texture2D texture = Resources.Load<Texture2D>("WARZONE_HUD/" + resourceName);
            if (texture == null) return null;

            return Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, .5f), 100f, 0,
                SpriteMeshType.FullRect, border);
        }

        Sprite MakeCircle()
        {
            Sprite supplied = LoadPackSprite("HUD_CircleButton");
            if (supplied != null) return supplied;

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

        Sprite MakeIcePanel()
        {
            Sprite supplied = LoadPackSprite("HUD_GlassPanel", new Vector4(24, 24, 24, 24));
            if (supplied != null) return supplied;

            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x - 63.5f) - 43f, 0f);
                float dy = Mathf.Max(Mathf.Abs(y - 63.5f) - 43f, 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                Color c;
                if (d > 47f) c = new Color(0, 0, 0, 0);
                else if (d > 42f) c = new Color(.12f, .72f, 1f, 1f);
                else c = Color.Lerp(new Color(.025f, .08f, .13f), new Color(.12f, .27f, .38f), y / 127f * .55f);
                t.SetPixel(x, y, c);
            }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
        }

        void StyleIce(Image img)
        {
            if (img == null) return;
            var outline = img.gameObject.GetComponent<Outline>();
            if (outline == null) outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.12f, .72f, 1f, .75f);
            outline.effectDistance = new Vector2(2f, -2f);
            var shadow = img.gameObject.GetComponent<Shadow>();
            if (shadow == null) shadow = img.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, .025f, .06f, .85f);
            shadow.effectDistance = new Vector2(3f, -4f);
        }

        Sprite MakeRing()
        {
            Sprite supplied = LoadPackSprite("HUD_JoystickRing");
            if (supplied != null) return supplied;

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

        // طبقات متراكبة تمنح الأزرار عمقاً وحوافاً مضيئة من دون مجسمات
        // ثلاثية الأبعاد ثقيلة أو خامات إضافية تضر بأداء الهاتف.
        void BuildButtonDepth(RectTransform rt, float width, float height, bool circular)
        {
            var shadowRt = Rt("DepthShadow", rt, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, -7f), new Vector2(width + 8f, height + 8f));
            Img(shadowRt, new Color(.002f, .012f, .025f, .92f), circular ? circle : icePanel);
            var rimRt = Rt("MetalRim", rt, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, -2f), new Vector2(width + 3f, height + 3f));
            Img(rimRt, new Color(.10f, .48f, .68f, .96f), circular ? circle : icePanel);
            var faceRt = Rt("Face", rt, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, 1f), new Vector2(width - 5f, height - 5f));
            Img(faceRt, new Color(.025f, .095f, .15f, .98f), circular ? circle : icePanel);
            var shineRt = Rt("TopHighlight", rt, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
                new Vector2(0, -Mathf.Max(5f, height * .18f)), new Vector2(width * .48f, Mathf.Max(2f, height * .045f)));
            Img(shineRt, new Color(.55f, .9f, 1f, .48f), circular ? circle : null);
        }

        void StyleButtonRole(RectTransform rt, string label)
        {
            Color role = new Color(.08f, .24f, .34f, 1f);
            switch (label)
            {
                case "نار": role = new Color(.08f, .32f, .62f, 1f); break;
                case "قفز": role = new Color(.58f, .34f, .08f, 1f); break;
                case "مسيّرة": role = new Color(.02f, .42f, .48f, 1f); break;
                case "تصويب": role = new Color(.08f, .42f, .28f, 1f); break;
                case "تلقيم": role = new Color(.28f, .32f, .38f, 1f); break;
                case "جري": role = new Color(.72f, .48f, .08f, 1f); break;
                case "انحناء": role = new Color(.46f, .36f, .10f, 1f); break;
                case "انبطاح": role = new Color(.42f, .22f, .12f, 1f); break;
                case "إعدادات": role = new Color(.25f, .29f, .38f, 1f); break;
                case "الخريطة": role = new Color(.08f, .34f, .48f, 1f); break;
                case "المنظور": role = new Color(.30f, .20f, .48f, 1f); break;
            }

            var face = rt.Find("Face");
            if (face != null)
            {
                var faceImage = face.GetComponent<Image>();
                if (faceImage != null) faceImage.color = role;
            }

            var rim = rt.Find("MetalRim");
            if (rim != null)
            {
                var rimImage = rim.GetComponent<Image>();
                if (rimImage != null) rimImage.color = Color.Lerp(role, Color.white, .32f);
            }
        }

        string ButtonIcon(string label)
        {
            switch (label)
            {
                case "نار": return "✦";
                case "تصويب": return "⊕";
                case "قفز": return "↟";
                case "مسيّرة": return "⌘";
                case "جري": return "➤";
                case "انحناء": return "▼";
                case "انبطاح": return "▬";
                case "تلقيم": return "↻";
                case "إعدادات": return "⚙";
                case "المنظور": return "◉";
                default: return "◆";
            }
        }

        TouchButton CBtn(Transform parent, string label, Vector2 anchor, Vector2 pos, float size, int fs, out Image img)
        {
            var rt = Rt(label, parent, anchor, anchor, pos, new Vector2(size, size));
            BuildButtonDepth(rt, size, size, true);
            StyleButtonRole(rt, label);
            img = Img(rt, dark, circle, true); StyleIce(img);
            var outerRim = Img(Stretch("OuterRim", rt), new Color(.25f, .82f, 1f, .95f), ring);
            if (label == "جري") outerRim.color = new Color(1f, .68f, .12f, .98f);
            var tb = rt.gameObject.AddComponent<TouchButton>();
            Txt(Rt("Icon", rt, new Vector2(.5f, .62f), new Vector2(.5f, .62f), new Vector2(0, 7f), new Vector2(size * .72f, size * .58f)), ButtonIcon(label), Mathf.Max(24, fs * 2), Color.white);
            Txt(Rt("EmbossedLabel", rt, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0, size * .13f), new Vector2(size * .9f, size * .27f)), label, fs, Color.white);
            flightHide.Add(rt.gameObject);
            return tb;
        }

        Button PBtn(Transform parent, string label, Vector2 pos, Vector2 size, Action act, out Image img)
        {
            var rt = Rt(label, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, size);
            BuildButtonDepth(rt, size.x, size.y, false);
            img = Img(rt, Color.white, icePanel, true); img.type = Image.Type.Sliced; StyleIce(img);
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(() => act());
            rt.gameObject.AddComponent<DepthButtonFeedback>();
            Txt(Stretch("EmbossedLabel", rt), label, 34, Color.white);
            return b;
        }

        Button PBtnAt(Transform parent, string label, Vector2 anchor, Vector2 pos,
            Vector2 size, Action act, out Image img)
        {
            var rt = Rt(label, parent, anchor, anchor, pos, size);
            BuildButtonDepth(rt, size.x, size.y, false);
            img = Img(rt, Color.white, icePanel, true);
            img.type = Image.Type.Sliced; StyleIce(img);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => act());
            rt.gameObject.AddComponent<DepthButtonFeedback>();
            Txt(Stretch("EmbossedLabel", rt), label, 30, Color.white);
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
            ApplySafeArea();

            // عصا الحركة
            var zone = Rt("JoyZone", safe, Vector2.zero, new Vector2(.45f, .7f), Vector2.zero, Vector2.zero);
            Img(zone, Color.clear, null, true);
            var c = new Vector2(.5f, .5f);
            var b = Rt("Base", zone, c, c, new Vector2(-150, -120), new Vector2(260, 260)); Img(b, new Color(1, 1, 1, .12f), circle);
            var h = Rt("Handle", b, c, c, Vector2.zero, new Vector2(110, 110)); Img(h, new Color(1, 1, 1, .4f), circle);
            var joy = zone.gameObject.AddComponent<TouchJoystick>(); joy.zone = zone; joy.baseRt = b; joy.handle = h;
            pc.joystick = joy;

            Vector2 BR = new Vector2(1, 0), BL = new Vector2(0, 0), TC = new Vector2(.5f, 1), TL = new Vector2(0, 1);
            Image tmp;
            // يمين: النار كبير في الزاوية، وحوله الأزرار الثانوية بتناسق (قوس)
            var fire = CBtn(safe, "نار", BR, new Vector2(-200, 200), 200, 42, out tmp);
            Sprite largeFireSprite = LoadPackSprite("HUD_LargeCircle");
            if (largeFireSprite != null) tmp.sprite = largeFireSprite;
            tmp.color = new Color(.12f, .72f, 1f, .9f);
            fire.onDown = () => ws.PressFire(true); fire.onUp = () => ws.PressFire(false); fire.onDrag = d => rig.AddLook(d);
            CBtn(safe, "قفز", BR, new Vector2(-95, 440), 110, 28, out tmp).onDown = () => pc.Jump();
            var miniDroneButton = CBtn(safe, "مسيّرة", BR, new Vector2(-95, 315), 112, 25, out tmp);
            miniDroneLabel = miniDroneButton.transform.Find("EmbossedLabel")?.GetComponent<Text>();
            miniDroneButton.onDown = () => miniDrones.TryLaunch();
            CBtn(safe, "تصويب", BR, new Vector2(-300, 400), 110, 26, out aimImg).onDown = () => ws.ToggleAim();
            CBtn(safe, "تلقيم", BR, new Vector2(-440, 190), 110, 26, out tmp).onDown = () => ws.Reload();
            // يسار: فوق العصا بمحاذاة واحدة
            CBtn(safe, "جري", BL, new Vector2(95, 470), 100, 26, out sprintImg).onDown = () => pc.ToggleSprint();
            CBtn(safe, "انحناء", BR, new Vector2(-85, 72), 96, 23, out crouchImg).onDown = () => pc.ToggleCrouch();
            CBtn(safe, "انبطاح", BR, new Vector2(-205, 72), 96, 23, out proneImg).onDown = () => pc.ToggleProne();
            // أعلى اليمين
            CBtn(safe, "إعدادات", TopRightAnchor, new Vector2(-270, -70), 82, 19, out tmp).onDown = () => SetPause(true);
            CBtn(safe, "المنظور", TopRightAnchor, new Vector2(-365, -70), 82, 19, out tmp).onDown = () => rig.ToggleView();

            // خانات الأسلحة: عمود رأسي على الحافة اليمنى، بعيداً عن مركز الرؤية.
            slotImgs = new Image[ws.slots.Length]; slotTxt = new Text[ws.slots.Length];
            for (int i = 0; i < ws.slots.Length; i++)
            {
                int k = i;
                var rt = Rt("Slot" + i, safe, TopRightAnchor, TopRightAnchor,
                    new Vector2(-78, -320 - i * 58), new Vector2(142, 48));
                BuildButtonDepth(rt, 142, 48, false);
                slotImgs[i] = Img(rt, Color.white, icePanel, true);
                slotImgs[i].type = Image.Type.Sliced; StyleIce(slotImgs[i]);
                flightHide.Add(rt.gameObject);
                rt.gameObject.AddComponent<TouchButton>().onDown = () => ws.Select(k);
                slotTxt[i] = Txt(Stretch("T", rt), ws.slots[i].s.nameAr, 15, Color.white);
            }

            // الترقية في أعلى اليسار أسفل معلومات الصحة، وليس وسط الشاشة.
            Image upgradeImage;
            upgradeButton = PBtnAt(safe, "ترقية السلاح", TL, new Vector2(270, -190),
                new Vector2(238, 54), UpgradeSelected, out upgradeImage);
            upgradeLabel = Txt(Rt("UpgradeLevel", safe, TL, TL,
                new Vector2(270, -226), new Vector2(260, 26)), "", 19, accent);
            flightHide.Add(upgradeButton.gameObject);
            flightHide.Add(upgradeLabel.gameObject);
        }

        // Re-apply safe-area anchors when resolution, orientation, or system insets change.
        void ApplySafeArea()
        {
            if (safe == null || Screen.width <= 0 || Screen.height <= 0) return;
            Rect area = Screen.safeArea;
            Vector2Int size = new Vector2Int(Screen.width, Screen.height);
            if (area == appliedSafeArea && size == appliedScreenSize) return;

            appliedSafeArea = area;
            appliedScreenSize = size;
            safe.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safe.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safe.offsetMin = safe.offsetMax = Vector2.zero;
        }

        // ---------- HUD ----------
        void BuildHud()
        {
            Vector2 TL = new Vector2(0, 1), BC = new Vector2(.5f, 0), C = new Vector2(.5f, .5f);
            healthFill = Bar("Health", TL, new Vector2(240, -50), new Color(.85f, .15f, .15f, .9f), out healthTxt);
            armorFill = Bar("Armor", TL, new Vector2(240, -88), new Color(.2f, .55f, .95f, .9f), out armorTxt);

            statsTxt = Txt(Rt("Stats", safe, TL, TL, new Vector2(240, -126), new Vector2(380, 34)), "", 22, new Color(1, 1, 1, .9f));
            BuildRadar(TL);
            compassTxt = Txt(Rt("Compass", safe, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, -28), new Vector2(640, 48)), "NW   330     N     15     NE     60     E", 24, Color.white);
            BuildMiniMap();
            Image mapButtonImage;
            var mapButton = PBtnAt(safe, "الخريطة", TopRightAnchor, new Vector2(-92, -245),
                new Vector2(142, 48), () => SetIslandMap(true), out mapButtonImage);
            mapButtonImage.color = new Color(.08f, .3f, .43f, .96f);
            flightHide.Add(mapButton.gameObject);
            var weaponPanel = Rt("WeaponGlassPanel", safe, BC, BC, new Vector2(0, 74), new Vector2(560, 112));
            BuildButtonDepth(weaponPanel, 560, 112, false);
            Sprite weaponPanelSprite = LoadPackSprite("HUD_WeaponPanel", new Vector4(24, 24, 24, 24));
            Image weaponPanelImage = Img(Stretch("WeaponPanelTint", weaponPanel), new Color(.015f, .055f, .09f, .76f), weaponPanelSprite != null ? weaponPanelSprite : icePanel);
            if (weaponPanelSprite != null) weaponPanelImage.type = Image.Type.Sliced;
            ammoTxt = Txt(Rt("Ammo", safe, BC, BC, new Vector2(0, 82), new Vector2(400, 76)), "", 62, Color.white);
            nameTxt = Txt(Rt("WName", safe, BC, BC, new Vector2(0, 145), new Vector2(400, 38)), "", 27, new Color(1, 1, 1, .88f));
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

        // ---------- خريطة تكتيكية مصغرة ----------
        void BuildRadar(Vector2 topLeft)
        {
            // خريطة دائرية على الحافة العلوية اليسرى؛ لا تغطي التصويب أو أزرار اللعب.
            radarRoot = Rt("TacticalMap", safe, topLeft, topLeft,
                new Vector2(105, -365), new Vector2(176, 176));
            var rim = Img(radarRoot, new Color(.05f, .48f, .72f, .95f), ring, false);
            rim.raycastTarget = false;

            var disc = Rt("MapDisc", radarRoot, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), Vector2.zero, new Vector2(160, 160));
            var mapImage = Img(disc, new Color(.025f, .075f, .105f, .94f), circle, false);
            var mask = disc.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            var gridH = Rt("MapGridH", disc, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(150, 1));
            Img(gridH, new Color(.2f, .55f, .68f, .28f), null, false);
            var gridV = Rt("MapGridV", disc, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(1, 150));
            Img(gridV, new Color(.2f, .55f, .68f, .28f), null, false);

            radarPlayer = Rt("MapPlayer", disc, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(12, 12));
            radarPlayer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Img(radarPlayer, new Color(.25f, 1f, .78f, 1f), null, false);

            for (int i = 0; i < radarEnemyDots.Length; i++)
            {
                var dot = Rt("EnemyDot" + i, disc, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), Vector2.zero, new Vector2(7, 7));
                Img(dot, new Color(1f, .2f, .16f, .95f), circle, false);
                radarEnemyDots[i] = dot;
                dot.gameObject.SetActive(false);
            }

            var north = Txt(Rt("MapNorth", radarRoot, new Vector2(.5f, 1f),
                new Vector2(.5f, 1f), new Vector2(0, -3), new Vector2(32, 22)),
                "N", 14, new Color(.55f, .9f, 1f, .95f));
            north.raycastTarget = false;
            radarNorth = north.rectTransform;
            radarRoot.SetAsLastSibling();
        }


        bool HasWorldLandmark(int index)
        {
            if (!KitModels.Available("Buildings", "house_type01")) return false;
            switch (index)
            {
                case 0:
                case 1: return GlbLoader.Available("Bld_Factory");
                case 2: return GlbLoader.Available("Building_HK");
                case 3: return GlbLoader.Available("Prop_Track");
                case 4:
                case 5: return GlbLoader.Available("Bld_Garage");
                case 6: return GlbLoader.Available("Bld_Street");
                default: return false;
            }
        }

        void BuildMiniMap()
        {
            miniMapRoot = Rt("MiniMap", safe, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-122f, -125f), new Vector2(220f, 174f));
            Img(miniMapRoot, new Color(.025f, .075f, .09f, .96f), icePanel);
            var inset = Rt("MapInset", miniMapRoot, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-12f, -12f));
            Img(inset, new Color(.12f, .19f, .14f, .98f), null);
            inset.gameObject.AddComponent<RectMask2D>();

            // World-space island map layer: it moves and rotates beneath the fixed player marker.
            miniMapWorld = Rt("MiniMapWorld", inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(1600f, 1600f));
            float roadScale = 68f / 225f;
            float citySpan=450f*roadScale;
            foreach (float road in GameBootstrap.RoadCoords)
            {
                float p = road * roadScale;
                var vertical = Rt("MiniRoadZ", miniMapWorld, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                    new Vector2(p, 0), new Vector2(12f * roadScale, citySpan));
                Img(vertical, new Color(.48f, .48f, .39f, .68f)).raycastTarget=false;
                var horizontal = Rt("MiniRoadX", miniMapWorld, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                    new Vector2(0, p), new Vector2(citySpan, 12f * roadScale));
                Img(horizontal, new Color(.48f, .48f, .39f, .68f)).raycastTarget=false;
            }
            Vector2[] districtCenters={new Vector2(-1250,900),new Vector2(1450,-1050),
                new Vector2(-1450,-1150),new Vector2(1050,1050),new Vector2(-950,-250)};
            for(int i=0;i<districtCenters.Length;i++)
            {
                Vector2 mid=new Vector2(districtCenters[i].x,0f);
                AddMiniMapRoad(miniMapWorld,Vector2.zero,mid,5f,roadScale);
                AddMiniMapRoad(miniMapWorld,mid,districtCenters[i],5f,roadScale);
            }
            Vector2[] ring={new Vector2(-1500,-1500),new Vector2(0,-1750),new Vector2(1500,-1500),
                new Vector2(1750,0),new Vector2(1500,1500),new Vector2(0,1750),
                new Vector2(-1500,1500),new Vector2(-1750,0)};
            for(int i=0;i<ring.Length;i++)
                AddMiniMapRoad(miniMapWorld,ring[i],ring[(i+1)%ring.Length],4f,roadScale);

            Vector2[] districtMarkers={Vector2.zero,new Vector2(-1250,900),new Vector2(1450,-1050),
                new Vector2(-1450,-1150),new Vector2(1050,1050),new Vector2(-950,-250)};
            for(int i=0;i<districtMarkers.Length;i++)
            {
                var marker=Rt("MiniMapDistrict"+i,miniMapWorld,new Vector2(.5f,.5f),new Vector2(.5f,.5f),
                    districtMarkers[i]*roadScale,new Vector2(12,12));
                Img(marker,new Color(.98f,.78f,.32f,.95f),circle,false);
            }
            // Fixed POI markers share the same world coordinates as the large test-field map.
            Vector3[] landmarkWorld =
            {
                new Vector3(90f, 0f, 112f), new Vector3(-90f, 0f, -112f),
                new Vector3(120f, 0f, -120f), new Vector3(-120f, 0f, 120f),
                new Vector3(188f, 0f, 0f), new Vector3(-188f, 0f, 0f),
                new Vector3(0f, 0f, -190f)
            };
            for (int i = 0; i < landmarkWorld.Length; i++)
            {
                var mark = Rt("MiniMapPOI" + i, miniMapWorld, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f),
                    new Vector2(landmarkWorld[i].x * (68f / 225f), landmarkWorld[i].z * (68f / 225f)),
                    new Vector2(9f, 9f));
                Img(mark, new Color(.95f, .72f, .28f, .95f), circle);
                mark.gameObject.SetActive(HasWorldLandmark(i));
                miniMapLandmarks[i] = mark;
            }
            miniMapPlayer = Rt("MiniMapPlayer", inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(16, 16));
            Img(miniMapPlayer, new Color(1f, .82f, .08f, 1f), null);
            for (int i = 0; i < miniMapEnemyDots.Length; i++)
            {
                var dot = Rt("MiniEnemy" + i, inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(7, 7));
                Img(dot, new Color(1f, .22f, .16f, 1f), circle);
                miniMapEnemyDots[i] = dot; dot.gameObject.SetActive(false);
            }
            Txt(Rt("MiniMapLabel", miniMapRoot, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0, -8), new Vector2(190, 24)), "الخريطة المصغرة", 15, Color.white);
        }

        void AddMiniMapRoad(RectTransform parent,Vector2 a,Vector2 b,float width,float scale)
        {
            Vector2 delta=b-a;
            float length=delta.magnitude;
            if(length<1f) return;
            Vector2 mid=(a+b)*.5f;
            float angle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
            var road=Rt("MiniIslandRoad",parent,new Vector2(.5f,.5f),new Vector2(.5f,.5f),
                mid*scale,new Vector2(width,length*scale));
            road.localRotation=Quaternion.Euler(0f,0f,angle-90f);
            Img(road,new Color(.48f,.48f,.39f,.68f)).raycastTarget=false;
        }

        void UpdateMiniMap()
        {
            if (miniMapRoot == null || pc == null || flight) return;
            Vector3 origin = pc.transform.position;
            float heading = pc.transform.eulerAngles.y;
            float scale = 68f / 225f;
            Vector3 rotatedOrigin = Quaternion.Euler(0f, 0f, heading) *
                new Vector3(origin.x * scale, origin.z * scale, 0f);
            miniMapWorld.anchoredPosition = new Vector2(-rotatedOrigin.x, -rotatedOrigin.y);
            miniMapWorld.localRotation = Quaternion.Euler(0f, 0f, heading);
            miniMapPlayer.localRotation = Quaternion.Euler(0, 0, -heading);
            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < miniMapEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead || !enemy.IsRevealedToPlayer) continue;
                Vector3 rel = Quaternion.Euler(0, -heading, 0) * (enemy.transform.position - origin);
                if (rel.sqrMagnitude > 225f * 225f) continue;
                miniMapEnemyDots[shown].anchoredPosition = new Vector2(rel.x, rel.z) * (68f / 225f);
                miniMapEnemyDots[shown].gameObject.SetActive(true); shown++;
            }
            for (int i = shown; i < miniMapEnemyDots.Length; i++) miniMapEnemyDots[i].gameObject.SetActive(false);
        }

        // ---------- خريطة الجزيرة التكتيكية ----------
        // خريطة تخطيطية بمقياس الجزيرة 4×4 كم، مع تكبير/تحريك باللمس.
        void BuildIslandMap()
        {
            islandMapPanel = Stretch("IslandMapOverlay", cv).gameObject;
            Img(islandMapPanel.GetComponent<RectTransform>(), new Color(.005f, .018f, .03f, .94f), null, true);
            var panel = Rt("MapWindow", islandMapPanel.transform, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), Vector2.zero, new Vector2(790, 860));
            Img(panel, new Color(.025f, .075f, .105f, .99f), icePanel, false);
            Txt(Rt("MapTitle", panel, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
                new Vector2(0, -52), new Vector2(560, 58)), "خريطة الجزيرة 4×4 كم", 38, accent);
            Image closeImage;
            PBtnAt(panel, "إغلاق", new Vector2(1f, 1f), new Vector2(-88, -52),
                new Vector2(132, 48), () => SetIslandMap(false), out closeImage);

            islandMapFrame = Rt("IslandMapSurface", panel, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), new Vector2(0, -5), new Vector2(CurrentMapPixels, CurrentMapPixels));
            Img(islandMapFrame, new Color(.035f,.16f,.24f,1f), null, true);
            islandMapFrame.gameObject.AddComponent<MapPanZoom>();

            var islandShore=Rt("IslandShoreline",islandMapFrame,new Vector2(.5f,.5f),
                new Vector2(.5f,.5f),Vector2.zero,new Vector2(CurrentMapPixels*.99f,CurrentMapPixels*.99f));
            Img(islandShore,new Color(.72f,.63f,.43f,.95f),ring,false);
            var islandLand=Rt("IslandLandShape",islandMapFrame,new Vector2(.5f,.5f),
                new Vector2(.5f,.5f),Vector2.zero,new Vector2(CurrentMapPixels*.95f,CurrentMapPixels*.95f));
            Img(islandLand,new Color(.27f,.37f,.25f,1f),circle,false);

            for (int i = 1; i < 4; i++)
            {
                float p = -CurrentMapPixels * .5f + CurrentMapPixels * i / 4f;
                var h = Rt("GridH" + i, islandMapFrame, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), new Vector2(0, p), new Vector2(CurrentMapPixels*.92f, 1));
                Img(h, new Color(.65f, .8f, .68f, .16f));
                var v = Rt("GridV" + i, islandMapFrame, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), new Vector2(p, 0), new Vector2(1, CurrentMapPixels*.92f));
                Img(v, new Color(.65f, .8f, .68f, .16f));
            }

            float mapScale = CurrentMapPixels * .5f / CurrentMapHalfExtent;
            float roadWidth = 12f * mapScale;
            float citySpan = 450f * mapScale;
            foreach (float road in GameBootstrap.RoadCoords)
            {
                float p = road * mapScale;
                var vertical = Rt("CityRoadZ", islandMapFrame, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), new Vector2(p, 0), new Vector2(roadWidth, citySpan));
                Img(vertical, new Color(.18f, .2f, .19f, 1f)).raycastTarget = false;
                var horizontal = Rt("CityRoadX", islandMapFrame, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f), new Vector2(0, p), new Vector2(citySpan, roadWidth));
                Img(horizontal, new Color(.18f, .2f, .19f, 1f)).raycastTarget = false;
            }

            Vector2[] districts =
            {
                new Vector2(-1250f,900f), new Vector2(1450f,-1050f),
                new Vector2(-1450f,-1150f), new Vector2(1050f,1050f),
                new Vector2(-950f,-250f)
            };
            for(int i=0;i<districts.Length;i++)
            {
                Vector2 mid=new Vector2(districts[i].x,0f);
                AddMapRoad(Vector2.zero,mid,roadWidth*1.35f);
                AddMapRoad(mid,districts[i],roadWidth*1.35f);
            }
            Vector2[] islandRing =
            {
                new Vector2(-1500,-1500),new Vector2(0,-1750),
                new Vector2(1500,-1500),new Vector2(1750,0),
                new Vector2(1500,1500),new Vector2(0,1750),
                new Vector2(-1500,1500),new Vector2(-1750,0)
            };
            for(int i=0;i<islandRing.Length;i++)
                AddMapRoad(islandRing[i],islandRing[(i+1)%islandRing.Length],roadWidth);

            AddMapDistrict("المدينة",0f,0f);
            AddMapDistrict("المطار",-1250f,900f);
            AddMapDistrict("الميناء",1450f,-1050f);
            AddMapDistrict("القاعدة العسكرية",-1450f,-1150f);
            AddMapDistrict("القرية الشرقية",1050f,1050f);
            AddMapDistrict("القرية الغربية",-950f,-250f);

            if (HasWorldLandmark(0)) AddMapDistrict("المصنع", 90f, 112f);
            if (HasWorldLandmark(1)) AddMapDistrict("المصنع", -90f, -112f);
            if (HasWorldLandmark(2)) AddMapDistrict("مبنى HK", 120f, -120f);
            if (HasWorldLandmark(3)) AddMapDistrict("مضمار", -120f, 120f);
            if (HasWorldLandmark(4)) AddMapDistrict("الكراج", 188f, 0f);
            if (HasWorldLandmark(5)) AddMapDistrict("الكراج", -188f, 0f);
            if (HasWorldLandmark(6)) AddMapDistrict("الشارع المهجور", 0f, -190f);

            islandMapPlayer = CreateMapDot("MapPlayerMarker", new Color(.2f, 1f, .72f, 1f), 18f);
            for (int i = 0; i < islandMapEnemyDots.Length; i++)
                islandMapEnemyDots[i] = CreateMapDot("MapEnemy" + i, new Color(1f, .22f, .16f, 1f), 11f);

            Txt(Rt("MapLegend", panel, new Vector2(.5f, 0f), new Vector2(.5f, 0f),
                new Vector2(0, 48), new Vector2(680, 38)),
                "خريطة تخطيطية للجزيرة | موقعك والأعداء المكشوفون والطرق", 19, Color.white);
            islandMapPanel.SetActive(false);
        }

        void AddMapRoad(Vector2 a,Vector2 b,float width)
        {
            Vector2 delta=b-a;
            float length=delta.magnitude;
            if(length<1f) return;
            Vector2 mid=(a+b)*.5f;
            float angle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
            var rt=Rt("IslandRoad",islandMapFrame,new Vector2(.5f,.5f),
                new Vector2(.5f,.5f),WorldToMap(mid.x,mid.y),new Vector2(width,length*mapScaleForRoad()));
            rt.localRotation=Quaternion.Euler(0f,0f,angle-90f);
            Img(rt,new Color(.18f,.2f,.19f,1f)).raycastTarget=false;
        }

        float mapScaleForRoad()
        {
            return CurrentMapPixels*.5f/CurrentMapHalfExtent;
        }

        void AddMapDistrict(string label, float worldX, float worldZ)
        {
            Vector2 p = WorldToMap(worldX, worldZ);
            var rt = Rt("District_" + label, islandMapFrame, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), p, new Vector2(130, 28));
            Txt(rt, label, 16, new Color(1f, .86f, .55f, .95f));
        }

        RectTransform CreateMapDot(string label, Color color, float size)
        {
            var rt = Rt(label, islandMapFrame, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), Vector2.zero, new Vector2(size, size));
            Img(rt, color, circle, false);
            return rt;
        }

        Vector2 WorldToMap(float x, float z)
        {
            float scale = CurrentMapPixels * .5f / CurrentMapHalfExtent;
            return new Vector2(x * scale, z * scale);
        }

        void SetIslandMap(bool open)
        {
            if (islandMapPanel == null) return;
            islandMapPanel.SetActive(open);
            if (open) UpdateIslandMap();
        }

        void UpdateIslandMap()
        {
            if (islandMapFrame == null || pc == null) return;
            Vector3 player = pc.transform.position;
            islandMapPlayer.anchoredPosition = WorldToMap(player.x, player.z);
            islandMapPlayer.localRotation = Quaternion.Euler(0f, 0f, -pc.transform.eulerAngles.y);

            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < islandMapEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead || !enemy.IsRevealedToPlayer) continue;
                Vector3 pos = enemy.transform.position;
                if ((pos - player).sqrMagnitude > RadarRange * RadarRange) continue;
                islandMapEnemyDots[shown].anchoredPosition = WorldToMap(pos.x, pos.z);
                islandMapEnemyDots[shown].gameObject.SetActive(true);
                shown++;
            }
            for (int i = shown; i < islandMapEnemyDots.Length; i++)
                islandMapEnemyDots[i].gameObject.SetActive(false);
        }

        void UpdateRadar()
        {
            if (radarRoot == null || pc == null) return;
            Vector3 origin = pc.transform.position;
            float heading = pc.transform.eulerAngles.y;
            // تبقى حركة اللاعب للأعلى بينما يدور مؤشر الشمال مع اتجاه الخريطة.
            if (radarNorth != null) radarNorth.localRotation = Quaternion.Euler(0f, 0f, heading);
            Quaternion mapRotation = Quaternion.Euler(0f, -heading, 0f);
            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < radarEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead || !enemy.IsRevealedToPlayer) continue;

                Vector3 relative = enemy.transform.position - origin;
                relative = mapRotation * relative;
                Vector2 point = new Vector2(relative.x, relative.z) * (68f / RadarRange);
                if (point.sqrMagnitude > 68f * 68f) continue;

                radarEnemyDots[shown].anchoredPosition = point;
                radarEnemyDots[shown].gameObject.SetActive(true);
                shown++;
            }
            for (int i = shown; i < radarEnemyDots.Length; i++)
                radarEnemyDots[i].gameObject.SetActive(false);
        }

        RectTransform Bar(string n, Vector2 anchor, Vector2 pos, Color col, out Text txt)
        {
            var bg = Rt(n, safe, anchor, anchor, pos, new Vector2(380, 28)); Img(bg, dark);
            var fill = Stretch("Fill", bg);
            Sprite barSprite = LoadPackSprite(n == "Health" ? "HUD_HealthBar" : "HUD_ArmorBar");
            Img(fill, col, barSprite);
            txt = Txt(Stretch("T", bg), "", 22, Color.white);
            return fill;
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
            PBtn(p, "تلقائي", new Vector2(-220, -180), new Vector2(180, 70), () => SetFps(0), out fpsImgAuto);
            PBtn(p, "30", new Vector2(0, -180), new Vector2(180, 70), () => SetFps(30), out fpsImg30);
            PBtn(p, "60", new Vector2(220, -180), new Vector2(180, 70), () => SetFps(60), out fpsImg60);
            Txt(Rt("OutfitTitle", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -255), new Vector2(700, 48)), "اختر الزي", 34, accent);
            string[] outfitNames = { "الجندي الأصلي", "الفرعوني", "المومياء البيضاء", "المومياء الصفراء", "التكتيكي" };
            outfitImgs = new Image[5];
            for (int i = 0; i < 5; i++)
            {
                int outfitId = i;
                PBtn(p, outfitNames[i], new Vector2(-520 + i * 260, -320), new Vector2(245, 68), () => SetOutfitSelection(outfitId), out outfitImgs[i]);
            }
            PBtn(p, "استئناف", new Vector2(-220, -445), new Vector2(380, 80), () => SetPause(false), out tmp);
            PBtn(p, "إعادة اللعبة", new Vector2(220, -445), new Vector2(380, 80), () => { SetPause(false); Respawn(); }, out tmp);
            RefreshOutfitButtons();
            pausePanel.SetActive(false);
        }

        void SetOutfitSelection(int outfitId)
        {
            if (rig == null || rig.body == null) return;
            rig.body.SetOutfit(outfitId);
            RefreshOutfitButtons();
        }

        void RefreshOutfitButtons()
        {
            if (outfitImgs == null) return;
            int selected = rig != null && rig.body != null ? rig.body.CurrentOutfit : PlayerPrefs.GetInt("soldier_outfit", 0);
            for (int i = 0; i < outfitImgs.Length; i++)
                if (outfitImgs[i] != null)
                    outfitImgs[i].color = selected == i ? new Color(accent.r, accent.g, accent.b, .9f) : Color.white;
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
            if (on) { SetQuality(PlayerPrefs.GetInt("q", 3), false); SetFps(PlayerPrefs.GetInt("fps", 0), false); }
        }

        void ApplySettings() { SetQuality(PlayerPrefs.GetInt("q", 3), true); SetFps(PlayerPrefs.GetInt("fps", 0), true); }

        void SetQuality(int i, bool apply = true)
        {
            i = Mathf.Clamp(i, 0, 3);
            PlayerPrefs.SetInt("q", i);
            for (int k = 0; k < 4; k++) if (qImgs != null && qImgs[k] != null) qImgs[k].color = k == i ? accent : new Color(1, 1, 1, .2f);
            if (!apply) return;
            AdaptiveGraphics.SetUserQuality(i);
        }

        void SetFps(int v, bool apply = true)
        {
            PlayerPrefs.SetInt("fps", v);
            if (fpsImgAuto != null) fpsImgAuto.color = v == 0 ? accent : new Color(1, 1, 1, .2f);
            if (fpsImg30 != null) fpsImg30.color = v == 30 ? accent : new Color(1, 1, 1, .2f);
            if (fpsImg60 != null) fpsImg60.color = v == 60 ? accent : new Color(1, 1, 1, .2f);
            if (apply) AdaptiveGraphics.SetTargetFps(v);
        }

        void Respawn()
        {
            deadPanel.SetActive(false); pc.enabled = true; ws.enabled = true;
            hp.Init(100f, 50f); ws.ResetAmmo(); if (miniDrones != null) miniDrones.ResetCharges(); pc.Teleport(spawn); rig.yaw = 0; rig.pitch = 0;
        }

        // ---------- أحداث ----------
        void RefreshWeapon()
        {
            var c = ws.Current; if (c == null) return;
            ammoTxt.text = c.mag + " / " + c.reserve;
            SetT(nameTxt, c.s.nameAr);
            for (int i = 0; i < slotImgs.Length; i++) slotImgs[i].color = i == ws.index ? new Color(accent.r, accent.g, accent.b, .7f) : dark;

            int level = WeaponProgression.GetLevel(c.s.id);
            if (upgradeLabel != null)
                SetT(upgradeLabel, level >= WeaponProgression.MaxLevel ? "المستوى 5 - مكتمل" : "ترقية مجانية | المستوى " + level + "/5");
            if (upgradeButton != null)
            {
                upgradeButton.interactable = level < WeaponProgression.MaxLevel;
                var image = upgradeButton.GetComponent<Image>();
                if (image != null) image.color = level < WeaponProgression.MaxLevel ? Color.white : new Color(.48f, .58f, .66f, .7f);
            }
        }

        void UpgradeSelected()
        {
            if (ws == null || ws.Current == null) return;
            ws.UpgradeCurrent();
            RefreshWeapon();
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
            ApplySafeArea();
            float dt = Time.unscaledDeltaTime;
            if (islandMapPanel != null && islandMapPanel.activeSelf) UpdateIslandMap();
            float g = 12f + ws.ComputeSpread() * 10f;
            cross[0].anchoredPosition = new Vector2(0, g + 9); cross[1].anchoredPosition = new Vector2(0, -g - 9);
            cross[2].anchoredPosition = new Vector2(-g - 9, 0); cross[3].anchoredPosition = new Vector2(g + 9, 0);
            crossRoot.SetActive(!flight && !(ws.Aiming && ws.Current != null && ws.Current.s.scope));
            SetT(statsTxt, "الأعداء " + EnemyAI.AliveCount + "    القتلى " + EnemyAI.Kills + "    الموجة " + EnemyDirector.Wave);
            if (compassTxt != null && pc != null)
            {
                float heading = pc.transform.eulerAngles.y;
                string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
                int d = Mathf.RoundToInt(heading / 45f) % 8;
                compassTxt.text = ArabicText.Fix(dirs[(d + 6) % 8] + "    " + Mathf.RoundToInt(heading) + "°       " + dirs[d] + "       " + dirs[(d + 2) % 8]);
            }
            UpdateMiniMap();
            if (radarRoot != null)
            {
                bool showMap = !flight && (islandMapPanel == null || !islandMapPanel.activeSelf);
                if (radarRoot.gameObject.activeSelf != showMap) radarRoot.gameObject.SetActive(showMap);
                if (showMap) UpdateRadar();
            }

            if (hitT > 0f) { hitT -= dt; if (hitT <= 0f) hitMarker.SetActive(false); }
            if (dmgT > 0f) dmgT = Mathf.MoveTowards(dmgT, 0f, dt * 1.5f);
            vignette.color = new Color(.8f, 0, 0, dmgT * .45f);
            msgTxt.enabled = ws.Reloading;
            if (miniDroneLabel != null && miniDrones != null)
                SetT(miniDroneLabel, "مسيّرة " + miniDrones.Charges + "/" + miniDrones.MaxCharges);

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
            if (Input.GetKeyDown(KeyCode.Escape)) { if (islandMapPanel != null && islandMapPanel.activeSelf) SetIslandMap(false); else SetPause(!pausePanel.activeSelf); }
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
