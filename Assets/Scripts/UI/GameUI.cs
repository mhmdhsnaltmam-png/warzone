using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone
{
    /// الواجهة بالكامل تُبنى من الكود: أزرار لمس، HUD، إعدادات، شاشة الموت — بالعربية
    public partial class GameUI : MonoBehaviour
    {
        PlayerController pc; CameraRig rig; WeaponSystem ws; Health hp; MiniDroneSystem miniDrones;
        Font font; Sprite circle, ring, icePanel; Transform cv; RectTransform safe;
        Rect appliedSafeArea; Vector2Int appliedScreenSize;
        readonly System.Collections.Generic.List<GameObject> flightHide = new System.Collections.Generic.List<GameObject>();
        bool flight; Text statsTxt;
        readonly Color accent = new Color(.12f, .72f, 1f), dark = new Color(.015f, .055f, .09f, .82f);

        RectTransform healthFill, armorFill; Text healthTxt, armorTxt, ammoTxt, nameTxt, msgTxt;
        Image vignette; Image[] slotImgs; Text[] slotTxt;
        RectTransform radarRoot; RectTransform radarPlayer; RectTransform radarNorth; RectTransform[] radarEnemyDots = new RectTransform[24];
        Text compassTxt; RectTransform miniMapRoot; RectTransform miniMapWorld; RectTransform miniMapPlayer; RectTransform[] miniMapEnemyDots = new RectTransform[12];
        readonly RectTransform[] vehicleDots = new RectTransform[TrainingCar.VehicleCount];
        GameObject islandMapPanel; RectTransform islandMapFrame; RectTransform islandMapPlayer;
        RectTransform[] islandMapEnemyDots = new RectTransform[44];
        const float RadarRange = 180f;
        const float CurrentMapHalfExtent = 2000f;
        const float CurrentMapPixels = 620f;
        Image sprintImg, crouchImg, proneImg, aimImg, fpsImgAuto, fpsImg30, fpsImg60; Image[] qImgs, outfitImgs; Button upgradeButton; Text upgradeLabel; Image[] reticleButtonImages; RectTransform reticleIconRoot; GameObject reticlePanel; int currentReticle = -1;
        RectTransform[] cross = new RectTransform[4]; ScopeOverlay scopeOverlay; GameObject crossRoot, hitMarker, pausePanel, deadPanel;
        Image[] hitBars; float hitT, dmgT, lastHp = 100f; Color hitCol;
        readonly Vector3 spawn = new Vector3(0, .05f, -10f);
        static readonly Vector2 TopRightAnchor = new Vector2(1f, 1f);

        public static GameUI Instance;
        internal static bool SettingsOpen => Instance && Instance.pausePanel && Instance.pausePanel.activeSelf;
        CanvasGroup gameplay;
        GameObject jetPrompt;
        RectTransform jetMarker;
        WeaponCrates suspendedCratePrompt;
        readonly System.Collections.Generic.List<TouchButton> heldButtons = new System.Collections.Generic.List<TouchButton>(64);
        ErrorOverlay diagnostics;
        SkyDome daylight;
        public void Init(PlayerController p, CameraRig r, WeaponSystem w, Health h, SkyDome sky = null)
        {
            daylight = sky;
            Instance = this;
            diagnostics = gameObject.AddComponent<ErrorOverlay>();
            diagnostics.Bind(p, w);
            w.BindDiagnostics(diagnostics);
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

            // One visibility and raycast scope, including the optical overlay.
            // Keep menus and the layout editor outside it. Online play does not pause time.
            cv = Stretch("Gameplay", cv);
            gameplay = cv.gameObject.AddComponent<CanvasGroup>();
            BuildControls(); BuildHud(); BuildCompanions(); BuildIslandMap(); BuildFleet(); BuildBag(); BuildPowers();
            cv = go.transform;
            BuildPause(); BuildDead();
            ws.AmmoSpent += RefreshSpentAmmo; ws.Changed += RefreshWeapon; ws.HitMarker += OnHit; hp.Changed += OnHealth; hp.Died += OnDied;
            ApplySettings(); RefreshWeapon(); OnHealth(hp);
            PanelReveal.Attach(go,true);
            PanelReveal.Attach(bag);
            PanelReveal.Attach(pausePanel,true);
            PanelReveal.Attach(deadPanel,true);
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

        GameObject jumpFromPlane, switchAircraft;
        bool boardingHud;
        Sprite mapDisk;
        readonly RectTransform[] bearings = new RectTransform[4];

        Sprite MakeCircle(bool plain = false)
        {
            Sprite supplied = plain ? null : LoadPackSprite("HUD_CircleButton");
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
        TouchButton islandButton;
        UavFlight scanSource;
        AirWake wake;
        Transform flightActor;
        int wakeMode;
        internal bool IslandMapOpen => islandMapPanel != null && islandMapPanel.activeSelf;

        public void SetFlight(bool f) => SetFlight(f, null);

        internal void SetFlight(bool f, UavFlight uav)
        {
            if (PlayerController.RemoteView || (flightActor && (wakeMode==1 || wakeMode==2)))
                CancelGameplayInput();
            if (uav != null) scanSource = uav;
            flightActor=null;
            wake=default;
            if (f && pc && !pc.OnTransport && !TrainingCar.Instance)
            {
                if (uav) { flightActor=uav.transform; wakeMode=2; }
                else if (JetFlight.Instance && JetFlight.Instance.Piloted)
                { flightActor=JetFlight.Instance.transform; wakeMode=3; }
                else
                {
                    var mini=FindFirstObjectByType<MiniDroneProjectile>();
                    if (mini) { flightActor=mini.transform; wakeMode=1; }
                }
            }
            if (!f && flight && IslandMapOpen) SetIslandMap(false);
            if (f && collectionPanel) CloseCollection();
            if (f && dancePanel) dancePanel.gameObject.SetActive(false);
            if (f && bag != null) bag.SetActive(false);
            if (animal) animal.Suspend(f);
            if (f && animalPanel) animalPanel.SetActive(false);
            flight = f;
            if (f && moreRoot != null) moreRoot.SetActive(false);
            foreach (var g in flightHide) if (g != null) g.SetActive(!f);
            if (f && uav != null && islandButton != null) islandButton.gameObject.SetActive(true);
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
                case "wz_gold8":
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

        Texture2D settingsArt;
        void MakeSlider(Transform parent,string label,float y,float min,float max,float val,Action<float> cb)
        {
            bool wide=parent==settingsPage;
            float width=wide?466:294;
            var rt=Rt("Slider",parent,MapCenter,MapCenter,new Vector2(0,y),new Vector2(width,46));
            Img(rt,Color.clear,null,true);
            Txt(Rt("L",rt,MapCenter,MapCenter,new Vector2(0,wide?34:22),new Vector2(width+20,wide?32:22)),
                label,wide?23:15,Color.white);
            var track=Rt("Track",rt,MapCenter,MapCenter,Vector2.zero,new Vector2(width,wide?9:7));
            Img(track,new Color(.035f,.09f,.13f));
            var fill=Stretch("Fill",track);
            Img(fill,new Color(.16f,.8f,1));
            for(int i=1;i<15;i++)
                Img(Rt("Tick",rt,MapCenter,MapCenter,new Vector2(width*(i/15f-.5f),-15),new Vector2(1,7)),new Color(1,1,1,.54f));
            var hd=Rt("Handle",rt,MapCenter,MapCenter,Vector2.zero,new Vector2(wide?27:19,wide?47:35));
            var hi=Img(hd,settingsArt?Color.clear:BlueEdge,icePanel,true);
            if(settingsArt)
            {
                var art=AtlasPart(hd,settingsArt,675,129,27,47);
                art.rectTransform.anchoredPosition=Vector2.zero;
                art.rectTransform.sizeDelta=hd.sizeDelta;
            }
            var sl=rt.gameObject.AddComponent<Slider>();
            sl.fillRect=fill; sl.handleRect=hd; sl.targetGraphic=hi; sl.minValue=min; sl.maxValue=max;
            sl.SetValueWithoutNotify(val);
            sl.onValueChanged.AddListener(v=>cb(v));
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
            if(name=="aim" || name=="jump" || name=="prone" || name=="crouch" ||
                name=="sprint" || name=="grenade" || name=="drone")
                Img(Stretch("Edge",image.transform),Color.white,Ref(name=="sprint" ? "rimGold" : "rimBlue"));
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

        Text medicineCount;
        int doses=1;
        Image rifleSlot,pistolSlot;
        bool leftFireHeld, rightFireHeld;

        bool CanUseGroundButton() => pc && pc.isActiveAndEnabled && !pc.Dropping && !pc.OnTransport &&
            !flight && hp && !hp.IsDead && !hp.IsDowned && Time.timeScale>0 && !IslandMapOpen &&
            !(pausePanel && pausePanel.activeSelf) && !(bag && bag.activeSelf);

        GameObject aircraftMenu;

        void AircraftMenu()
        {
            if (!CanUseGroundButton() || !pc.GroundedNow) return;
            if (!aircraftMenu)
            {
                var panel=Stretch("AircraftMenu",gameplay.transform);
                aircraftMenu=panel.gameObject;
                Img(panel,new Color(0,.03f,.07f,.7f),null,true);
                PBtn(panel,"استدعاء الشبحية",new Vector2(0,110),new Vector2(480,88),()=>CallAircraft(false),out _);
                PBtn(panel,"استدعاء المسيّرة",Vector2.zero,new Vector2(480,88),()=>CallAircraft(true),out _);
                PBtn(panel,"إغلاق",new Vector2(0,-110),new Vector2(300,74),()=>aircraftMenu.SetActive(false),out _);
            }
            CancelGameplayInput();
            if (moreRoot) moreRoot.SetActive(false);
            aircraftMenu.SetActive(true);
        }

        void CallAircraft(bool drone)
        {
            aircraftMenu.SetActive(false);
            if(CanUseGroundButton() && pc.GroundedNow)
                Net.NetWorldSync.RequestAircraft(drone,pc.transform.position);
        }

        // Generic virtual scene placement around the player's game character.
        // This is only spawn-site selection; network ownership and vehicle
        // behavior remain unchanged.
        static readonly float[] LandRings={0f,4f,8f,14f,22f,34f,46f};
        static readonly float[] LandSpokes={0f,45f,-45f,90f,-90f,135f,-135f,180f};

        static bool DryPlacementSurface(Vector3 candidate,out RaycastHit floor)
        {
            floor=default;
            if(Mathf.Abs(candidate.x)>1980f || Mathf.Abs(candidate.z)>1980f) return false;
            float terrain=IslandTerrainStreamer.SampleHeight(candidate.x,candidate.z);
            if(terrain<=River.SurfaceAt(new Vector3(candidate.x,terrain,candidate.z))+.12f) return false;
            Vector3 probe=new Vector3(candidate.x,terrain+5f,candidate.z);
            if(!Physics.Raycast(probe,Vector3.down,out floor,10f,~(1<<2),QueryTriggerInteraction.Ignore)) return false;
            // Do not place on a roof, water surface, or a disconnected level.
            return floor.normal.y>=.97f && Mathf.Abs(floor.point.y-terrain)<=1.15f &&
                floor.point.y>River.SurfaceAt(floor.point)+.12f;
        }

        static bool TryVirtualLandPlacement(Vector3 start,float yaw,bool compact,out Vector3 position,out float rotation)
        {
            position=default; rotation=yaw;
            Vector3 half=compact ? new Vector3(4,3,5) : new Vector3(7,3,9);
            float baseDistance=compact ? 7f : 14f;
            foreach(float ring in LandRings)
            {
                foreach(float spoke in LandSpokes)
                {
                    Vector3 candidate=start+Quaternion.Euler(0,yaw+spoke,0)*Vector3.forward*(baseDistance+ring);
                    if(!DryPlacementSurface(candidate,out var floor)) continue;
                    Vector3 at=floor.point+Vector3.up*.08f;
                    for(int orientation=0;orientation<2;orientation++)
                    {
                        float heading=yaw+orientation*90f;
                        Quaternion turn=Quaternion.Euler(0,heading,0);
                        if(Physics.CheckBox(at+Vector3.up*3.35f,half,turn,~(1<<2),QueryTriggerInteraction.Ignore)) continue;
                        bool supported=true;
                        for(int side=0;side<4;side++)
                        {
                            Vector3 axis=side<2 ? turn*Vector3.forward*(compact?3.75f:7f) :
                                turn*Vector3.right*(compact?3f:5f);
                            Vector3 probe=at+(side%2==0?axis:-axis);
                            if(!DryPlacementSurface(probe,out var ground) ||
                                Mathf.Abs(ground.point.y-floor.point.y)>(compact ? .65f : .35f))
                            { supported=false; break; }
                        }
                        if(!supported) continue;
                        // A summon is a virtual spawn, not travel through space.
                        // There is no need for a straight unobstructed path from
                        // the player to an otherwise valid dry scene location.
                        position=at; rotation=heading;
                        return true;
                    }
                }
            }
            return false;
        }

        internal bool StartAircraft(bool drone)
        {
            if(!CanUseGroundButton() || !pc.GroundedNow) return false;
            Vector3 start=pc.transform.position;
            float yaw=pc.transform.eulerAngles.y;
            if(!TryVirtualLandPlacement(start,yaw,drone,out var point,out float heading))
            {
                Net.NetLobby.Toast("لا توجد مساحة يابسة مناسبة قريبة، تحرك قليلاً ثم حاول");
                return false;
            }
            bool placed;
            if(drone)
            {
                var uav=FindFirstObjectByType<UavFlight>();
                placed=uav && uav.Summon(point,heading);
            }
            else
            {
                var jet=JetFlight.Instance;
                placed=jet && jet.Summon(point,heading);
            }
            if(placed)
            {
                Vector3 delta=point-start;
                Vector3 relative=Quaternion.Euler(0,-yaw,0)*delta;
                string side=Mathf.Abs(relative.z)>=Mathf.Abs(relative.x)?(relative.z>=0?"أمامك":"خلفك"):
                    (relative.x>=0?"يمينك":"يسارك");
                int distance=Mathf.RoundToInt(new Vector2(delta.x,delta.z).magnitude);
                Net.NetLobby.Toast("تم الاستدعاء على اليابسة • "+distance+" م "+side,3f);
            }
            return placed;
        }

        void BoardStealthJet()
        {
            if(!CanUseGroundButton()) return;
            var jet=JetFlight.Instance;
            if(!jet || !jet.isActiveAndEnabled || jet.Piloted)
            {
                Net.NetLobby.Toast("الطائرة غير متاحة");
                return;
            }
            if(jet.TryBoardNearby(float.PositiveInfinity)) return;
            int meters=Mathf.CeilToInt(Vector3.Distance(pc.transform.position,jet.transform.position));
            Net.NetLobby.Toast(meters>=11 ? "اقترب من الطائرة الشبحية • " + meters + " م" : "تأكد من الهبوط وتوفر المقعد");
        }

        // The crate's authoritative Taken transition grants a dose to its local recipient.
        internal bool AddMedicineFromCrate(Health recipient)
        {
            if (hp == null || hp != recipient || hp.IsDead) return false;
            doses++;
            if (medicineCount) SetT(medicineCount, doses.ToString());
            RefreshBag();
            return true;
        }

        internal void SetRescueHud(bool downed)
        {
            if(downed)
            {
                CancelGameplayInput();
                if(bag)bag.SetActive(false);
            }
        }

        void TakeMedicine()
        {
            if(!CanUseGroundButton()) return;
            if(doses<=0) { Net.NetLobby.Toast("نفد الدواء"); return; }
            if(hp.health>=hp.maxHealth) { Net.NetLobby.Toast("الصحة كاملة"); return; }
            doses--;
            SetT(medicineCount,doses.ToString());
            hp.Heal(25f);
        }

        void FrameView(TraversalFrame.Mode mode)
        {
            moreRoot.SetActive(false);
            if (!rig || !ws || !pc || !pc.isActiveAndEnabled || flight || hp.IsDead || pc.OnTransport ||
                ws.Aiming || ws.TriggerActive || ws.Striking || CastProgress >= 0f) return;
            if (rig.firstPerson && mode != TraversalFrame.Mode.Follow) rig.ToggleView();
            rig.SelectFrame(mode);
        }

        void SetFireTouch(bool left, bool down)
        {
            bool held = leftFireHeld || rightFireHeld;
            if (left) leftFireHeld = down; else rightFireHeld = down;
            if (ws != null && held != (leftFireHeld || rightFireHeld))
                ws.PressFire(leftFireHeld || rightFireHeld);
        }
        // ---------- أزرار اللمس ----------
        readonly LookGesture lookGesture = new LookGesture();
        void BuildControls()
        {
            var look = Stretch("LookArea", cv); Img(look, Color.clear, null, true);
            look.gameObject.AddComponent<TouchButton>().BindLook(lookGesture, rig.LookPad, 0f);

            safe = Stretch("Safe", cv);
            ApplySafeArea();

            // عصا الحركة
            var zone = Rt("JoyZone", safe, Vector2.zero, new Vector2(.45f, .7f), Vector2.zero, Vector2.zero);
            Img(zone, Color.clear, null, true);
            var c = new Vector2(.5f, .5f);
            var joyBase = Pic(zone, "joybase", c, new Vector2(-85, -100), 248, 248).rectTransform;
            var knob = Pic(joyBase, "joyknob", c, Vector2.zero, 104, 104).rectTransform;
            var joy = zone.gameObject.AddComponent<TouchJoystick>(); joy.zone = zone; joy.baseRt = joyBase; joy.handle = knob;
            pc.joystick = joy;

            Vector2 BR = new Vector2(1, 0), BL = new Vector2(0, 0);
            Image tmp;
            var fire = RBtn("fire", BR, BRp(1619, 665), 150, 150, out tmp);
            fire.onDown = () => SetFireTouch(false, true);
            fire.onUp = () => SetFireTouch(false, false);
            fire.BindLook(lookGesture, rig.AddLook, 1.2f);   // رعشة الإصبع على زر الإطلاق لا تحرك الكاميرا
            var leftFire = RBtn("fire", new Vector2(0, 1), TLp(99, 195), 100, 100, out tmp);
            leftFire.onDown = () => SetFireTouch(true, true);
            leftFire.onUp = () => SetFireTouch(true, false);
            var aimButton = RBtn("aim", BR, BRp(1650, 541), 90, 90, out aimImg);
            aimButton.onDown = () => ws.ToggleAim();
            aimButton.BindLook(lookGesture, rig.AddLook, 1.2f);
            var drone = RBtn("drone", BR, BRp(1518, 452), 138, 138, out tmp);
            drone.onDown = () => { if (!pc.Dropping) miniDrones.TryLaunch(); };
            droneCount = Label(drone.transform, c, new Vector2(52 * K, 46 * K), 40, 26, 24, Color.white);
            BindGrenadeButton(RBtn("grenade", BR, BRp(1456, 620), 116, 116, out tmp));
            RBtn("prone", BR, BRp(1692, 788), 92, 92, out proneImg).onDown = () => pc.ToggleProne();
            RBtn("jump", BR, BRp(1800, 763), 104, 104, out tmp).onDown = () => pc.Jump();
            RBtn("sprint", BL, BLp(357, 404), 122, 122, out sprintImg).onDown = () => pc.ToggleSprint();
            RBtn("crouch", BL, BLp(100, 748), 134, 134, out crouchImg).onDown = () => pc.ToggleCrouch();
            RBtn("gear", TopRightAnchor, TRp(1540, 52), 62, 62, out tmp).onDown = () => SetPause(true);
            BuildReticleButton();
            BuildDanceButton();
            BuildCollectionButton();
            RBtn("jet",BL,BLp(107,504),138,138,out tmp).onDown=AircraftMenu;
            var med=RBtn("medicine",BR,BRp(1456,755),114,114,out tmp);
            med.onDown=TakeMedicine;
            medicineCount=Label(med.transform,c,new Vector2(48,50),32,28,22,Color.white);
            SetT(medicineCount,doses.ToString());
            var rooms=Pic(safe,"rooms",new Vector2(0,1),TLp(502,154),158,54,true);
            var lobbyButton=rooms.gameObject.AddComponent<Button>();
            lobbyButton.targetGraphic=rooms;
            lobbyButton.onClick.AddListener(Net.NetLobby.ToggleRooms);

            // القائمة اليمنى
            RBtn("m_bag", TopRightAnchor, TRp(1781, 294), 144, 54, out tmp).onDown = OpenBag;
            islandButton = RBtn("m_map", TopRightAnchor, TRp(1781, 348), 144, 52, out tmp);
            islandButton.onDown = () => SetIslandMap(true);
            RBtn("m_jet",TopRightAnchor,TRp(1781,402),152,51,out tmp).onDown=AircraftMenu;
            RBtn("m_drone", TopRightAnchor, TRp(1781, 456), 144, 54, out tmp).onDown = () => { if (!pc.Dropping) miniDrones.TryLaunch(); };
            RBtn("m_car", TopRightAnchor, TRp(1781, 510), 144, 54, out tmp).onDown = EnterCar;
            RBtn("m_chute", TopRightAnchor, TRp(1781, 564), 144, 52, out tmp).onDown = pc.OpenChute;
            jetPrompt = PBtnAt(safe, "اركب الطائرة  YF-23", new Vector2(.64f,.78f),
                Vector2.zero, new Vector2(280,78), BoardStealthJet, out _).gameObject;
            jetPrompt.SetActive(false);
            carExit = PBtnAt(safe, "نزول", new Vector2(1, 0), new Vector2(-160, 120), new Vector2(210, 80), ExitCar, out _).gameObject;
            carExit.SetActive(false);
            jumpFromPlane=PBtnAt(safe,"النزول بالمظلة",new Vector2(1f,.5f),new Vector2(-205f,-65f),
                new Vector2(275f,86f),pc.BailOut,out _).gameObject;
            jumpFromPlane.SetActive(false);
            switchAircraft = PBtnAt(safe,"تبديل الطائرة",new Vector2(1f,.5f),new Vector2(-205f,40f),
                new Vector2(275f,86f),pc.SwitchAircraft,out _).gameObject;
            switchAircraft.SetActive(false);
            RBtn("m_more", TopRightAnchor, TRp(1781, 618), 144, 49, out tmp).onDown = () => moreRoot.SetActive(!moreRoot.activeSelf);

            // "المزيد": المنظور وترقية السلاح
            moreRoot = Stretch("MoreRoot", safe).gameObject;
            Image viewImage, upgradeImage;
            PBtnAt(moreRoot.transform, "المنظور", TopRightAnchor, TRp(1617, 300), new Vector2(180, 60), () => rig.ToggleView(), out viewImage);
            upgradeButton = PBtnAt(moreRoot.transform, "ترقية السلاح", TopRightAnchor, TRp(1617, 358), new Vector2(180, 60), UpgradeSelected, out upgradeImage);
            upgradeLabel = Txt(Rt("UpgradeLevel", moreRoot.transform, TopRightAnchor, TopRightAnchor, TRp(1617, 400), new Vector2(200, 24)), "", 15, accent);
            PBtnAt(moreRoot.transform, "تدريب الهبوط", TopRightAnchor, TRp(1617, 460),
                new Vector2(180, 60), () =>
                {
                    moreRoot.SetActive(false);
                    if (Net.NetLobby.InRoom || flight || hp.IsDead || !pc.isActiveAndEnabled ||
                        !pc.GroundedNow || pc.Dropping) { Net.NetLobby.Toast("متاح على الأرض في التدريب الفردي"); return; }
                    pc.StartDrop(pc.transform.position);
                }, out _);
            PBtnAt(moreRoot.transform, "دوران أمامي", TopRightAnchor, TRp(1408, 300),
                new Vector2(195, 58), () => FrameView(TraversalFrame.Mode.Front), out _);
            PBtnAt(moreRoot.transform, "بانوراما", TopRightAnchor, TRp(1408, 367),
                new Vector2(195, 58), () => FrameView(TraversalFrame.Mode.Panorama), out _);
            PBtnAt(moreRoot.transform, "عودة للعب", TopRightAnchor, TRp(1408, 434),
                new Vector2(195, 58), () => FrameView(TraversalFrame.Mode.Follow), out _);
            PBtnAt(moreRoot.transform, "نهار / غروب", TopRightAnchor, TRp(1408, 501),
                new Vector2(195, 58), () =>
                {
                    moreRoot.SetActive(false);
                    if (daylight) daylight.ToggleTrainingLight();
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

            if(settingsPage && pausePanel.activeSelf) FitSettingsPage();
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
            Pic(safe, "vitals", TL, TLp(315.5f, 64.5f), 291, 91);
            healthFill = RefBar(TL, TLp(360, 44), 170, 24, GoldEdge);
            armorFill = RefBar(TL, TLp(360, 81), 170, 24, new Color(.1f, .68f, 1f));
            healthTxt = Label(safe, TL, TLp(244, 44), 56, 26, 22, Color.white);
            armorTxt = Label(safe, TL, TLp(244, 81), 56, 26, 22, Color.white);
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
            radarRoot.anchoredPosition = TLp(112, 333);
            radarRoot.localScale = Vector3.one * (163f * K / 176f);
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
            miniMapRoot.anchoredPosition = TRp(1730, 117);
            miniMapRoot.sizeDelta = Vector2.one * (204 * K);
            miniMapRoot.gameObject.AddComponent<TouchButton>().onUp = () => SetIslandMap(true);
            Pic(safe, "timer", TopRightAnchor, TRp(1729.5f, 243f), 177, 41);
            timerTxt = Label(safe, TopRightAnchor, TRp(1745, 243), 90, 30, 26, Color.white);

            // شريط السلاح السفلي
            var bar = Stretch("WeaponBar", safe);
            flightHide.Add(bar.gameObject);
            Pic(bar, "s_grenade", BC, BCp(676.5f, 756), 127, 96);
            Pic(bar, "w_grenade", BC, BCp(674, 758), 60, 66);
            rifleSlot=Pic(bar, "s_main", BC, BCp(867.5f, 755), 295, 100);
            priIcon = Pic(bar, "w_rifle", BC, BCp(882, 750), 190, 61);
            priIcon.preserveAspect = true;
            pistolSlot=Pic(bar, "s_pistol", BC, BCp(1072.5f, 755), 175, 100);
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
            BindGrenadeButton(Hit("GrenadeHit", BC, BCp(676, 756), 100, 90, null));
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
            scopeOverlay.HipReticle = crossRoot.AddComponent<CanvasGroup>();
            scopeOverlay.HipReticle.blocksRaycasts = false;
            var hm = Rt("Hit", cv, C, C, Vector2.zero, new Vector2(40, 40)); hitMarker = hm.gameObject; hitBars = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var r = Rt("b" + i, hm, C, C, Vector2.zero, new Vector2(34, 4));
                r.localRotation = Quaternion.Euler(0, 0, i == 0 ? 45 : -45); hitBars[i] = Img(r, Color.white);
            }
            hitMarker.SetActive(false);
            edgeMask = MakeEdgeMask();
            vignette = Img(Stretch("Vignette", cv), Color.clear, edgeMask);
            vignette.enabled = false;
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
            mapDisk=MakeCircle(true);
            Img(miniMapRoot,new Color32(43,31,22,255),mapDisk,true);
            var brass=Rt("Brass",miniMapRoot,Vector2.zero,Vector2.one,Vector2.zero,Vector2.one*-4);
            Img(brass,new Color32(93,208,238,255),mapDisk);
            var inset = Rt("MapInset", miniMapRoot, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-12f, -12f));
            Img(inset,new Color32(63,86,85,255),mapDisk);
            inset.gameObject.AddComponent<Mask>().showMaskGraphic=true;

            // World-space island map layer: it moves and rotates beneath the fixed player marker.
            miniMapWorld = Rt("MiniMapWorld", inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(1600f, 1600f));
            float roadScale = MiniScale;
            mapArrow = MapSymbol(true);
            zoneLine = MapSymbol(false);
            miniRelief = ReliefLayer(miniMapWorld, 4000f*roadScale);
            AddAtlasRoads(miniMapWorld, roadScale);

            var districtMarkers=HeadlandRoutes.Towns;
            for(int i=0;i<districtMarkers.Length;i++)
            {
                var marker=Rt("MiniMapDistrict"+i,miniMapWorld,new Vector2(.5f,.5f),new Vector2(.5f,.5f),
                    districtMarkers[i]*roadScale,new Vector2(12,12));
                Img(marker,new Color(.98f,.78f,.32f,.95f),circle,false);
            }
            // Fixed POI markers share the same world coordinates as the large test-field map.
            AddFootprints(miniMapWorld, roadScale);
            smallZone = Rt("Zone", miniMapWorld,MapCenter,MapCenter,new Vector2(0,-10f*roadScale),Vector2.zero);
            Img(smallZone,Color.white,zoneLine);
            for (int i=0;i<miniVehicles.Length;i++)
            {
                var dot = Rt("Transport", miniMapWorld,MapCenter,MapCenter,Vector2.zero,Vector2.one*7f);
                Img(dot,TrainingCar.IsBoatSlot(i) ? Color.cyan : Color.yellow,circle);
                miniVehicles[i] = dot;
            }
            miniMapPlayer = Rt("MiniMapPlayer", inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(16, 16));
            Img(miniMapPlayer, Color.white, mapArrow).gameObject.AddComponent<Outline>().effectColor=Color.black;
            string[] compass={"N","E","S","W"};
            for(int i=0;i<4;i++)
            {
                var badge=Rt("Bearing",miniMapRoot,MapCenter,MapCenter,Vector2.zero,Vector2.one*21f);
                Img(badge,new Color32(39,29,22,244),mapDisk);
                Txt(Rt("Cardinal",badge,MapCenter,MapCenter,Vector2.zero,Vector2.one*22f),
                    compass[i],15,new Color32(252,230,181,255)).raycastTarget=false;
                bearings[i]=badge;
            }
            for (int i = 0; i < miniMapEnemyDots.Length; i++)
            {
                var dot = Rt("MiniEnemy" + i, inset, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(7, 7));
                Img(dot, new Color(1f, .22f, .16f, 1f), circle);
                miniMapEnemyDots[i] = dot; dot.gameObject.SetActive(false);
            }
        }

        void UpdateMiniMap()
        {
            if (miniMapRoot == null || pc == null || (flight && !boardingHud && (scanSource == null || !scanSource.Flying))) return;
            Vector3 origin = pc.transform.position;
            float heading = boardingHud ? rig.yaw : pc.transform.eulerAngles.y;
            for(int i=0;i<4;i++)
            {
                float angle=(90f*i-heading)*Mathf.Deg2Rad;
                bearings[i].anchoredPosition=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*miniMapRoot.rect.width*.477f;
            }
            float scale = MiniScale;
            Vector3 rotatedOrigin = Quaternion.Euler(0f, 0f, heading) *
                new Vector3(origin.x * scale, origin.z * scale, 0f);
            miniMapWorld.anchoredPosition = new Vector2(-rotatedOrigin.x, -rotatedOrigin.y);
            miniMapWorld.localRotation = Quaternion.Euler(0f, 0f, heading);
            // The map rotates underneath the fixed forward marker.
            float zone = Net.NetLobby.ZoneRadius;
            if (smallZone.gameObject.activeSelf != (zone > 0f)) smallZone.gameObject.SetActive(zone > 0f);
            if (zone > 0f) smallZone.sizeDelta = Vector2.one * (zone * 2f * MiniScale);
            for (int i=0;i<miniVehicles.Length;i++) PositionVehicle(miniVehicles[i], i, MiniScale);
            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < miniMapEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead) continue;
                bool teammate = Net.NetLobby.InRoom && enemy.TryGetComponent<Net.RemotePlayer>(out var peer) &&
                    Net.NetLobby.IsTeammate(peer.ClientId);
                if (!teammate && !enemy.IsRevealedToPlayer) continue;
                Vector3 rel = Quaternion.Euler(0, -heading, 0) * (enemy.transform.position - origin);
                if (rel.x * rel.x + rel.z * rel.z > 225f * 225f) continue;
                miniMapEnemyDots[shown].anchoredPosition = new Vector2(rel.x, rel.z) * MiniScale;
                miniMapEnemyDots[shown].GetComponent<Image>().color = teammate ? new Color(.2f,1f,.62f) : new Color(1f,.22f,.16f);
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

            var clip = Rt("MapViewport",panel,MapCenter,MapCenter,new Vector2(0,-5),Vector2.one*CurrentMapPixels);
            clip.gameObject.AddComponent<RectMask2D>();
            islandMapFrame = Rt("IslandMapSurface", clip,MapCenter,MapCenter,Vector2.zero,Vector2.one*CurrentMapPixels);
            Img(islandMapFrame, new Color(.035f,.16f,.24f,1f), null, true);
            mapZoom = islandMapFrame.gameObject.AddComponent<MapPanZoom>();
            fullRelief = ReliefLayer(islandMapFrame, CurrentMapPixels);
            StartCoroutine(DrawRelief());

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
            AddAtlasRoads(islandMapFrame, mapScale);
            AddFootprints(islandMapFrame, mapScale);
            string[] towns={"المدينة","المطار","الميناء","القاعدة العسكرية","القرية الشرقية","القرية الغربية","المنطقة الصناعية"};
            for(int i=0;i<towns.Length;i++)
            {
                Vector2 centre=HeadlandRoutes.Towns[i];
                AddMapDistrict(towns[i],centre.x,centre.y);
            }
            AddMapDistrict("التدريب",0f,0f);

            zoneRing = Rt("SafeZone", islandMapFrame, new Vector2(.5f, .5f),
                new Vector2(.5f, .5f), WorldToMap(0f, -10f), Vector2.zero);
            Img(zoneRing, Color.white, zoneLine, false);
            for (int i = 0; i < vehicleDots.Length; i++)
                vehicleDots[i] = CreateMapDot("Vehicle" + i, TrainingCar.IsBoatSlot(i) ? Color.cyan : Color.yellow, 10f);
            jetMarker=CreateMapDot("YF23",new Color(.94f,.58f,1f),13f);
            Txt(Rt("JetLabel",jetMarker,MapCenter,MapCenter,new Vector2(0,17),new Vector2(72,21)),
                "YF-23",15,Color.white).raycastTarget=false;
            islandMapPlayer = CreateMapDot("MapPlayerMarker", new Color(.2f, 1f, .72f, 1f), 18f);
            islandMapPlayer.GetComponent<Image>().sprite = mapArrow;
            for (int i = 0; i < islandMapEnemyDots.Length; i++)
                islandMapEnemyDots[i] = CreateMapDot("MapEnemy" + i, new Color(1f, .22f, .16f, 1f), 11f);

            Txt(Rt("MapLegend", panel, new Vector2(.5f, 0f), new Vector2(.5f, 0f),
                new Vector2(0, 48), new Vector2(680, 38)),
                "الأصفر سيارات   •   السماوي قوارب   •   الأحمر عدو   •   الأخضر زميل", 19, Color.white);
            BuildTeamLocationUi(panel);
            islandMapPanel.SetActive(false);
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
            rt.anchoredPosition += Vector2.up * 21f;
            var text = Txt(rt, label, 16, Color.white);
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f,0f,0f,.95f);
            shadow.effectDistance = new Vector2(1,-1);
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
            if (!open) { choosingMapNote=false; CloseFleetMap(); }
            islandMapPanel.SetActive(open);
            SetCarrierArtworkVisible(open && navalMap);
            if (open) { mapZoom.ResetView(); UpdateIslandMap(); UpdateTeamLocationUi(); }
        }

        void UpdateIslandMap()
        {
            if (islandMapFrame == null || pc == null) return;
            Vector3 player = pc.transform.position;
            float radius = WarZone.Net.NetLobby.ZoneRadius;
            if (zoneRing.gameObject.activeSelf != (radius > 0f)) zoneRing.gameObject.SetActive(radius > 0f);
            if (radius > 0f) zoneRing.sizeDelta = Vector2.one * (2f * radius * mapScaleForRoad());
            for (int i = 0; i < vehicleDots.Length; i++)
                PositionVehicle(vehicleDots[i], i, mapScaleForRoad());
            bool showJet=Net.NetLobby.JetMarker(out Vector3 jetPoint);
            jetMarker.gameObject.SetActive(showJet);
            if (showJet) jetMarker.anchoredPosition=WorldToMap(jetPoint.x,jetPoint.z);
            islandMapPlayer.anchoredPosition = WorldToMap(player.x, player.z);
            islandMapPlayer.localRotation = Quaternion.Euler(0f, 0f, -pc.transform.eulerAngles.y);

            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < islandMapEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead) continue;
                bool teammate = Net.NetLobby.InRoom && enemy.TryGetComponent<Net.RemotePlayer>(out var peer) &&
                    Net.NetLobby.IsTeammate(peer.ClientId);
                if (!teammate && !enemy.IsRevealedToPlayer) continue;
                Vector3 pos = enemy.transform.position;
                if (!teammate && (pos - player).sqrMagnitude > RadarRange * RadarRange &&
                    (scanSource == null || !scanSource.HasContact(enemy))) continue;
                islandMapEnemyDots[shown].anchoredPosition = WorldToMap(pos.x, pos.z);
                islandMapEnemyDots[shown].GetComponent<Image>().color=teammate ? new Color(.2f,1f,.62f) : new Color(1f,.22f,.16f);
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
            float heading = boardingHud ? rig.yaw : pc.transform.eulerAngles.y;
            // تبقى حركة اللاعب للأعلى بينما يدور مؤشر الشمال مع اتجاه الخريطة.
            if (radarNorth != null) radarNorth.localRotation = Quaternion.Euler(0f, 0f, heading);
            Quaternion mapRotation = Quaternion.Euler(0f, -heading, 0f);
            int shown = 0;
            var enemies = EnemyAI.All;
            for (int i = 0; i < enemies.Count && shown < radarEnemyDots.Length; i++)
            {
                EnemyAI enemy = enemies[i];
                if (enemy == null || enemy.IsDead) continue;
                bool teammate = Net.NetLobby.InRoom && enemy.TryGetComponent<Net.RemotePlayer>(out var peer) &&
                    Net.NetLobby.IsTeammate(peer.ClientId);
                if (!teammate && !enemy.IsRevealedToPlayer) continue;

                Vector3 relative = enemy.transform.position - origin;
                relative = mapRotation * relative;
                Vector2 point = new Vector2(relative.x, relative.z) * (68f / RadarRange);
                if (point.sqrMagnitude > 68f * 68f) continue;

                radarEnemyDots[shown].anchoredPosition = point;
                radarEnemyDots[shown].GetComponent<Image>().color = teammate ? new Color(.2f,1f,.62f) : new Color(1f,.2f,.16f,.95f);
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
        RectTransform settingsPage;

        RawImage settingsIsland;

        void FitSettingsPage()
        {
            var canvasRect = ((RectTransform)cv).rect;
            var area = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0 || area.width <= 0 || area.height <= 0) return;
            float sx = canvasRect.width / Screen.width;
            float sy = canvasRect.height / Screen.height;
            settingsPage.anchoredPosition = new Vector2(area.center.x * sx - canvasRect.width * .5f,
                area.center.y * sy - canvasRect.height * .5f);
            settingsPage.localScale = Vector3.one * Mathf.Min(area.width * sx / 1536f, area.height * sy / 709f);
        }

        static void MarkChoice(Image plate,bool selected)
        {
            if(!plate) return;
            plate.transform.GetChild(0).gameObject.SetActive(!selected);
            plate.transform.GetChild(1).gameObject.SetActive(selected);
            plate.transform.GetChild(2).GetComponent<Text>().color=selected?GoldEdge:Color.white;
        }

        Image Choice(string label,float x,float y,float width,Action click)
        {
            var plate=MenuHit(settingsPage,label,x,y,width,52,click);
            for(int k=0;k<2;k++)
            {
                var row=Stretch(k==0?"Idle":"Chosen",plate.transform);
                Img(row,k==0?new Color(.06f,.12f,.17f):new Color(.06f,.26f,.34f),icePanel);
                if(!settingsArt) continue;
                // Sample left, middle and right strips without any baked label.
                float left=k==0?455:933;
                for(int part=0;part<3;part++)
                {
                    float w=part==1?width-30:15;
                    var piece=AtlasPart(row,settingsArt,left+(part==2?132:part==1?15:0),345,part==1?5:15,53);
                    piece.rectTransform.anchoredPosition=new Vector2((part-1)*(width-15)*.5f,0);
                    piece.rectTransform.sizeDelta=new Vector2(w,52);
                }
                if(k==1) Img(Rt("Gold",row,MapCenter,MapCenter,new Vector2(0,-20),new Vector2(64,3)),GoldEdge);
            }
            Txt(Stretch("Label",plate.transform),label,23,Color.white);
            return plate;
        }

        void BuildPause()
        {
            var still = Stretch("SettingsIsland",cv);
            still.SetAsFirstSibling();
            settingsIsland = still.gameObject.AddComponent<RawImage>();
            settingsIsland.raycastTarget = false;
            settingsIsland.texture = Resources.Load<Texture2D>("MenuArt/IslandDrop");
            if (settingsIsland.texture)
            {
                var fit = still.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectRatio = (float)settingsIsland.texture.width / settingsIsland.texture.height;
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            }
            else settingsIsland.color = new Color(.015f,.04f,.067f);
            still.gameObject.SetActive(false);
            pausePanel=Stretch("Pause",cv).gameObject;
            Img((RectTransform)pausePanel.transform,new Color(.015f,.04f,.067f,.24f),null,true);
            settingsPage=Rt("SettingsPage",pausePanel.transform,MapCenter,MapCenter,Vector2.zero,new Vector2(1536,709));
            var p=settingsPage;
            settingsArt=Resources.Load<Texture2D>("MenuArt/Settings");
            if(settingsArt)
            {
                AtlasPart(p,settingsArt,211,125,258,56);
                AtlasPart(p,settingsArt,489,528,559,74);
            }
            var custom=MenuHit(p,"Customize",340,153,258,56,EditControls);
            var outfits=MenuHit(p,"Wardrobe",768,565,559,74,ShowWardrobe);
            if(!settingsArt)
            {
                Txt(Stretch("Label",custom.transform),"تخصيص الأزرار",22,Color.white);
                Txt(Stretch("Label",outfits.transform),"البدلات والصور",24,GoldEdge);
            }
            Txt(Rt("Title",p,MapCenter,MapCenter,MenuPos(768,69),new Vector2(460,56)),"الإعدادات",41,BlueEdge);
            Img(Rt("Underline",p,MapCenter,MapCenter,MenuPos(768,94),new Vector2(258,2)),BlueEdge);
            var optics=Rt("Optics",p,MapCenter,MapCenter,new Vector2(422,0),new Vector2(294,709));
            MakeSlider(optics, "النقطة الحمراء", 177.5f, .4f, 2f, rig.reflexSensitivity,
                v => { rig.reflexSensitivity = v; PlayerPrefs.SetFloat("adsReflex", v); });
            MakeSlider(optics, "منظار 4x", 111.5f, .4f, 2f, rig.mediumSensitivity,
                v => { rig.mediumSensitivity = v; PlayerPrefs.SetFloat("adsMedium", v); });
            MakeSlider(optics, "منظار 8x", 46.5f, .4f, 2f, rig.sniperSensitivity,
                v => { rig.sniperSensitivity = v; PlayerPrefs.SetFloat("adsSniper", v); });
            MakeSlider(optics, "هولو", -19.5f, .4f, 2f, rig.holoSensitivity,
                v => { rig.holoSensitivity = v; PlayerPrefs.SetFloat("adsHolo", v); });
            MakeSlider(optics, "التصويب العادي", -85.5f, .4f, 2f, rig.ironSensitivity,
                v => { rig.ironSensitivity = v; PlayerPrefs.SetFloat("adsIron", v); });
            if (SystemInfo.supportsGyroscope)
            {
                aimGyro = Input.gyro;
                gyroGain = Mathf.Clamp(PlayerPrefs.GetFloat("aimGyroGain", 0f), 0f, 3f);
                var gyroSettings = Rt("AimGyro", p, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                    new Vector2(-399, 39), new Vector2(294, 75));

                MakeSlider(gyroSettings, "جيروسكوب التصويب (صفر للإيقاف)", 0, 0f, 3f, gyroGain,
                    value => { gyroGain = value; PlayerPrefs.SetFloat("aimGyroGain", value); });
            }
            MakeSlider(p, "حساسية الكاميرا", 201.5f, .3f, 2.5f, CameraRig.Sens, v => CameraRig.Sens = v);
            MakeSlider(p, "مجال الرؤية", 108.5f, 60f, 100f, rig.baseFov, v => { rig.SetBaseFov(v); PlayerPrefs.SetFloat("fov", rig.baseFov); });
            qualityTitle=Txt(Rt("QL",p,MapCenter,MapCenter,MenuPos(768,322),new Vector2(720,36)),"جودة الرسومات",24,Color.white);
            var names=QualityLabels;
            qImgs=new Image[4];
            for(int i=0;i<4;i++)
            {
                int k=i;
                qImgs[i]=Choice(names[i],528+160*i,371,146,()=>SetQuality(k));
            }
            fpsTitle = Txt(Rt("FPS",p,MapCenter,MapCenter,MenuPos(768,438),new Vector2(460,36)),"معدل الإطارات",24,Color.white);
            fpsImgAuto=Choice("تلقائي",608,486,132,()=>SetFps(0));
            fpsImg30=Choice("30",768,486,132,()=>SetFps(30));
            fpsImg60=Choice("60",928,486,132,()=>SetFps(60));
            var resume=Choice("استئناف",380,660,148,()=>SetPause(false));
            var restart=Choice("إعادة اللعبة",1156,660,148,()=>{ SetPause(false); Respawn(); });
            var developer = Choice("DEV",768,660,148,() => { SetPause(false); diagnostics.Show(); });
            MarkChoice(developer,false);
            MarkChoice(resume,false);
            MarkChoice(restart,false);
            RefreshOutfitButtons();
            pausePanel.SetActive(false);
        }

        void SetOutfitSelection(int outfitId)
        {
            if (rig == null || rig.body == null) return;
            int old=rig.body.CurrentOutfit;
            rig.body.SetOutfit(outfitId);
            if (old!=rig.body.CurrentOutfit) Fx.OutfitChange(pc.transform.position,rig.body.CurrentOutfit);
            RefreshOutfitButtons();
        }

        void RefreshOutfitButtons()
        {
            if (outfitImgs == null) return;
            int selected = rig != null && rig.body != null ? rig.body.CurrentOutfit : PlayerPrefs.GetInt("soldier_outfit", 0);
            int index = System.Array.IndexOf(OutfitIds, SoldierModel.NormalizeOutfit(selected));
            if (wardrobeTitle != null && index >= 0) SetT(wardrobeTitle, "الزي المختار  •  " + OutfitTitles[index]);
            for (int i = 0; i < outfitImgs.Length; i++)
                if (outfitImgs[i] != null)
                    selectedCards[i].SetActive(index==i);
        }

        // A single reusable border leaves the reticle and world centre unobstructed.
        Sprite edgeMask;
        static Sprite MakeEdgeMask()
        {
            const int w=160,h=90;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            var pixels=new Color32[w*h];
            for (int y=0;y<h;y++)
                for (int x=0;x<w;x++)
                {
                    float u=2*(x+.5f)/w-1, v=2*(y+.5f)/h-1;
                    float d=u*u*u*u+v*v*v*v;
                    float alpha=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.055f,1.2f,d));
                    pixels[y*w+x]=new Color32(255,255,255,(byte)(255*alpha));
                }
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }

        void BuildDead()
        {
            deadPanel = Stretch("Dead", cv).gameObject;
            Img(deadPanel.GetComponent<RectTransform>(), new Color(.014f,.038f,.061f,.74f), null, true);
            Img(Stretch("Edge",deadPanel.transform),new Color(.45f,.058f,.021f,.55f),edgeMask);
            var c = new Vector2(.5f, .5f); Image tmp;
            Img(Rt("Rule",deadPanel.transform,c,c,new Vector2(0,9),new Vector2(420,3)),GoldEdge);
            Txt(Rt("T", deadPanel.transform, c, c, new Vector2(0, 100), new Vector2(800, 120)), "لقد قُتلت", 100, Color.white);
            PBtn(deadPanel.transform, "إعادة المحاولة", new Vector2(0, -80), new Vector2(420, 90), Respawn, out tmp);
            deadPanel.SetActive(false);
        }

        void CancelGameplayInput()
        {
            CancelThrow();
            lookGesture.Cancel();
            gameplay.GetComponentsInChildren<TouchButton>(true, heldButtons);
            foreach (var button in heldButtons) button.CancelForMenu();
            heldButtons.Clear();
            if (pc && pc.joystick) pc.joystick.ResetInput();
            if (rig) rig.CancelLook();
            leftFireHeld = rightFireHeld = false;
            if (ws) ws.PressFire(false);
        }

        void SetPause(bool on)
        {
            if (on) { EndStrikeView(); CancelGameplayInput(); ReleaseGyro(); }
            // The crate prompt uses raw input and IMGUI outside the HUD canvas.
            // Static network state still applies while the local prompt is paused.
            if (on && !suspendedCratePrompt && pc && pc.transform.parent)
            {
                var crates = pc.transform.parent.GetComponentInChildren<WeaponCrates>();
                if (crates && crates.enabled) { suspendedCratePrompt = crates; crates.enabled = false; }
            }
            if (!on && suspendedCratePrompt)
            {
                suspendedCratePrompt.enabled = true;
                suspendedCratePrompt = null;
            }
            gameplay.alpha = on ? 0f : 1f;
            gameplay.blocksRaycasts = gameplay.interactable = !on;
            if (pausePanel.activeSelf!=on) Sfx.Play2D(on ? "open" : "close",.31f);
            if (layoutPanel != null) Destroy(layoutPanel.gameObject);
            leftFireHeld = rightFireHeld = false;
            if (!on && wardrobe) wardrobe.SetActive(false);
            if (on) FitSettingsPage();
            settingsIsland.gameObject.SetActive(on);
            pausePanel.SetActive(on); Time.timeScale = on && !Net.NetLobby.InRoom ? 0f : 1f; ws.PressFire(false);
            if (on) { SetQuality(PlayerPrefs.GetInt("q", 3), false); SetFps(PlayerPrefs.GetInt("fps", 0), false); }
        }

        void ApplySettings() { SetQuality(PlayerPrefs.GetInt("q", 3), true); SetFps(PlayerPrefs.GetInt("fps", 0), true); }

        Text qualityTitle, fpsTitle;
        int shownCap = -1, shownHz = -1;
        static readonly string[] QualityLabels={"منخفضة","متوسطة","عالية","فائقة"};
        int displayedQuality=-1;
        void RefreshQualityTitle()
        {
            int cap = AdaptiveGraphics.TargetFps;
            if (shownCap != cap || shownHz != AdaptiveGraphics.RefreshHz)
            {
                shownCap = cap;
                shownHz = AdaptiveGraphics.RefreshHz;
                SetFps(PlayerPrefs.GetInt("fps",0),false);
                SetT(fpsTitle,"حد الإطارات الفعلي • " + cap);
            }
            int level=Mathf.Clamp(AdaptiveGraphics.ActiveQuality,0,3);
            int requested = AdaptiveGraphics.RequestedQuality;
            int key = requested*4 + level;
            if (!qualityTitle || key==displayedQuality) return;
            displayedQuality=key;
            if (requested != level)
            {
                string reason = level < Mathf.Min(requested, AdaptiveGraphics.HardwareCeiling)
                    ? "تكيّف الأداء" : "حد الجهاز";
                SetT(qualityTitle,"المطلوبة • "+QualityLabels[requested]+"    الفعلية • "+QualityLabels[level]+"    "+reason);
                return;
            }
            SetT(qualityTitle,"جودة الرسومات الحالية • "+QualityLabels[level]);
        }

        void SetQuality(int i, bool apply = true)
        {
            i = Mathf.Clamp(i, 0, 3);
            if (apply) PlayerPrefs.SetInt("q", i);
            for (int k = 0; k < 4; k++) if (qImgs != null && qImgs[k] != null) MarkChoice(qImgs[k], k == i);
            if (!apply) return;
            AdaptiveGraphics.SetUserQuality(i);
        }

        void SetFps(int v, bool apply = true)
        {
            int hz = AdaptiveGraphics.RefreshHz;
            bool allow30 = AdaptiveGraphics.Supports(hz, 30);
            bool allow60 = AdaptiveGraphics.Supports(hz, 60);
            if (fpsImg30) fpsImg30.gameObject.SetActive(allow30);
            if (fpsImg60) fpsImg60.gameObject.SetActive(allow60);
            if (v != 30 && v != 60) v = 0;
            if (apply) PlayerPrefs.SetInt("fps", v);
            // An unavailable manual choice stays saved. Show its effective cap above.
            if (fpsImg30 && v == 30) fpsImg30.gameObject.SetActive(true);
            if (fpsImg60 && v == 60) fpsImg60.gameObject.SetActive(true);
            if (fpsImgAuto != null) MarkChoice(fpsImgAuto, v == 0);
            if (fpsImg30 != null) MarkChoice(fpsImg30, v == 30);
            if (fpsImg60 != null) MarkChoice(fpsImg60, v == 60);
            if (apply) AdaptiveGraphics.SetTargetFps(v);
        }

        void Respawn()
        {
            if (WarZone.Net.NetLobby.BlockRespawn) { WarZone.Net.NetLobby.Toast("انتظر حتى تنتهي الجولة", 3f); return; }
            if (!WarZone.Net.NetLobby.InRoom) WeaponCrates.ResetAll();
            RespawnNow();
        }

        IslandTerrainStreamer spawnTerrain;
        ForestField spawnForest;
        bool SpawnReady(Vector3 p) =>
            (!spawnTerrain || spawnTerrain.SupportsSpawn(p)) && (!spawnForest || spawnForest.SupportsSpawn(p));

        internal void StopRemoteControl()
        {
            Net.NetLobby.StopPassengerView();
            EndStrikeView();
            if (miniDrones) miniDrones.StopControl();
            if (scanSource) scanSource.StopControl();
        }

        public void RespawnNow()
        {
            StopRemoteControl();
#if UNITY_EDITOR || WZ_REVIEW
            IslandReview.BeginRespawn();
#endif
            if (SettingsOpen) SetPause(false);
            CancelGameplayInput();
            doses=1;
            if(medicineCount) SetT(medicineCount,doses.ToString());
            if (grenade != null) grenade.ResetRound();
            if (bag != null) bag.SetActive(false);
            deadPanel.SetActive(false); pc.enabled = true; ws.enabled = true;
            tracksHealth=false; dmgT=recoveryPulse=0f;
            if (vignette) vignette.enabled=false;
            hp.Init(100f, 50f); ws.ResetAmmo(); if (miniDrones != null) miniDrones.ResetCharges(); pc.Teleport(spawn);
            spawnTerrain = pc.GetComponentInParent<IslandTerrainStreamer>();
            spawnForest = pc.GetComponentInParent<ForestField>();
            pc.RespawnReady = SpawnReady;
            rig.ResetFraming(); rig.yaw = 0; rig.pitch = 0;
        }

        // ---------- أحداث ----------
        // A shot changes ammo, not the optic, icon, name, progression or slot ownership.
        void RefreshSpentAmmo()
        {
            RefreshBag();
            var current = ws.Current;
            if (current == null || current.s == null || Arsenal.Blade(current.s.series)) return;
            var label = current.s.model == "wz_pistol" ? pisAmmo : priAmmo;
            if (label) label.text = current.mag + " / " + current.reserve;
        }

        string shownGunIcon;
        void RefreshWeapon()
        {
            RefreshBag();
            var c = ws.Current; if (c == null || c.s == null) return;
            int reticleStyle = string.IsNullOrEmpty(c.s.id) ? -1 :
                PlayerPrefs.GetInt("reticle_style_" + c.s.id, -1);
            if (scopeOverlay != null) scopeOverlay.SetReticleStyle(reticleStyle);
            RefreshReticleButtons(reticleStyle);
            SetT(nameTxt, c.s.nameAr);
            bool sidearm=c.s.model=="wz_pistol";
            rifleSlot.sprite=Ref(sidearm ? "s_main" : "slotGold");
            pistolSlot.sprite=Ref(sidearm ? "slotGold" : "s_pistol");
            var primary = c;
            if (c.s.model == "wz_pistol")
                for (int i = 0; i < ws.slots.Length; i++)
                    if (ws.Available(i) && ws.slots[i].s.model != "wz_pistol") { primary = ws.slots[i]; break; }
            priIcon.enabled = primary.s.model != "wz_pistol";
            priAmmo.text = Arsenal.Blade(primary.s.series) ? "∞" : !priIcon.enabled ? "–" : primary.mag + " / " + primary.reserve;
            for (int i = 0; i < ws.slots.Length; i++)
                if (ws.slots[i]?.s != null && ws.slots[i].s.model == "wz_pistol") pisAmmo.text = ws.slots[i].mag + " / " + ws.slots[i].reserve;
            string gunIcon = primary.s.series >= 0 ? primary.s.id : GunIcon(primary.s.model);
            if (shownGunIcon != gunIcon || !priIcon.sprite)
            {
                shownGunIcon = gunIcon;
                if (primary.s.series >= 0)
                {
                    priIcon.sprite = CollectionIcon(primary.s.series);
                }
                else
                {
                    var gunTex = Resources.Load<Texture2D>("HUD_ICONS/" + gunIcon);
                    if (gunIcon == "gun_rifle" || gunTex == null) priIcon.sprite = Ref("w_rifle");
                    else
                    {
                        Sprite gunSprite;
                        if (!refSprites.TryGetValue(gunIcon, out gunSprite))
                            refSprites[gunIcon] = gunSprite = Sprite.Create(gunTex, new Rect(0, gunTex.height * .2f, gunTex.width, gunTex.height * .6f), new Vector2(.5f, .5f));
                        priIcon.sprite = gunSprite;
                    }
                }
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

        float previousArmor, recoveryPulse, injury;
        bool armorBreak;

        void TickHealthFeedback(float dt)
        {
            if (dmgT <= 0 && recoveryPulse <= 0) return;
            dmgT = Mathf.MoveTowards(dmgT,0,dt*1.65f);
            recoveryPulse = Mathf.MoveTowards(recoveryPulse,0,dt*1.48f);
            vignette.enabled = dmgT > 0 || recoveryPulse > 0;
            if (!vignette.enabled) return;
            float shield = armorBreak ? Mathf.InverseLerp(.68f,1f,dmgT) : 0;
            var red = new Color(.84f,.074f,.031f,injury*dmgT*dmgT);
            var blue = new Color(.27f,.77f,1f,.68f);
            vignette.color = dmgT > 0 ? Color.Lerp(red,blue,shield) :
                new Color(.11f,.84f,.61f,Mathf.Sin(recoveryPulse*Mathf.PI)*.36f);
        }
        bool tracksHealth;
        void OnHealth(Health h)
        {
            RefreshBag();
            if (tracksHealth && h.health<lastHp)
            {
                dmgT=1f;
                recoveryPulse=0;
                injury=Mathf.Lerp(.37f,.85f,Mathf.Clamp01((lastHp-h.health)/42f));
                armorBreak=previousArmor>0 && h.armor<=0f;
                if (armorBreak) Sfx.Play2D("shield",.55f);
            }
            else if (tracksHealth && lastHp>0 && h.health>lastHp && h.armor<=previousArmor)
            {
                recoveryPulse=1f;
                Sfx.Play2D("heal",.46f);
            }
            previousArmor=h.armor;
            tracksHealth=true;
            lastHp = h.health;
            healthFill.anchorMax = new Vector2(Mathf.Clamp01(h.health / h.maxHealth), 1);
            armorFill.anchorMax = new Vector2(h.maxArmor > 0 ? Mathf.Clamp01(h.armor / h.maxArmor) : 0, 1);
            SetT(healthTxt, Mathf.CeilToInt(h.health).ToString());
            hpBarFill.anchorMax = new Vector2(Mathf.Clamp01(h.health / h.maxHealth), 1);
            SetT(armorTxt, Mathf.CeilToInt(h.armor).ToString());
        }

        void OnHit(bool kill)
        {
            hitT = .25f; hitCol = kill ? new Color(1, .2f, .2f) : Color.white; hitMarker.SetActive(true);
            foreach (var b in hitBars) b.color = hitCol;
        }

        void OnDied(Health h, GameObject src)
        {
            StopRemoteControl();
            if (TrainingCar.Instance != null) TrainingCar.Instance.Leave(true);
            if (SettingsOpen) SetPause(false);
            CancelGameplayInput();
            if (bag != null) bag.SetActive(false);
            if (animalPanel) animalPanel.SetActive(false);
            Sfx.Play2D("end",.38f);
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
            if(throwPanel && throwPanel.activeSelf && (!CanUseGroundButton() || !grenade || !grenade.Previewing || ws.TriggerActive)) CancelThrow();
            if(grenadeMenu && grenadeMenu.activeSelf && !CanUseGroundButton()) grenadeMenu.SetActive(false);
            if(aircraftMenu && aircraftMenu.activeSelf && !CanUseGroundButton()) aircraftMenu.SetActive(false);
            UpdateFleet();
            if (SettingsOpen) RefreshQualityTitle();
            var parkedJet = JetFlight.Instance;
            bool offerJet = parkedJet && parkedJet.CanOfferSeat && !ws.Aiming && CanUseGroundButton();
            if (jetPrompt.activeSelf != offerJet) jetPrompt.SetActive(offerJet);
            if (flight && flightActor) wake.Sample(flightActor.position,wakeMode);
            if (collectionPanel && collectionPanel.gameObject.activeSelf && !CanPickWeapon()) CloseCollection();
            if (dancePanel && dancePanel.gameObject.activeSelf && (hp.IsDead || pc.Dropping || Time.timeScale == 0f)) dancePanel.gameObject.SetActive(false);
            if (boardingHud != pc.OnTransport)
            {
                boardingHud=pc.OnTransport;
                SetFlight(boardingHud);
                jumpFromPlane.SetActive(boardingHud);
                if (boardingHud) islandButton.gameObject.SetActive(true);
            }
            if (switchAircraft && switchAircraft.activeSelf != pc.CanSwitchAircraft)
                switchAircraft.SetActive(pc.CanSwitchAircraft);
            CheckPowers();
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
            // ScopeOverlay crossfades the hip reticle against the current frame's lens.
            bool showCross = !SettingsOpen && !flight && !rig.Viewing;
            if (crossRoot.activeSelf != showCross) crossRoot.SetActive(showCross);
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
            if (mapTick) { UpdateMiniMap(); UpdateTeamLocationUi(); }
            if (radarRoot != null)
            {
                bool showMap = !flight && (islandMapPanel == null || !islandMapPanel.activeSelf);
                if (radarRoot.gameObject.activeSelf != showMap) radarRoot.gameObject.SetActive(showMap);
                if (showMap && mapTick) UpdateRadar();
            }

            if (hitT > 0f) { hitT -= dt; if (hitT <= 0f) hitMarker.SetActive(false); }
            TickHealthFeedback(dt);
            msgTxt.enabled = ws.Reloading;
            if (miniDrones != null)
            {
                int droneKey = miniDrones.Charges * 100 + miniDrones.MaxCharges;
                if (droneKey != lastDroneKey)
                {
                    lastDroneKey = droneKey;
                    if (droneCount != null) droneCount.text = miniDrones.Charges.ToString();
                }
            }

            Color on = new Color(.2f, 1f, .55f, 1f);
            sprintImg.color = pc.sprinting ? on : Color.clear;
            crouchImg.color = pc.stance == Stance.Crouch ? on : Color.clear;
            proneImg.color = pc.stance == Stance.Prone ? on : Color.clear;
            aimImg.color = ws.Aiming ? on : Color.clear;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (animalPanel && animalPanel.activeSelf)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) animalPanel.SetActive(false);
                return;
            }
            if (riflePanel && riflePanel.activeInHierarchy)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) CloseRifles();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F)) ws.PressFire(true);
            if (Input.GetKeyUp(KeyCode.F)) ws.PressFire(false);
            if (Input.GetKeyDown(KeyCode.R)) ws.Reload();
            if (Input.GetKeyDown(KeyCode.Q)) ws.ToggleAim();
            if (Input.GetKeyDown(KeyCode.V)) rig.ToggleView();
            if (Input.GetKeyDown(KeyCode.Escape)) { if (wardrobe && wardrobe.activeSelf) wardrobe.SetActive(false); else if (bag != null && bag.activeSelf) bag.SetActive(false); else if (islandMapPanel != null && islandMapPanel.activeSelf) SetIslandMap(false); else SetPause(!pausePanel.activeSelf); }
            for (int i = 0; i < WeaponStats.StandardCount; i++)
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

        void OnDisable() { CancelThrow(); EndStrikeView(); lookGesture.Cancel(); ReleaseGyro(); }
        void OnApplicationFocus(bool focused)
        {
            if (!focused) { CancelThrow(); lookGesture.Cancel(); ReleaseGyro(); }
        }

        void OnDestroy()
        {
            if (suspendedCratePrompt) suspendedCratePrompt.enabled = true;
            if (edgeMask) { Destroy(edgeMask.texture); Destroy(edgeMask); }
            foreach (var icon in danceIcons) if (icon) Destroy(icon);
            if(mapDisk) { Destroy(mapDisk.texture); Destroy(mapDisk); }
            LockPowers();
            if (animal) Destroy(animal);
            FreeAtlas();
            ReleaseWardrobe();
            if (ws != null) { ws.AmmoSpent -= RefreshSpentAmmo; ws.Changed -= RefreshWeapon; ws.HitMarker -= OnHit; }
            if (hp != null) { hp.Changed -= OnHealth; hp.Died -= OnDied; }
            if (Instance == this) Instance = null;
        }

        void UpdateAimGyro()
        {
            if (aimGyro == null) return;
            if (gyroGain <= 0f || gyroPaused || !Application.isFocused || flight ||
                (pausePanel && pausePanel.activeSelf) ||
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
            rig.AddGyro(delta,gyroGain,Time.unscaledDeltaTime);
        }

        void OnApplicationPause(bool paused)
        {
            gyroPaused = paused;
            if (paused) { CancelThrow(); lookGesture.Cancel(); LockPowers(); ReleaseGyro(); PlayerPrefs.Save(); }
        }

        void OnApplicationQuit()
        {
            PlayerPrefs.Save();
        }
    }
}
