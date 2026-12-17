using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone
{
    /// الواجهة بالكامل تُبنى من الكود: أزرار لمس، HUD، إعدادات، شاشة الموت — بالعربية
    public partial class GameUI : MonoBehaviour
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
        Text compassTxt; RectTransform miniMapRoot; RectTransform miniMapWorld; RectTransform miniMapPlayer; RectTransform[] miniMapLandmarks = new RectTransform[GameBootstrap.Layout.Length]; RectTransform[] miniMapEnemyDots = new RectTransform[12];
        readonly RectTransform[] vehicleDots = new RectTransform[TrainingCar.VehicleCount];
        GameObject islandMapPanel; RectTransform islandMapFrame; RectTransform islandMapPlayer;
        RectTransform[] islandMapEnemyDots = new RectTransform[24];
        const float RadarRange = 180f;
        const float CurrentMapHalfExtent = 2000f;
        const float CurrentMapPixels = 620f;
        Image sprintImg, crouchImg, proneImg, aimImg, fpsImgAuto, fpsImg30, fpsImg60; Image[] qImgs, outfitImgs; Button upgradeButton; Text upgradeLabel; Image[] reticleButtonImages; RectTransform reticleIconRoot; GameObject reticlePanel; int currentReticle = -1;
        RectTransform[] cross = new RectTransform[4]; ScopeOverlay scopeOverlay; GameObject crossRoot, hitMarker, pausePanel, deadPanel;
        Image[] hitBars; float hitT, dmgT, lastHp = 100f; Color hitCol;
        readonly Vector3 spawn = new Vector3(0, .05f, -10f);
        static readonly Vector2 TopRightAnchor = new Vector2(1f, 1f);

        static readonly int[] OutfitIds = { 0, 2, 3, 4 };
        public static GameUI Instance;
        public void Init(PlayerController p, CameraRig r, WeaponSystem w, Health h)
        {
            Instance = this;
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

            BuildControls(); BuildHud(); BuildIslandMap(); BuildBag(); BuildPause(); BuildDead();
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
            if (f && bag != null) bag.SetActive(false);
            flight = f;
            if (f && moreRoot != null) moreRoot.SetActive(false);
            foreach (var g in flightHide) if (g != null) g.SetActive(!f);
            if (ammoTxt != null) ammoTxt.gameObject.SetActive(!f);
            if (nameTxt != null) nameTxt.gameObject.SetActive(!f);
            if (crossRoot != null && f) crossRoot.SetActive(false);
            if (scopeOverlay != null) scopeOverlay.gameObject.SetActive(!f);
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

        Image IconImg(Transform parent, string icon, Vector2 anchor, Vector2 pos, float size)
        {
            var rt = Rt("Icon_" + icon, parent, anchor, anchor, pos, new Vector2(size, size));
            var tex = Resources.Load<Texture2D>("HUD_ICONS/" + icon);
            if (tex == null) return Img(rt, Color.clear);
            return Img(rt, Color.white, Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f)));
        }

        static string IconName(string label)
        {
            switch (label)
            {
                case "نار": return "fire";
                case "تصويب": return "aim";
                case "قفز": return "jump";
                case "مسيّرة": return "drone";
                case "جري": return "sprint";
                case "انحناء": return "crouch";
                case "انبطاح": return "prone";
                case "تلقيم": return "reload";
                default: return "gear";
            }
        }

        static string GunIcon(string model)
        {
            switch (model)
            {
                case "wz_sniper": return "gun_sniper";
                case "wz_smg": return "gun_smg";
                case "wz_lmg": return "gun_lmg";
                case "wz_shotgun": return "gun_shotgun";
                case "wz_pistol": return "gun_pistol";
                case "wz_launcher": return "gun_launcher";
                default: return "gun_rifle";
            }
        }

        // img = حلقة الحالة: شفافة، وتضيء عند تفعيل الزر.
        TouchButton CBtn(Transform parent, string label, Vector2 anchor, Vector2 pos, float size, int fs, out Image img)
        {
            var mid = new Vector2(.5f, .5f);
            var rt = Rt(label, parent, anchor, anchor, pos, new Vector2(size, size));
            Sprite frame = LoadPackSprite(size >= 140f ? "HUD_LargeCircle" : "HUD_CircleButton");
            Img(rt, Color.white, frame != null ? frame : circle, true);
            if (label == "جري")
                Img(Rt("Gold", rt, mid, mid, Vector2.zero, new Vector2(size, size)), new Color(1f, .72f, .15f, 1f), ring);
            img = Img(Rt("State", rt, mid, mid, Vector2.zero, new Vector2(size * .9f, size * .9f)), Color.clear, ring);
            bool named = label != "نار" && label != "تصويب" && label != "إعدادات";
            IconImg(rt, IconName(label), mid, new Vector2(0, named ? size * .09f : 0f), size * (named ? .5f : .6f));
            Txt(Rt("EmbossedLabel", rt, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0, size * .2f),
                new Vector2(size * .9f, size * .24f)), named ? label : "", fs, Color.white);
            var tb = rt.gameObject.AddComponent<TouchButton>();
            flightHide.Add(rt.gameObject);
            return tb;
        }

        // صف في القائمة اليمنى: اسم + أيقونة.
        Button MenuBtn(string label, string icon, float y, Action act, out Image img)
        {
            var button = PBtnAt(safe, label, new Vector2(1f, 1f), new Vector2(-95, y), new Vector2(170, 56), act, out img);
            var text = button.transform.Find("EmbossedLabel").GetComponent<Text>();
            text.fontSize = 21;
            text.rectTransform.offsetMax = new Vector2(-46, 0);
            IconImg(button.transform, icon, new Vector2(1f, .5f), new Vector2(-28, 0), 38);
            flightHide.Add(button.gameObject);
            return button;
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

        // ---------- واجهة مطابقة لصورة التصميم (إحداثيات بكسل من صورة 1870×841) ----------
        const float K = 1.148f;
        Text waveTxt, lvTxt, timerTxt, toastTxt, priAmmo, pisAmmo, droneCount;
        Image priIcon;
        RectTransform hpBarFill;
        GameObject moreRoot;
        float toastT;

        static Vector2 TLp(float x, float y) => new Vector2(x * K, -y * K);
        static Vector2 TRp(float x, float y) => new Vector2((x - 1870f) * K, -y * K);
        static Vector2 BLp(float x, float y) => new Vector2(x * K, (841f - y) * K);
        static Vector2 BRp(float x, float y) => new Vector2((x - 1870f) * K, (841f - y) * K);
        static Vector2 BCp(float x, float y) => new Vector2((x - 935f) * K, (841f - y) * K);

        readonly System.Collections.Generic.Dictionary<string, Sprite> refSprites = new System.Collections.Generic.Dictionary<string, Sprite>();
        Sprite Ref(string name)
        {
            Sprite sprite;
            if (refSprites.TryGetValue(name, out sprite)) return sprite;
            var tex = Resources.Load<Texture2D>("HUD_REF/" + name);
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f));
            }
            refSprites[name] = sprite;
            return sprite;
        }

        // صورة بحجمها الأصلي في التصميم (w,h بوحدات بكسل الصورة).
        Image Pic(Transform parent, string name, Vector2 anchor, Vector2 pos, float w, float h, bool ray = false)
        {
            var rt = Rt(name, parent, anchor, anchor, pos, new Vector2(w * K, h * K));
            var sprite = Ref(name);
            return Img(rt, sprite != null ? Color.white : dark, sprite, ray);
        }

        TouchButton RBtn(string name, Vector2 anchor, Vector2 pos, float w, float h, out Image state)
        {
            var image = Pic(safe, name, anchor, pos, w, h, true);
            var mid = new Vector2(.5f, .5f);
            state = Img(Rt("State", image.transform, mid, mid, Vector2.zero, new Vector2(w * K, h * K)), Color.clear, ring);
            if (name != "gear" && !name.StartsWith("m_", StringComparison.Ordinal))
            {
                RegisterControl(image, name == "fire" && anchor.x == 0f ? "fireLeft" : name);
                state.rectTransform.anchorMin = Vector2.zero;
                state.rectTransform.anchorMax = Vector2.one;
                state.rectTransform.sizeDelta = Vector2.zero;
            }
            var button = image.gameObject.AddComponent<TouchButton>();
            flightHide.Add(image.gameObject);
            return button;
        }

        Text Label(Transform parent, Vector2 anchor, Vector2 pos, float w, float h, int size, Color color)
        {
            return Txt(Rt("Label", parent, anchor, anchor, pos, new Vector2(w * K, h * K)), "", size, color);
        }

        TouchButton Hit(string name, Vector2 anchor, Vector2 pos, float w, float h, Action act)
        {
            var rt = Rt(name, safe, anchor, anchor, pos, new Vector2(w * K, h * K));
            Img(rt, Color.clear, null, true);
            var button = rt.gameObject.AddComponent<TouchButton>();
            button.onDown = act;
            flightHide.Add(rt.gameObject);
            return button;
        }

        void CycleWeapon()
        {
            for (int step = 1; step <= ws.slots.Length; step++)
            {
                int next = (ws.index + step) % ws.slots.Length;
                if (ws.Available(next) && ws.slots[next].s.model != "wz_pistol") { ws.Select(next); return; }
            }
        }

        void SelectPistol()
        {
            for (int i = 0; i < ws.slots.Length; i++)
                if (ws.slots[i].s.model == "wz_pistol") { ws.Select(i); return; }
        }

        bool leftFireHeld, rightFireHeld;
        void SetFireTouch(bool left, bool down)
        {
            bool held = leftFireHeld || rightFireHeld;
            if (left) leftFireHeld = down; else rightFireHeld = down;
            if (ws != null && held != (leftFireHeld || rightFireHeld))
                ws.PressFire(leftFireHeld || rightFireHeld);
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
            var joyBase = Pic(zone, "joybase", c, new Vector2(-118, -128), 248, 248).rectTransform;
            var knob = Pic(joyBase, "joyknob", c, Vector2.zero, 104, 104).rectTransform;
            var joy = zone.gameObject.AddComponent<TouchJoystick>(); joy.zone = zone; joy.baseRt = joyBase; joy.handle = knob;
            pc.joystick = joy;

            Vector2 BR = new Vector2(1, 0), BL = new Vector2(0, 0);
            Image tmp;
            var fire = RBtn("fire", BR, BRp(1633, 683), 180, 180, out tmp);
            fire.onDown = () => SetFireTouch(false, true);
            fire.onUp = () => SetFireTouch(false, false);
            fire.onDrag = d => rig.AddLook(d);
            var leftFire = RBtn("fire", new Vector2(0, 1), TLp(105, 179), 126, 126, out tmp);
            leftFire.onDown = () => SetFireTouch(true, true);
            leftFire.onUp = () => SetFireTouch(true, false);
            RBtn("aim", BR, BRp(1662, 557), 86, 86, out aimImg).onDown = () => ws.ToggleAim();
            var drone = RBtn("drone", BR, BRp(1568, 473), 154, 154, out tmp);
            drone.onDown = () => { if (!pc.Dropping) miniDrones.TryLaunch(); };
            droneCount = Label(drone.transform, c, new Vector2(52 * K, 46 * K), 40, 26, 24, Color.white);
            RBtn("grenade", BR, BRp(1455, 675), 122, 122, out tmp).onDown = ThrowGrenade;
            RBtn("prone", BR, BRp(1697, 793), 98, 80, out proneImg).onDown = () => pc.ToggleProne();
            RBtn("jump", BR, BRp(1800, 763), 104, 104, out tmp).onDown = () => pc.Jump();
            RBtn("sprint", BL, BLp(356, 444), 122, 122, out sprintImg).onDown = () => pc.ToggleSprint();
            RBtn("crouch", BL, BLp(100, 748), 134, 134, out crouchImg).onDown = () => pc.ToggleCrouch();
            RBtn("gear", TopRightAnchor, TRp(1540, 52), 62, 62, out tmp).onDown = () => SetPause(true);
            BuildReticleButton();

            // القائمة اليمنى
            RBtn("m_bag", TopRightAnchor, TRp(1783, 293), 144, 54, out tmp).onDown = OpenBag;
            RBtn("m_map", TopRightAnchor, TRp(1783, 348), 144, 52, out tmp).onDown = () => SetIslandMap(true);
            RBtn("m_drone", TopRightAnchor, TRp(1783, 403), 144, 54, out tmp).onDown = () => { if (!pc.Dropping) miniDrones.TryLaunch(); };
            RBtn("m_car", TopRightAnchor, TRp(1783, 458), 144, 54, out tmp).onDown = EnterCar;
            RBtn("m_chute", TopRightAnchor, TRp(1783, 512), 144, 52, out tmp).onDown = pc.OpenChute;
            carExit = PBtnAt(safe, "نزول", new Vector2(1, 0), new Vector2(-160, 120), new Vector2(210, 80), ExitCar, out _).gameObject;
            carExit.SetActive(false);
            RBtn("m_more", TopRightAnchor, TRp(1783, 563.5f), 144, 49, out tmp).onDown = () => moreRoot.SetActive(!moreRoot.activeSelf);

            // "المزيد": المنظور وترقية السلاح
            moreRoot = Stretch("MoreRoot", safe).gameObject;
            Image viewImage, upgradeImage;
            PBtnAt(moreRoot.transform, "المنظور", TopRightAnchor, TRp(1625, 300), new Vector2(180, 60), () => rig.ToggleView(), out viewImage);
            upgradeButton = PBtnAt(moreRoot.transform, "ترقية السلاح", TopRightAnchor, TRp(1625, 358), new Vector2(180, 60), UpgradeSelected, out upgradeImage);
            upgradeLabel = Txt(Rt("UpgradeLevel", moreRoot.transform, TopRightAnchor, TopRightAnchor, TRp(1625, 400), new Vector2(200, 24)), "", 15, accent);
            PBtnAt(moreRoot.transform, "تدريب الهبوط", TopRightAnchor, TRp(1625, 460),
                new Vector2(180, 60), () =>
                {
                    moreRoot.SetActive(false);
                    if (Net.NetLobby.InRoom || flight || hp.IsDead || !pc.isActiveAndEnabled ||
                        !pc.GroundedNow || pc.Dropping) { Net.NetLobby.Toast("متاح على الأرض في التدريب الفردي"); return; }
                    pc.StartDrop(pc.transform.position);
                }, out _);
            moreRoot.SetActive(false);

            slotImgs = new Image[0]; slotTxt = new Text[0];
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

        RectTransform RefBar(Vector2 anchor, Vector2 pos, float w, float h, Color color)
        {
            var bg = Rt("RefBar", safe, anchor, anchor, pos, new Vector2(w * K, h * K));
            Img(bg, new Color(0f, 0f, 0f, .45f));
            var fill = Stretch("Fill", bg); Img(fill, color);
            return fill;
        }

        // ---------- HUD ----------
        void BuildHud()
        {
            Vector2 TL = new Vector2(0, 1), TC = new Vector2(.5f, 1), BC = new Vector2(.5f, 0), C = new Vector2(.5f, .5f);
            var gold = new Color(1f, .83f, .2f);

            // أعلى اليسار
            Pic(safe, "portrait", TL, TLp(108, 81), 130, 124);
            Pic(safe, "health", TL, TLp(315.5f, 64.5f), 291, 91);
            healthFill = RefBar(TL, TLp(399, 41.5f), 92, 18, new Color(.9f, .08f, .1f));
            armorFill = RefBar(TL, TLp(386, 79.5f), 118, 18, new Color(.1f, .68f, 1f));
            healthTxt = Label(safe, TL, TLp(281, 41.5f), 130, 26, 22, Color.white);
            armorTxt = Label(safe, TL, TLp(269, 79.5f), 108, 26, 22, Color.white);
            Pic(safe, "level", TL, TLp(505, 58), 82, 78);
            lvTxt = Label(safe, TL, TLp(505, 80), 76, 26, 26, Color.white);
            // لوحات المهمة تُخفى أثناء قيادة المسيّرة حتى لا تتداخل مع أزرارها.
            flightHide.Add(Pic(safe, "mission", TL, TLp(311, 155), 204, 72).gameObject);
            waveTxt = Label(safe, TL, TLp(311, 139), 180, 30, 24, Color.white);
            statsTxt = Label(safe, TL, TLp(311, 172), 180, 30, 24, Color.white);
            flightHide.Add(waveTxt.gameObject);
            flightHide.Add(statsTxt.gameObject);
            flightHide.Add(Pic(safe, "objective", TL, TLp(356.5f, 234.5f), 219, 69).gameObject);
            var objTitle = Label(safe, TL, TLp(372, 220), 140, 28, 24, gold);
            SetT(objTitle, "الهدف :");
            var objText = Label(safe, TL, TLp(369, 247), 180, 26, 19, Color.white);
            SetT(objText, "البقاء على قيد الحياة");
            flightHide.Add(objTitle.gameObject);
            flightHide.Add(objText.gameObject);

            // الرادار
            BuildRadar(TL);
            radarRoot.anchoredPosition = TLp(144.5f, 311.5f);
            radarRoot.localScale = Vector3.one * (193f * K / 176f);
            var radarImage = radarRoot.GetComponent<Image>();
            if (Ref("radar") != null) { radarImage.sprite = Ref("radar"); radarImage.color = Color.white; }
            var disc = (RectTransform)radarRoot.Find("MapDisc");
            disc.sizeDelta = new Vector2(146, 146);

            // البوصلة
            var compass = Rt("CompassBack", safe, TC, TC, new Vector2((930f - 935f) * K, -45f * K), new Vector2(640 * K, 54 * K));
            Img(compass, new Color(.02f, .06f, .11f, .6f));
            compassTxt = Label(safe, TC, new Vector2((930f - 935f) * K, -45f * K), 640, 44, 26, Color.white);

            // الخريطة المصغرة والمؤقت
            BuildMiniMap();
            miniMapRoot.anchoredPosition = TRp(1712.5f, 110);
            miniMapRoot.sizeDelta = new Vector2(253 * K, 184 * K);
            Pic(miniMapRoot, "mapframe", C, Vector2.zero, 255, 186);
            Pic(safe, "timer", TopRightAnchor, TRp(1729.5f, 224.5f), 177, 41);
            timerTxt = Label(safe, TopRightAnchor, TRp(1739, 224.5f), 90, 30, 26, Color.white);

            // شريط السلاح السفلي
            var bar = Stretch("WeaponBar", safe);
            flightHide.Add(bar.gameObject);
            Pic(bar, "s_grenade", BC, BCp(676.5f, 756), 127, 96);
            Pic(bar, "w_grenade", BC, BCp(674, 758), 60, 66);
            Pic(bar, "s_main", BC, BCp(867.5f, 755), 295, 100);
            priIcon = Pic(bar, "w_rifle", BC, BCp(882, 750), 190, 61);
            priIcon.preserveAspect = true;
            Pic(bar, "s_pistol", BC, BCp(1072.5f, 755), 175, 100);
            Pic(bar, "w_pistol", BC, BCp(1068, 750), 61, 38);
            Pic(bar, "s_knife", BC, BCp(1208, 756.5f), 130, 97);
            Pic(bar, "w_knife", BC, BCp(1204, 759), 69, 69);
            priAmmo = Label(bar, BC, BCp(805, 778), 130, 34, 32, Color.white);
            ammoTxt = priAmmo;
            pisAmmo = Label(bar, BC, BCp(1045, 778), 90, 30, 26, Color.white);
            nameTxt = Label(bar, BC, BCp(867, 692), 260, 28, 20, new Color(1, 1, 1, .9f));
            Hit("ReloadHit", BC, BCp(795, 778), 100, 46, () => ws.Reload());
            Hit("NextWeaponHit", BC, BCp(915, 748), 140, 90, CycleWeapon);
            Hit("PistolHit", BC, BCp(1072, 755), 140, 94, SelectPistol);
            Hit("GrenadeHit", BC, BCp(676, 756), 100, 90, ThrowGrenade);
            Hit("KnifeHit", BC, BCp(1208, 756), 100, 90, ws.Melee);
            hpBarFill = RefBar(BC, BCp(942, 821), 640, 11, new Color(.15f, .75f, 1f));
            flightHide.Add(hpBarFill.parent.gameObject);

            msgTxt = Txt(Rt("Msg", safe, C, C, new Vector2(0, -130), new Vector2(500, 60)), "جارٍ إعادة التلقيم...", 36, accent);
            msgTxt.enabled = false;
            toastTxt = Txt(Rt("Toast", safe, C, C, new Vector2(0, 190), new Vector2(500, 60)), "", 34, gold);

            crossRoot = Rt("Cross", cv, C, C, Vector2.zero, Vector2.zero).gameObject;
            for (int i = 0; i < 4; i++)
            {
                cross[i] = Rt("c" + i, crossRoot.transform, C, C, Vector2.zero, i < 2 ? new Vector2(4, 18) : new Vector2(18, 4));
                Img(cross[i], new Color(1, 1, 1, .9f));
            }
            scopeOverlay = ScopeOverlay.Create(cv, ws, rig);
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
            var buildings = GameBootstrap.Layout;
            for (int i = 0; i < buildings.Length && i < miniMapLandmarks.Length; i++)
            {
                var mark = Rt("MiniMapPOI" + i, miniMapWorld, new Vector2(.5f, .5f),
                    new Vector2(.5f, .5f),
                    new Vector2(buildings[i].x * (68f / 225f), buildings[i].z * (68f / 225f)),
                    new Vector2(9f, 9f));
                Img(mark, buildings[i].res == "Bld_Tower" ? new Color(.35f, .8f, 1f, .95f) : new Color(.95f, .72f, .28f, .95f), circle);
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
        RectTransform zoneRing;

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

            foreach (var b in GameBootstrap.Layout)
                AddMapDistrict(b.res == "Bld_Tower" ? "برج" : b.res == "Bld_Office" ? "مكتب" : b.res == "Bld_Brick" ? "عمارة" : "بيت", b.x, b.z);
            AddMapDistrict("مضمار", -120f, 120f);

            zoneRing = Rt("SafeZone", islandMapFrame, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), WorldToMap(0f, -10f), Vector2.zero);
            Img(zoneRing, Color.white, ring, false);
            for (int i = 0; i < vehicleDots.Length; i++)
                vehicleDots[i] = CreateMapDot("Vehicle" + i, i < 2 ? Color.yellow : Color.cyan, 10f);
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
            float radius = WarZone.Net.NetLobby.ZoneRadius;
            if (zoneRing.gameObject.activeSelf != (radius > 0f)) zoneRing.gameObject.SetActive(radius > 0f);
            if (radius > 0f) zoneRing.sizeDelta = Vector2.one * (2f * radius * mapScaleForRoad());
            for (int i = 0; i < vehicleDots.Length; i++)
            {
                var vehicle = TrainingCar.At(i);
                bool visible = vehicle != null && vehicle.isActiveAndEnabled && vehicle != TrainingCar.Instance && Net.NetLobby.SeatFree(i);
                var dot = vehicleDots[i];
                if (dot.gameObject.activeSelf != visible) dot.gameObject.SetActive(visible);
                if (!visible) continue;
                var location = vehicle.transform.position;
                dot.anchoredPosition = WorldToMap(location.x, location.z);
            }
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
            PBtn(p, "تخصيص الأزرار", new Vector2(-590, 280), new Vector2(360, 80), EditControls, out tmp);
            Txt(Rt("Title", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 400), new Vector2(600, 80)), "الإعدادات", 64, accent);
            var optics = Rt("Optics", p, new Vector2(.5f,.5f), new Vector2(.5f,.5f),
                new Vector2(590, 0), new Vector2(640, 900));
            optics.localScale = Vector3.one * .65f;
            MakeSlider(optics, "النقطة الحمراء", 380, .4f, 2f, rig.reflexSensitivity,
                v => { rig.reflexSensitivity = v; PlayerPrefs.SetFloat("adsReflex", v); });
            MakeSlider(optics, "منظار 4x", 240, .4f, 2f, rig.mediumSensitivity,
                v => { rig.mediumSensitivity = v; PlayerPrefs.SetFloat("adsMedium", v); });
            MakeSlider(optics, "منظار 8x", 100, .4f, 2f, rig.sniperSensitivity,
                v => { rig.sniperSensitivity = v; PlayerPrefs.SetFloat("adsSniper", v); });
            MakeSlider(optics, "هولو", -40, .4f, 2f, rig.holoSensitivity,
                v => { rig.holoSensitivity = v; PlayerPrefs.SetFloat("adsHolo", v); });
            MakeSlider(optics, "التصويب العادي", -180, .4f, 2f, rig.ironSensitivity,
                v => { rig.ironSensitivity = v; PlayerPrefs.SetFloat("adsIron", v); });
            if (SystemInfo.supportsGyroscope)
            {
                aimGyro = Input.gyro;
                gyroGain = Mathf.Clamp(PlayerPrefs.GetFloat("aimGyroGain", 0f), 0f, 3f);
                var gyroSettings = Rt("AimGyro", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                    new Vector2(-550, 55), new Vector2(640, 130));
                gyroSettings.localScale = Vector3.one * .62f;
                MakeSlider(gyroSettings, "جيروسكوب التصويب (صفر للإيقاف)", 0, 0f, 3f, gyroGain,
                    value => { gyroGain = value; PlayerPrefs.SetFloat("aimGyroGain", value); });
            }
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
            string[] outfitNames = { "الجندي الأصلي", "المومياء البيضاء", "المومياء الصفراء", "التكتيكي" };
            outfitImgs = new Image[OutfitIds.Length];
            for (int i = 0; i < OutfitIds.Length; i++)
            {
                int outfitId = OutfitIds[i];
                PBtn(p, outfitNames[i], new Vector2(-420 + i * 280, -320), new Vector2(265, 68), () => SetOutfitSelection(outfitId), out outfitImgs[i]);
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
                    outfitImgs[i].color = SoldierModel.NormalizeOutfit(selected) == OutfitIds[i] ? new Color(accent.r, accent.g, accent.b, .9f) : Color.white;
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
            if (layoutPanel != null) Destroy(layoutPanel.gameObject);
            leftFireHeld = rightFireHeld = false;
            pausePanel.SetActive(on); Time.timeScale = on && !Net.NetLobby.InRoom ? 0f : 1f; ws.PressFire(false);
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
            if (WarZone.Net.NetLobby.BlockRespawn) { WarZone.Net.NetLobby.Toast("انتظر حتى تنتهي الجولة", 3f); return; }
            if (!WarZone.Net.NetLobby.InRoom) WeaponCrates.ResetAll();
            RespawnNow();
        }

        public void RespawnNow()
        {
            if (grenade != null) grenade.ResetRound();
            if (bag != null) bag.SetActive(false);
            deadPanel.SetActive(false); pc.enabled = true; ws.enabled = true;
            hp.Init(100f, 50f); ws.ResetAmmo(); if (miniDrones != null) miniDrones.ResetCharges(); pc.Teleport(spawn); rig.yaw = 0; rig.pitch = 0;
        }

        // ---------- أحداث ----------
        void RefreshWeapon()
        {
            RefreshBag();
            var c = ws.Current; if (c == null || c.s == null) return;
            int reticleStyle = string.IsNullOrEmpty(c.s.id) ? -1 :
                PlayerPrefs.GetInt("reticle_style_" + c.s.id, -1);
            if (scopeOverlay != null) scopeOverlay.SetReticleStyle(reticleStyle);
            RefreshReticleButtons(reticleStyle);
            SetT(nameTxt, c.s.nameAr);
            var primary = c;
            if (c.s.model == "wz_pistol")
                for (int i = 0; i < ws.slots.Length; i++)
                    if (ws.Available(i) && ws.slots[i].s.model != "wz_pistol") { primary = ws.slots[i]; break; }
            priIcon.enabled = primary.s.model != "wz_pistol";
            priAmmo.text = !priIcon.enabled ? "–" : primary.mag + " / " + primary.reserve;
            for (int i = 0; i < ws.slots.Length; i++)
                if (ws.slots[i].s.model == "wz_pistol") pisAmmo.text = ws.slots[i].mag + " / " + ws.slots[i].reserve;
            string gunIcon = GunIcon(primary.s.model);
            var gunTex = Resources.Load<Texture2D>("HUD_ICONS/" + gunIcon);
            if (gunIcon == "gun_rifle" || gunTex == null) priIcon.sprite = Ref("w_rifle");
            else
            {
                Sprite gunSprite;
                if (!refSprites.TryGetValue(gunIcon, out gunSprite))
                    refSprites[gunIcon] = gunSprite = Sprite.Create(gunTex, new Rect(0, gunTex.height * .2f, gunTex.width, gunTex.height * .6f), new Vector2(.5f, .5f));
                priIcon.sprite = gunSprite;
            }
            for (int i = 0; i < slotImgs.Length; i++) slotImgs[i].color = i == ws.index ? new Color(accent.r, accent.g, accent.b, .7f) : dark;

            int level = WeaponProgression.GetLevel(c.s.id);
            lvTxt.text = "Lv." + level;
            if (upgradeLabel != null)
                SetT(upgradeLabel, level >= WeaponProgression.MaxLevel ? "المستوى 5 - مكتمل" : "ترقية مجانية | المستوى " + level + "/5");
            if (upgradeButton != null)
            {
                upgradeButton.interactable = level < WeaponProgression.MaxLevel;
                var image = upgradeButton.GetComponent<Image>();
                if (image != null) image.color = level < WeaponProgression.MaxLevel ? Color.white : new Color(.48f, .58f, .66f, .7f);
            }
        }

        // ---------- أشكال التصويب (18 شكلاً) ----------
        // زر صغير بجانب الإعدادات يفتح لوحة اختيار؛ الاختيار محفوظ لكل سلاح.
        void BuildReticleButton()
        {
            float size = 56f * K;
            var rt = Rt("reticleBtn", safe, TopRightAnchor, TopRightAnchor, TRp(1470, 52), new Vector2(size, size));
            BuildButtonDepth(rt, size, size, true);
            var hit = Img(rt, new Color(1f, 1f, 1f, .01f), circle, true);
            var mid = new Vector2(.5f, .5f);
            Img(Rt("Lens", rt, mid, mid, Vector2.zero, new Vector2(size * .72f, size * .72f)), new Color(.01f, .02f, .03f, .95f), circle);
            Img(Rt("Rim", rt, mid, mid, Vector2.zero, new Vector2(size * .78f, size * .78f)), new Color(.55f, .62f, .68f, .9f), ring);
            reticleIconRoot = Rt("Icon", rt, mid, mid, Vector2.zero, Vector2.one);
            reticleIconRoot.localScale = Vector3.one * (size * .72f / 2f / 420f);
            RebuildReticleIcon(-1);
            var tb = rt.gameObject.AddComponent<TouchButton>();
            tb.onDown = ToggleReticlePanel;
            flightHide.Add(rt.gameObject);
        }

        void RebuildReticleIcon(int style)
        {
            if (reticleIconRoot == null) return;
            for (int i = reticleIconRoot.childCount - 1; i >= 0; i--)
                Destroy(reticleIconRoot.GetChild(i).gameObject);
            ReticleLibrary.Build(reticleIconRoot, style < 0 ? 1 : style, font);
        }

        void ToggleReticlePanel()
        {
            if (reticlePanel == null) BuildReticlePanel();
            bool on = !reticlePanel.activeSelf;
            reticlePanel.SetActive(on);
            if (on) RefreshReticleButtons(currentReticle);
        }

        void BuildReticlePanel()
        {
            var bg = Stretch("ReticlePanel", cv);
            reticlePanel = bg.gameObject;
            var dim = Img(bg, new Color(0f, 0f, 0f, .72f), null, true);
            var dimBtn = reticlePanel.AddComponent<Button>();
            dimBtn.targetGraphic = dim; dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => reticlePanel.SetActive(false));

            var mid = new Vector2(.5f, .5f);
            var box = Rt("Box", bg, mid, mid, Vector2.zero, new Vector2(960, 800));
            var boxImg = Img(box, new Color(.02f, .07f, .10f, .97f), icePanel, true);
            boxImg.type = Image.Type.Sliced;
            Txt(Rt("Title", box, mid, mid, new Vector2(0, 350), new Vector2(800, 60)), "اختر شكل التصويب", 40, Color.white);

            int count = ReticleLibrary.Count;
            reticleButtonImages = new Image[count + 1];
            for (int i = 0; i <= count; i++)
            {
                int style = i == count ? -1 : i;
                int col = i % 5, row = i / 5;
                var cell = Rt("Cell" + i, box, mid, mid, new Vector2((col - 2) * 180f, 215f - row * 160f), new Vector2(166f, 150f));
                var ci = Img(cell, Color.white, icePanel, true); ci.type = Image.Type.Sliced;
                var btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = ci; btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => { SelectReticleStyle(style); reticlePanel.SetActive(false); });
                reticleButtonImages[i] = ci;

                // عدسة مصغّرة تُظهر الشكل
                Img(Rt("Lens", cell, mid, mid, new Vector2(0, 20), new Vector2(104, 104)), new Color(.02f, .03f, .04f, 1f), circle);
                if (style >= 0 && ReticleLibrary.IsTinted(style))
                    Img(Rt("Tint", cell, mid, mid, new Vector2(0, 20), new Vector2(98, 98)),
                        ReticleLibrary.Tint(style) * new Color(1f, 1f, 1f, 2.4f), circle);
                Img(Rt("Rim", cell, mid, mid, new Vector2(0, 20), new Vector2(110, 110)), new Color(.55f, .62f, .68f, .95f), ring);
                var thumb = Rt("Ret", cell, mid, mid, new Vector2(0, 20), Vector2.one);
                thumb.localScale = Vector3.one * (46f / 420f);
                ReticleLibrary.Build(thumb, style < 0 ? 1 : style, font);
                string name = style < 0 ? "الأصلي" : ReticleLibrary.Names[style];
                Txt(Rt("Name", cell, mid, mid, new Vector2(0, -58), new Vector2(160, 30)), name, 21, Color.white);
            }

            var closeRt = Rt("Close", box, mid, mid, new Vector2(0, -360), new Vector2(220, 50));
            var closeImg = Img(closeRt, new Color(.08f, .26f, .36f, 1f), icePanel, true); closeImg.type = Image.Type.Sliced;
            var closeBtn = closeRt.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = closeImg; closeBtn.transition = Selectable.Transition.None;
            closeBtn.onClick.AddListener(() => reticlePanel.SetActive(false));
            Txt(Stretch("L", closeRt), "إغلاق", 28, Color.white);

            flightHide.Add(reticlePanel);
            reticlePanel.SetActive(false);
        }

        void SelectReticleStyle(int style)
        {
            var current = ws != null ? ws.Current : null;
            if (current == null || current.s == null || string.IsNullOrEmpty(current.s.id)) return;

            style = Mathf.Clamp(style, -1, ReticleLibrary.Count - 1);
            PlayerPrefs.SetInt("reticle_style_" + current.s.id, style);
            PlayerPrefs.Save();

            if (scopeOverlay != null) scopeOverlay.SetReticleStyle(style);
            RefreshReticleButtons(style);
        }

        void RefreshReticleButtons(int selected)
        {
            if (selected != currentReticle || (reticleIconRoot != null && reticleIconRoot.childCount == 0))
                RebuildReticleIcon(selected);
            currentReticle = selected;
            if (reticleButtonImages == null) return;

            for (int i = 0; i < reticleButtonImages.Length; i++)
            {
                var image = reticleButtonImages[i];
                if (image == null) continue;

                int style = i == ReticleLibrary.Count ? -1 : i;
                image.color = selected == style
                    ? new Color(.48f, .88f, 1f, 1f)
                    : Color.white;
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
            RefreshBag();
            if (h.health < lastHp) dmgT = 1f;
            lastHp = h.health;
            healthFill.anchorMax = new Vector2(Mathf.Clamp01(h.health / h.maxHealth), 1);
            armorFill.anchorMax = new Vector2(h.maxArmor > 0 ? Mathf.Clamp01(h.armor / h.maxArmor) : 0, 1);
            SetT(healthTxt, "الصحة " + Mathf.CeilToInt(h.health));
            hpBarFill.anchorMax = new Vector2(Mathf.Clamp01(h.health / h.maxHealth), 1);
            SetT(armorTxt, "الدرع " + Mathf.CeilToInt(h.armor));
        }

        void OnHit(bool kill)
        {
            hitT = .25f; hitCol = kill ? new Color(1, .2f, .2f) : Color.white; hitMarker.SetActive(true);
            foreach (var b in hitBars) b.color = hitCol;
        }

        void OnDied(Health h, GameObject src)
        {
            if (TrainingCar.Instance != null) TrainingCar.Instance.Leave(true);
            leftFireHeld = rightFireHeld = false;
            if (bag != null) bag.SetActive(false);
            deadPanel.SetActive(true); pc.enabled = false; ws.PressFire(false); ws.enabled = false;
        }

        float lastCrossGap = -99f;
        static readonly string[] compassLabels = MakeCompassLabels();
        static string[] MakeCompassLabels()
        {
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            var labels = new string[24];
            for (int centre = 0; centre < 360; centre += 15)
            {
                var line = new System.Text.StringBuilder();
                for (int k = -3; k <= 3; k++)
                {
                    int angle = ((centre + k * 15) % 360 + 360) % 360;
                    string mark = angle % 45 == 0 ? dirs[angle / 45] : angle.ToString();
                    if (k == 0) line.Append("<color=#FFD633>").Append(mark).Append("</color>");
                    else line.Append(mark);
                    if (k < 3) line.Append("     ");
                }
                labels[centre / 15] = line.ToString();
            }
            return labels;
        }

        bool lastZone;
        int lastAlive = -1, lastWave = -1, lastSeconds = -1, lastCompassCentre = int.MinValue, lastDroneKey = -1;

        void Update()
        {
            ApplySafeArea();
            UpdateAimGyro();
            float dt = Time.unscaledDeltaTime;
            if (islandMapPanel != null && islandMapPanel.activeSelf) UpdateIslandMap();
            float g = 12f + ws.ComputeSpread() * 10f;
            if (Mathf.Abs(g - lastCrossGap) > .25f)
            {
                lastCrossGap = g;
                cross[0].anchoredPosition = new Vector2(0, g + 9); cross[1].anchoredPosition = new Vector2(0, -g - 9);
                cross[2].anchoredPosition = new Vector2(-g - 9, 0); cross[3].anchoredPosition = new Vector2(g + 9, 0);
            }
            crossRoot.SetActive(!flight && !(ws.Aiming && ws.Current != null &&
                (ws.Current.s.optic != Optic.Iron ||
                (scopeOverlay != null && scopeOverlay.HasCustomReticle))));
            // النصوص تُبنى فقط عند تغيّر القيمة: تجنّب تخصيص ذاكرة (GC) كل إطار.
            int countdown = Net.NetLobby.ZoneSeconds;
            bool zone = countdown >= 0;
            if (zone != lastZone) { lastZone = zone; lastAlive = lastWave = -1; }
            int aliveNow = zone ? Net.NetLobby.Survivors : EnemyAI.AliveCount;
            int waveNow = zone ? (countdown > 285 ? 1 : countdown > 165 ? 2 : countdown > 120 ? 3 : 4) : EnemyDirector.Wave;
            if (aliveNow != lastAlive) { lastAlive = aliveNow; SetT(statsTxt, (zone ? "الباقون : " : "العدو : ") + aliveNow); }
            if (waveNow != lastWave) { lastWave = waveNow; SetT(waveTxt, "المرحلة : " + waveNow); }
            int seconds = zone ? countdown : (int)Time.timeSinceLevelLoad;
            if (seconds != lastSeconds)
            {
                lastSeconds = seconds;
                timerTxt.text = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            }
            if (toastT > 0f) { toastT -= dt; if (toastT <= 0f) toastTxt.text = ""; }
            if (compassTxt != null && pc != null &&
                Mathf.RoundToInt(pc.transform.eulerAngles.y / 15f) * 15 != lastCompassCentre)
            {
                lastCompassCentre = Mathf.RoundToInt(pc.transform.eulerAngles.y / 15f) * 15;
                compassTxt.text = compassLabels[(lastCompassCentre / 15) % 24];
            }
            // الخريطة المصغّرة والرادار بمعدّل 30 مرة/ثانية تكفي بصرياً وتوفّر عملاً كل إطار ثانٍ.
            bool mapTick = (Time.frameCount & 1) == 0;
            if (mapTick) UpdateMiniMap();
            if (radarRoot != null)
            {
                bool showMap = !flight && (islandMapPanel == null || !islandMapPanel.activeSelf);
                if (radarRoot.gameObject.activeSelf != showMap) radarRoot.gameObject.SetActive(showMap);
                if (showMap && mapTick) UpdateRadar();
            }

            if (hitT > 0f) { hitT -= dt; if (hitT <= 0f) hitMarker.SetActive(false); }
            if (dmgT > 0f) dmgT = Mathf.MoveTowards(dmgT, 0f, dt * 1.5f);
            vignette.color = new Color(.8f, 0, 0, dmgT * .45f);
            msgTxt.enabled = ws.Reloading;
            if (miniDrones != null)
            {
                int droneKey = miniDrones.Charges * 100 + miniDrones.MaxCharges;
                if (droneKey != lastDroneKey)
                {
                    lastDroneKey = droneKey;
                    if (miniDroneLabel != null)
                        SetT(miniDroneLabel, "مسيّرة " + miniDrones.Charges + "/" + miniDrones.MaxCharges);
                    if (droneCount != null) droneCount.text = miniDrones.Charges.ToString();
                }
            }

            Color on = new Color(.2f, 1f, .55f, 1f);
            sprintImg.color = pc.sprinting ? on : Color.clear;
            crouchImg.color = pc.stance == Stance.Crouch ? on : Color.clear;
            proneImg.color = pc.stance == Stance.Prone ? on : Color.clear;
            aimImg.color = ws.Aiming ? on : Color.clear;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F)) ws.PressFire(true);
            if (Input.GetKeyUp(KeyCode.F)) ws.PressFire(false);
            if (Input.GetKeyDown(KeyCode.R)) ws.Reload();
            if (Input.GetKeyDown(KeyCode.Q)) ws.ToggleAim();
            if (Input.GetKeyDown(KeyCode.V)) rig.ToggleView();
            if (Input.GetKeyDown(KeyCode.Escape)) { if (bag != null && bag.activeSelf) bag.SetActive(false); else if (islandMapPanel != null && islandMapPanel.activeSelf) SetIslandMap(false); else SetPause(!pausePanel.activeSelf); }
            for (int i = 0; i < ws.slots.Length; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) ws.Select(i);
#endif
        }

        UnityEngine.Gyroscope aimGyro;
        float gyroGain;
        bool ownsGyro, gyroPaused;

        void ReleaseGyro()
        {
            if (ownsGyro && aimGyro != null) aimGyro.enabled = false;
            ownsGyro = false;
        }

        void OnDisable() => ReleaseGyro();

        void OnDestroy()
        {
            if (ws != null) { ws.Changed -= RefreshWeapon; ws.HitMarker -= OnHit; }
            if (hp != null) { hp.Changed -= OnHealth; hp.Died -= OnDied; }
            if (Instance == this) Instance = null;
        }

        void UpdateAimGyro()
        {
            if (aimGyro == null) return;
            if (gyroGain <= 0f || gyroPaused || !Application.isFocused || flight ||
                rig == null || !rig.isActiveAndEnabled || pc == null || !pc.isActiveAndEnabled ||
                ws == null || !ws.isActiveAndEnabled || Time.timeScale <= 0f ||
                (bag != null && bag.activeSelf) || (islandMapPanel != null && islandMapPanel.activeSelf))
            {
                ReleaseGyro();
                return;
            }
            if (!aimGyro.enabled)
            {
                aimGyro.enabled = true;
                ownsGyro = true;
                return;
            }
            if (!ws.Aiming || Screen.height <= 0) return;
            Vector3 rate = aimGyro.rotationRateUnbiased;
            Vector2 delta = new Vector2(-rate.y, rate.x);
            if (delta.sqrMagnitude < .0001f) return;
            float seconds = Mathf.Min(Time.unscaledDeltaTime, .05f);
            rig.AddLook(delta * (gyroGain * Mathf.Rad2Deg * seconds * Screen.height / 200f));
        }

        void OnApplicationPause(bool paused)
        {
            gyroPaused = paused;
            if (paused) { ReleaseGyro(); PlayerPrefs.Save(); }
        }

        void OnApplicationQuit()
        {
            PlayerPrefs.Save();
        }
    }
}
