using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    /// طبقة المنظار: نقطة حمراء / هولوغرام / ACOG 4x / قناصة 8x.
    /// إطارات V5 من المجسمات الأصلية. كل العناصر raycastTarget=false
    /// حتى لا تعترض لمس الأزرار.
    [DefaultExecutionOrder(110)] // Read the current lens and weapon presentation.
    public class ScopeOverlay : MonoBehaviour
    {
        WeaponSystem ws;
        CameraRig rig;
        CanvasGroup group;
        internal CanvasGroup HipReticle;
        void SetOpacity(float value)
        {
            group.alpha = value;
            if (HipReticle) HipReticle.alpha = 1f - value;
        }

        void OnDisable()
        {
            if (HipReticle) HipReticle.alpha = 1f;
        }
        RectTransform root;

        // قناع المنظار (فتحة دائرية + أشرطة سوداء جانبية)
        RectTransform holeRt, leftBar, rightBar, upperBar, lowerBar;
        RectTransform pelletCircle;
        GameObject pistolSight, smgSight, launcherSight, pelletSight;
        string shownWeapon;
        float sightScale;
        GameObject maskSet, dotSet, holoSet, acogSet, sniperSet;
        RectTransform acogRoot, sniperRoot;
        GameObject customReticleSet;
        RectTransform customRoot, tintRt;
        Image tintImg;
        Font font;
        int selectedReticleStyle = -1;
        bool shownMasked;
        float glassRatio = .92f;   // قطر زجاج العدسة نسبةً لعرض صورة الإطار
        float lastFrac = -1f;
        public bool HasCustomReticle => selectedReticleStyle >= 0;

        // نسبة قطر الزجاج في صورة إطار العدسة (Resources/Reticles/scope_frame)
        const float FrameGlassRatio = .59f;

        Sprite holeSprite, dotSprite, ringSprite;
        readonly Sprite[] frames = new Sprite[Arsenal.Sights];
        Image bezel;
        float defaultRatio;
        int frameIndex = -1;
        bool compactHolo;
        Optic shown = Optic.Iron;
        float lastH = -1f;

        static readonly Color Black = new Color(0f, 0f, 0f, 1f);
        static readonly Color Red = new Color(1f, .12f, .08f, .95f);
        static readonly Color RedSoft = new Color(1f, .15f, .1f, .28f);
        static readonly Color Reticle = new Color(.02f, .02f, .02f, .95f);

        public static ScopeOverlay Create(Transform canvas, WeaponSystem w, CameraRig r)
        {
            var go = new GameObject("ScopeOverlay", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.SetAsFirstSibling(); // أزرار الواجهة تبقى فوق المنظار
            var so = go.AddComponent<ScopeOverlay>();
            so.Build(rt, w, r);
            return so;
        }

        // ------------------------------------------------------------ بناء
        void Build(RectTransform rt, WeaponSystem w, CameraRig r)
        {
            ws = w; rig = r; root = rt;
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;

            font = Resources.Load<Font>("Fonts/ArabicFont");
            Sprite frame = LoadFrame(Resources.Load<Texture2D>("Reticles/scope_frame"));
            if (frame != null) { holeSprite = frame; glassRatio = FrameGlassRatio; }
            else holeSprite = MakeHole(256);
            dotSprite = MakeDisc(64, 0f);
            ringSprite = MakeDisc(128, .88f);

            // --- القناع ---
            maskSet = Node("Mask", root, true);
            // صبغة المنظار الليلي/الحراري داخل زجاج العدسة (تحت الإطار)
            tintRt = Rt("Tint", maskSet.transform, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(900, 900));
            tintImg = Img(tintRt, Color.clear, MakeDisc(128, 0f));
            holeRt = Rt("Hole", maskSet.transform, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(1080, 1080));
            bezel = Img(holeRt, frame != null ? Color.white : Black, holeSprite);
            defaultRatio = glassRatio;
            leftBar = Rt("L", maskSet.transform, Vector2.zero, new Vector2(.5f, 1f), Vector2.zero, Vector2.zero);
            rightBar = Rt("R", maskSet.transform, new Vector2(.5f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            Img(leftBar, Black); Img(rightBar, Black);
            upperBar = Rt("Top",maskSet.transform,new Vector2(0,.5f),Vector2.one,Vector2.zero,Vector2.zero);
            lowerBar = Rt("Bottom",maskSet.transform,Vector2.zero,new Vector2(1,.5f),Vector2.zero,Vector2.zero);
            Img(upperBar, Black); Img(lowerBar, Black);
            BuildCloseSights();

            // --- نقطة حمراء ---
            dotSet = Node("RedDot", root);
            Img(Rt("Glow", dotSet.transform, C, C, Vector2.zero, new Vector2(21, 21)), RedSoft, dotSprite);
            Img(Rt("Dot", dotSet.transform, C, C, Vector2.zero, new Vector2(6, 6)), Red, dotSprite);

            // --- هولوغرام ---
            holoSet = Node("Holo", root);
            Img(Rt("Ring", holoSet.transform, C, C, Vector2.zero, new Vector2(150, 150)), Red, ringSprite);
            Img(Rt("Dot", holoSet.transform, C, C, Vector2.zero, new Vector2(5, 5)), Red, dotSprite);
            for (int i = 0; i < 4; i++)
            {
                bool vert = i < 2; float s = (i % 2 == 0 ? 1f : -1f);
                Img(Rt("Tick" + i, holoSet.transform, C, C,
                    vert ? new Vector2(0, s * 88f) : new Vector2(s * 88f, 0),
                    vert ? new Vector2(3, 16) : new Vector2(16, 3)), Red);
            }

            // --- ACOG 4x ---
            acogSet = Node("Acog", root);
            acogRoot = (RectTransform)acogSet.transform;
            BuildAcog(acogRoot);

            // --- قناصة 8x ---
            sniperSet = Node("Sniper", root);
            sniperRoot = (RectTransform)sniperSet.transform;
            BuildSniper(sniperRoot);

            customReticleSet = Node("CustomReticles", root);
            customRoot = (RectTransform)customReticleSet.transform;
            customReticleSet.SetActive(false);

            if (ws != null)
            {
                ws.Changed += RefreshFrame;
                RefreshFrame();
            }
            shown = Optic.Iron; shownMasked = false;
            ApplyReticleVisibility();
        }

        // Load only on equipment changes, including a new scope on the same gun.
        void RefreshFrame()
        {
            var stats = ws.Current?.s;
            if (stats != null && stats.GreenSight) PrepareGreenSight();
            ApplyTintedFrame(stats);
            if (IsTintedM4(stats)) { frameIndex = -1; return; }
            int next = stats != null && stats.series >= 0 && stats.sight >= 0 &&
                stats.sight < Arsenal.Sights && Arsenal.Zoom(stats.sight) > 1 ? stats.sight : -1;
            bool compact = false;
            if (compact != compactHolo) { compactHolo = compact; sightScale = -1f; }
            if (next == frameIndex) return;
            frameIndex = next;

            if (next >= 0 && !frames[next])
                frames[next] = LoadFrame(Resources.Load<Texture2D>("Arsenal/Frames/" + Arsenal.Names[Arsenal.Count + next]));
            Sprite frame = next >= 0 ? frames[next] : null;
            bezel.sprite = frame ? frame : holeSprite;
            glassRatio = frame ? .5f : defaultRatio;
            bezel.color = frame || defaultRatio == FrameGlassRatio ? Color.white : Black;
            lastFrac = -1f;
        }

        // عدسة M4: الوجه الخلفي للسكوب (أزرار + نافذة شفافة) يملأ الشاشة، وشبكة الحلقة بلون السكوب.
        Sprite iceFrame, lavaFrame, greenFrame, greenGrid;
        RectTransform greenRoot;
        Image greenMarks, customHousing;
        void PrepareGreenSight()
        {
            if (greenRoot) return;
            greenFrame = LoadFrame(Resources.Load<Texture2D>("Reticles/green_frame"));
            greenGrid = LoadFrame(Resources.Load<Texture2D>("Reticles/green_grid"));
            if (!greenFrame || !greenGrid) return;
            // Window centre (384,312) in a 768 x 960 frame, anchored on the camera axis.
            greenRoot = Rt("GreenSight",root,C,C,Vector2.zero,new Vector2(768,960));
            greenRoot.pivot = new Vector2(.5f,.675f);
            greenRoot.anchoredPosition = Vector2.zero;
            customHousing = Img(greenRoot,Color.white,greenFrame);
            // The transparent reference includes both housing and marks. Anchor the dot,
            // not the centre of the square texture, on the same axis as the camera.
            var optic = Rt("ReferenceOptic",greenRoot,greenRoot.pivot,greenRoot.pivot,
                Vector2.zero,new Vector2(1254f,1254f));
            optic.pivot = new Vector2(626.5f/1254f,1f-551.5f/1254f);
            optic.anchoredPosition = Vector2.zero;
            greenMarks = Img(optic,Color.white,greenGrid);
            greenRoot.SetSiblingIndex(customRoot.GetSiblingIndex());
            greenRoot.gameObject.SetActive(false);
        }

        bool lastReal3d;
        string tintedFor;
        // 512 x 640 crop. The optical axis is at (256, 208) from the top.
        const float RectFrameSide = 640f / 864f;
        const float RectWindowDrop = 112f / 640f;
        static bool IsTintedM4(WeaponStats st) { return st != null && IsM4Id(st.id); }
        static bool IsM4Id(string id) { return id == "m4_ice" || id == "m4_fire"; }

        void ApplyTintedFrame(WeaponStats stats)
        {
            string id = IsTintedM4(stats) ? stats.id : null;
            if (id == tintedFor) return;
            tintedFor = id;
            ws.HoloFrameId = null;
            Color c = id == "m4_ice" ? new Color(.2f, 1f, .95f, 1f) : id == "m4_fire" ? new Color(1f, .5f, .08f, 1f) : Red;
            if (id == null)
            {
                bezel.sprite = holeSprite; glassRatio = defaultRatio;
                bezel.color = defaultRatio == FrameGlassRatio ? Color.white : Black;
            }
            else
            {
                bool ice = id == "m4_ice";
                if (ice && iceFrame == null) iceFrame = LoadFrame(Resources.Load<Texture2D>("Reticles/ads_ice"));
                if (!ice && lavaFrame == null) lavaFrame = LoadFrame(Resources.Load<Texture2D>("Reticles/ads_lava"));
                var f = ice ? iceFrame : lavaFrame;
                if (f != null) { ws.HoloFrameId = id; bezel.sprite = f; bezel.color = Color.white; }
            }
            foreach (var im in holoSet.GetComponentsInChildren<Image>(true)) im.color = c;
            lastFrac = -1f; sightScale = -1f;
        }

        void FitRectFrame()
        {
            float h = root.rect.height;
            bool real3d = ws != null && ws.HoloFrameId == null && ws.HasMountedHolo;
            if (bezel != null) bezel.enabled = !real3d;
            if (h <= 1f || (Mathf.Approximately(h, lastH) && Mathf.Approximately(lastFrac, -2f) && real3d == lastReal3d)) return;
            lastH = h; lastFrac = -2f; lastReal3d = real3d;
            float side = h * RectFrameSide;
            holeRt.sizeDelta = new Vector2(side * .8f, side);
            holeRt.anchoredPosition = real3d ? Vector2.zero : new Vector2(0f, -RectWindowDrop * side);
            leftBar.gameObject.SetActive(false); rightBar.gameObject.SetActive(false);
            upperBar.gameObject.SetActive(false); lowerBar.gameObject.SetActive(false);
            tintRt.sizeDelta = Vector2.zero;
            float s3 = .58f;   // النافذة الحقيقية أصغر من الإطار المسطح
            float k = h / 1080f * .56f;
            holoSet.transform.localScale = new Vector3(k, k, 1f);
            float kc = h / 1080f * .21f * s3;   // نافذة السكوب الصغير ≈ 27% من الارتفاع، فتُصغَّر شبكة المالك لتناسبها
            customRoot.localScale = new Vector3(kc, kc, 1f);
        }

        void OnDestroy()
        {
            if (ws != null) { ws.Changed -= RefreshFrame; ws.HoloFrameId = null; }
            if (greenFrame) Destroy(greenFrame);
            if (greenGrid) Destroy(greenGrid);
            if (iceFrame) Destroy(iceFrame);
            if (lavaFrame) Destroy(lavaFrame);
            foreach (var frame in frames) if (frame) Destroy(frame);
        }

        static readonly Vector2 C = new Vector2(.5f, .5f);

        // شبكة ACOG: شيفرون أحمر + خطوط مسافات
        void BuildCloseSights()
        {
            pistolSight = Node("ThreeDot",root);
            smgSight = Node("OpenReflex",root);
            launcherSight = Node("LauncherLadder",root);
            pelletSight = Node("PelletPattern",root);
            var green = new Color(.53f,1f,.65f);
            var amber = new Color(1f,.73f,.18f);
            var rear = (RectTransform)pistolSight.transform;
            var smg = (RectTransform)smgSight.transform;
            var ladder = (RectTransform)launcherSight.transform;
            for (int side=-1;side<=1;side+=2)
            {
                Line(rear,new Vector2(14*side,-12),new Vector2(36*side,-12),14,Reticle);
                Img(Rt("Rear",rear,C,C,new Vector2(23*side,-12),Vector2.one*6),Color.white,dotSprite);
                Line(smg,new Vector2(14*side,0),new Vector2(31*side,0),3,green);
                Line(ladder,new Vector2(22*side,0),new Vector2(90*side,0),3,amber);
                Line(ladder,new Vector2(54*side,-10),new Vector2(54*side,10),3,amber);
            }
            Line(rear,new Vector2(0,-5),new Vector2(0,-24),10,Reticle);
            Img(Rt("Front",rear,C,C,Vector2.zero,Vector2.one*7),green,dotSprite);
            Img(Rt("Core",smg,C,C,Vector2.zero,Vector2.one*7),green,dotSprite);
            Line(smg,new Vector2(0,-14),new Vector2(0,-30),3,green);
            for (int i=1;i<=4;i++)
            {
                float half=11+i*5;
                Line(ladder,new Vector2(-half,-25*i),new Vector2(half,-25*i),3,amber);
            }
            Img(Rt("Center",ladder,C,C,Vector2.zero,Vector2.one*8),amber,dotSprite);
            pelletCircle=Rt("Pattern",pelletSight.transform,C,C,Vector2.zero,Vector2.one*70);
            Img(pelletCircle,amber,ringSprite);
            Img(Rt("Bead",pelletSight.transform,C,C,Vector2.zero,Vector2.one*7),Color.white,dotSprite);
        }

        void BuildAcog(RectTransform p)
        {
            // خط أفقي رفيع بفجوة بالمنتصف
            Line(p, new Vector2(-330, 0), new Vector2(-34, 0), 3, Reticle);
            Line(p, new Vector2(34, 0), new Vector2(330, 0), 3, Reticle);
            Line(p, new Vector2(0, -330), new Vector2(0, -34), 3, Reticle);
            // شيفرون (^) أحمر
            var a = Rt("ChevL", p, C, C, new Vector2(-20f, -17f), new Vector2(52, 4));
            a.localRotation = Quaternion.Euler(0, 0, 40f); Img(a, Red);
            var b = Rt("ChevR", p, C, C, new Vector2(20f, -17f), new Vector2(52, 4));
            b.localRotation = Quaternion.Euler(0, 0, -40f); Img(b, Red);
            Img(Rt("Dot", p, C, C, Vector2.zero, new Vector2(6, 6)), Red, dotSprite);
            // علامات سقوط الرصاصة أسفل المركز
            for (int i = 1; i <= 4; i++)
            {
                float y = -62f * i - 10f; float w = 46f - i * 6f;
                Line(p, new Vector2(-w * .5f, y), new Vector2(w * .5f, y), 3, Reticle);
            }
        }

        // شبكة القناصة: خطوط سميكة من الحافة ورفيعة قرب المركز + نقاط ميل
        void BuildSniper(RectTransform p)
        {
            const float outer = 438f, inner = 130f, gap = 14f;
            // رفيع قرب المركز
            Line(p, new Vector2(-inner, 0), new Vector2(-gap, 0), 2, Reticle);
            Line(p, new Vector2(gap, 0), new Vector2(inner, 0), 2, Reticle);
            Line(p, new Vector2(0, gap), new Vector2(0, inner), 2, Reticle);
            Line(p, new Vector2(0, -inner), new Vector2(0, -gap), 2, Reticle);
            // سميك نحو الحافة
            Line(p, new Vector2(-outer, 0), new Vector2(-inner, 0), 9, Reticle);
            Line(p, new Vector2(inner, 0), new Vector2(outer, 0), 9, Reticle);
            Line(p, new Vector2(0, inner), new Vector2(0, outer), 9, Reticle);
            Line(p, new Vector2(0, -outer), new Vector2(0, -inner), 9, Reticle);
            // نقاط الميل
            for (int i = 1; i <= 4; i++)
            {
                float d = 28f * i + gap;
                Img(Rt("MV+" + i, p, C, C, new Vector2(0, d + 6), new Vector2(6, 6)), Reticle, dotSprite);
                Img(Rt("MH" + i, p, C, C, new Vector2(d + 6, 0), new Vector2(6, 6)), Reticle, dotSprite);
                Img(Rt("MH-" + i, p, C, C, new Vector2(-d - 6, 0), new Vector2(6, 6)), Reticle, dotSprite);
                Img(Rt("MV-" + i, p, C, C, new Vector2(0, -d - 6), new Vector2(6, 6)), Reticle, dotSprite);
            }
            Img(Rt("Dot", p, C, C, Vector2.zero, new Vector2(4, 4)), Red, dotSprite);
        }

        void Line(RectTransform parent, Vector2 a, Vector2 b, float thick, Color col)
        {
            var rt = Rt("Ln", parent, C, C, (a + b) * .5f,
                new Vector2(Mathf.Abs(b.x - a.x) + (a.x == b.x ? thick : 0f),
                            Mathf.Abs(b.y - a.y) + (a.y == b.y ? thick : 0f)));
            Img(rt, col);
        }

        // ------------------------------------------------------------ تحديث
        void LateUpdate()
        {
            if (GameUI.SettingsOpen) { SetOpacity(0f); return; }
            Optic want = Optic.Iron;
            float alpha = 0f;
            bool aiming = false;
            string weapon = null;
            if (ws != null && ws.isActiveAndEnabled && ws.Current != null && rig && rig.isActiveAndEnabled && rig.cam &&
                (ws.Aiming || (shownWeapon == ws.Current.s.id && shown == ws.Current.s.optic && rig.AdsProgress > .01f)))
            {
                aiming = true;
                want = ws.Current.s.optic;
                weapon = ws.Current.s.id;
                alpha = rig.ReticleOpacity(want == Optic.Acog || want == Optic.Scope8);
            }

            bool custom = selectedReticleStyle >= 0;
            bool scopedOptic = want == Optic.Acog || want == Optic.Scope8;
            bool masked = aiming && (scopedOptic || (custom && ReticleLibrary.IsTinted(selectedReticleStyle)));

            if (weapon != shownWeapon || want != shown || masked != shownMasked) { shownWeapon = weapon; shown = want; shownMasked = masked; ApplyReticleVisibility(); lastFrac = -1f; }
            if (aiming && weapon != null && weapon == ws.HoloFrameId)
                alpha = rig.BezelOpacity;
            SetOpacity(aiming ? alpha : 0f);
            if (aiming && !custom && !scopedOptic)
            {
                float scale = Mathf.Max(.1f,root.rect.height/1080f);
                if (!Mathf.Approximately(scale, sightScale))
                {
                    sightScale = scale;
                    Vector3 s = new Vector3(scale,scale,1);
                    dotSet.transform.localScale = pistolSight.transform.localScale = s;
                    holoSet.transform.localScale = compactHolo ? new Vector3(scale * .44f, scale * .44f, 1f) : s;
                    smgSight.transform.localScale = launcherSight.transform.localScale = pelletSight.transform.localScale = s;
                }
                if (weapon == "shotgun")
                {
                    float spread = ws.ComputeSpread() * Mathf.Deg2Rad;
                    float diameter = 1080f * Mathf.Tan(spread) / Mathf.Tan(rig.cam.fieldOfView * Mathf.Deg2Rad * .5f);
                    pelletCircle.sizeDelta = Vector2.one * Mathf.Clamp(diameter,18f,460f);
                }
            }

            if (masked && weapon == "green" && greenRoot)
            {
                float k = root.rect.height / 940f;
                greenRoot.localScale = new Vector3(k,k,1f);
                customRoot.localScale = new Vector3(k*.29f,k*.29f,1f);
            }
            else if (masked) { if (IsTintedM4(ws.Current != null ? ws.Current.s : null)) FitRectFrame(); else FitMask(want == Optic.Scope8 ? .82f : .72f); }
            else if (custom && aiming && root.rect.height > 1f)
            {
                float k = root.rect.height / 1080f * .24f;   // بدون عدسة: شبكة صغيرة
                customRoot.localScale = new Vector3(k, k, 1f);
            }
        }

        // فتحة المنظار تتبع ارتفاع الشاشة؛ الشبكة تتناسب معها
        void FitMask(float glassFrac)
        {
            if (bezel != null) bezel.enabled = true;
            float h = root.rect.height;
            if (h <= 1f || (Mathf.Approximately(h, lastH) && Mathf.Approximately(glassFrac, lastFrac))) return;
            lastH = h; lastFrac = glassFrac;
            holeRt.anchoredPosition = Vector2.zero;
            leftBar.gameObject.SetActive(true); rightBar.gameObject.SetActive(true);
            float size = h * glassFrac / glassRatio;           // عرض صورة الإطار بحيث يساوي الزجاج glassFrac من الارتفاع
            holeRt.sizeDelta = new Vector2(size, size);
            tintRt.sizeDelta = new Vector2(h * glassFrac, h * glassFrac);
            float half = size * .5f;
            leftBar.offsetMax = new Vector2(-half, 0f);
            rightBar.offsetMin = new Vector2(half, 0f);
            upperBar.offsetMin = new Vector2(0f, half);
            lowerBar.offsetMax = new Vector2(0f,-half);
            upperBar.gameObject.SetActive(size < h);
            lowerBar.gameObject.SetActive(size < h);
            float k = h / 1080f * glassFrac / .82f;
            Vector3 sc = new Vector3(k, k, 1f);
            sniperRoot.localScale = sc;
            acogRoot.localScale = sc;
            customRoot.localScale = sc;
        }

        public void SetReticleStyle(int style)
        {
            int next = Mathf.Clamp(style, -1, ReticleLibrary.Count - 1);
            if (next == selectedReticleStyle) return;
            selectedReticleStyle = next;
            for (int i = customRoot.childCount - 1; i >= 0; i--)
                Destroy(customRoot.GetChild(i).gameObject);
            if (next >= 0)
            {
                ReticleLibrary.Build(customRoot, next, font);
                tintImg.color = ReticleLibrary.Tint(next);
            }
            else tintImg.color = Color.clear;
            lastFrac = -1f;
            ApplyReticleVisibility();
        }

        void ApplyReticleVisibility()
        {
            bool custom = selectedReticleStyle >= 0;
            bool green = shownWeapon == "green" && greenRoot != null;
            if (greenRoot)
            {
                greenRoot.gameObject.SetActive(green);
                customHousing.enabled = custom;
                greenMarks.enabled = !custom;
            }
            maskSet.SetActive(shownMasked && !green);
            pistolSight.SetActive(!custom && shownWeapon == "pistol");
            pelletSight.SetActive(!custom && shownWeapon == "shotgun");
            smgSight.SetActive(!custom && shownWeapon == "smg");
            launcherSight.SetActive(!custom && shownWeapon == "launcher");
            dotSet.SetActive(!custom && shown == Optic.RedDot && shownWeapon != "smg" && shownWeapon != "shotgun");
            holoSet.SetActive(!custom && ((shown == Optic.Holo && shownWeapon != "launcher") || (shown == Optic.Acog && IsM4Id(shownWeapon))));
            acogSet.SetActive(!green && !custom && shown == Optic.Acog && !IsM4Id(shownWeapon));
            sniperSet.SetActive(!custom && shown == Optic.Scope8);
            customReticleSet.SetActive(custom);
        }

        static Sprite LoadFrame(Texture2D tex)
        {
            if (tex == null) return null;
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        // ------------------------------------------------------------ أدوات
        static GameObject Node(string n, Transform parent, bool stretch = false)
        {
            var go = new GameObject(n, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            if (stretch)
            {
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            else
            {
                // عقدة مركزية: الإزاحات كلها تُقاس من منتصف الشاشة
                rt.anchorMin = C; rt.anchorMax = C;
                rt.sizeDelta = Vector2.zero; rt.anchoredPosition = Vector2.zero;
            }
            return go;
        }

        static RectTransform Rt(string n, Transform parent, Vector2 amin, Vector2 amax, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = amin; rt.anchorMax = amax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static Image Img(RectTransform rt, Color c, Sprite sp = null)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c; i.sprite = sp; i.raycastTarget = false;
            return i;
        }

        // صورة سوداء بفتحة دائرية شفافة (قطرها 0.92 من العرض) مع حافة ناعمة وتعتيم تدريجي عند الحافة
        static Sprite MakeHole(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float c = (n - 1) * .5f;
            float r0 = n * .5f * .92f;          // نصف قطر الفتحة
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a;
                    if (d >= r0) a = 1f;
                    else
                    {
                        float edge = Mathf.InverseLerp(r0 * .80f, r0, d);       // تعتيم داخلي ناعم
                        a = edge * edge * .55f;
                        a = Mathf.Max(a, Mathf.InverseLerp(r0 - 1.5f, r0, d));  // حافة حادة
                    }
                    px[y * n + x] = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
                }
            t.SetPixels32(px); t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f);
        }

        // قرص ممتلئ (inner=0) أو حلقة رفيعة (inner = نسبة نصف القطر الداخلي)
        static Sprite MakeDisc(int n, float inner)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float c = (n - 1) * .5f, r = n * .5f - 1f;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / r;
                    float a = Mathf.Clamp01((1f - d) * r * .5f + .5f);
                    if (inner > 0f) a *= Mathf.Clamp01((d - inner) * r * .5f + .5f);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels32(px); t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100f);
        }
    }
}
