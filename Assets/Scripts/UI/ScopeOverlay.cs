using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    /// طبقة المنظار: نقطة حمراء / هولوغرام / ACOG 4x / قناصة 8x.
    /// كل الرسوم تُولَّد برمجياً (بدون ملفات صور) وكل العناصر raycastTarget=false
    /// حتى لا تعترض لمس الأزرار.
    public class ScopeOverlay : MonoBehaviour
    {
        WeaponSystem ws;
        CameraRig rig;
        CanvasGroup group;
        RectTransform root;

        // قناع المنظار (فتحة دائرية + أشرطة سوداء جانبية)
        RectTransform holeRt, leftBar, rightBar;
        GameObject maskSet, dotSet, holoSet, acogSet, sniperSet;
        RectTransform acogRoot, sniperRoot;
        GameObject customReticleSet;
        readonly GameObject[] customReticleStyles = new GameObject[6];
        int selectedReticleStyle = -1;
        public bool HasCustomReticle => selectedReticleStyle >= 0;

        Sprite holeSprite, dotSprite, ringSprite;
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

            holeSprite = MakeHole(256);
            dotSprite = MakeDisc(64, 0f);
            ringSprite = MakeDisc(128, .88f);

            // --- القناع ---
            maskSet = Node("Mask", root, true);
            holeRt = Rt("Hole", maskSet.transform, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(1080, 1080));
            Img(holeRt, Black, holeSprite);
            leftBar = Rt("L", maskSet.transform, Vector2.zero, new Vector2(.5f, 1f), Vector2.zero, Vector2.zero);
            rightBar = Rt("R", maskSet.transform, new Vector2(.5f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            Img(leftBar, Black); Img(rightBar, Black);

            // --- نقطة حمراء ---
            dotSet = Node("RedDot", root);
            Img(Rt("Glow", dotSet.transform, C, C, Vector2.zero, new Vector2(34, 34)), RedSoft, dotSprite);
            Img(Rt("Dot", dotSet.transform, C, C, Vector2.zero, new Vector2(11, 11)), Red, dotSprite);

            // --- هولوغرام ---
            holoSet = Node("Holo", root);
            Img(Rt("Ring", holoSet.transform, C, C, Vector2.zero, new Vector2(150, 150)), Red, ringSprite);
            Img(Rt("Dot", holoSet.transform, C, C, Vector2.zero, new Vector2(9, 9)), Red, dotSprite);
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
            BuildCustomReticles(customReticleSet.transform);
            customReticleSet.SetActive(false);

            SetShown(Optic.Iron);
        }

        static readonly Vector2 C = new Vector2(.5f, .5f);

        // شبكة ACOG: شيفرون أحمر + خطوط مسافات
        void BuildAcog(RectTransform p)
        {
            // خط أفقي رفيع بفجوة بالمنتصف
            Line(p, new Vector2(-330, 0), new Vector2(-34, 0), 3, Reticle);
            Line(p, new Vector2(34, 0), new Vector2(330, 0), 3, Reticle);
            Line(p, new Vector2(0, -330), new Vector2(0, -34), 3, Reticle);
            // شيفرون (^) أحمر
            var a = Rt("ChevL", p, C, C, new Vector2(-20f, -8f), new Vector2(54, 5));
            a.localRotation = Quaternion.Euler(0, 0, 40f); Img(a, Red);
            var b = Rt("ChevR", p, C, C, new Vector2(20f, -8f), new Vector2(54, 5));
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
            const float outer = 500f, inner = 130f, gap = 14f;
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
        void Update()
        {
            Optic want = Optic.Iron;
            float alpha = 0f;
            if (ws != null && ws.enabled && ws.Aiming && ws.Current != null && rig != null && rig.cam != null)
            {
                want = ws.Current.s.optic;
                float t = Mathf.InverseLerp(rig.baseFov, ws.Current.s.adsFov, rig.cam.fieldOfView);
                alpha = (want == Optic.Acog || want == Optic.Scope8)
                    ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - .45f) / .5f))
                    : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .6f));
            }

            if (want != shown) SetShown(want);
            group.alpha = want == Optic.Iron && selectedReticleStyle < 0 ? 0f : alpha;

            if (want == Optic.Acog || want == Optic.Scope8) FitMask(want);
        }

        // فتحة المنظار تتبع ارتفاع الشاشة؛ الشبكة تتناسب معها
        void FitMask(Optic o)
        {
            float h = root.rect.height;
            if (h <= 1f || Mathf.Approximately(h, lastH)) return;
            lastH = h;
            float frac = o == Optic.Scope8 ? .96f : .86f;     // قطر الفتحة نسبةً لارتفاع الشاشة
            float size = h * frac / .92f;                      // الفتحة داخل الصورة = 0.92 من عرضها
            holeRt.sizeDelta = new Vector2(size, size);
            float half = size * .5f;
            leftBar.offsetMax = new Vector2(-half, 0f);
            rightBar.offsetMin = new Vector2(half, 0f);
            RectTransform ret = o == Optic.Scope8 ? sniperRoot : acogRoot;
            float k = h / 1080f;
            ret.localScale = new Vector3(k, k, 1f);
        }

        public void SetReticleStyle(int style)
        {
            selectedReticleStyle = Mathf.Clamp(style, -1, 5);
            ApplyReticleVisibility();
        }

        void SetShown(Optic o)
        {
            shown = o;
            ApplyReticleVisibility();
            lastH = -1f;
        }

        void ApplyReticleVisibility()
        {
            bool scoped = shown == Optic.Acog || shown == Optic.Scope8;
            bool custom = selectedReticleStyle >= 0;
            maskSet.SetActive(scoped);
            dotSet.SetActive(!custom && shown == Optic.RedDot);
            holoSet.SetActive(!custom && shown == Optic.Holo);
            acogSet.SetActive(!custom && shown == Optic.Acog);
            sniperSet.SetActive(!custom && shown == Optic.Scope8);
            customReticleSet.SetActive(custom);

            for (int i = 0; i < customReticleStyles.Length; i++)
                customReticleStyles[i].SetActive(custom && i == selectedReticleStyle);
        }

        void BuildCustomReticles(Transform parent)
        {
            Color c = new Color(1f, .12f, .08f, .98f);
            Color glow = new Color(1f, .12f, .08f, .24f);

            for (int i = 0; i < customReticleStyles.Length; i++)
                customReticleStyles[i] = Node("ReticleStyle" + i, parent);

            // 0: نقطة
            Img(Rt("Glow", customReticleStyles[0].transform, C, C,
                Vector2.zero, new Vector2(25, 25)), glow, dotSprite);
            Img(Rt("Dot", customReticleStyles[0].transform, C, C,
                Vector2.zero, new Vector2(7, 7)), c, dotSprite);

            // 1: متقاطعة
            AddReticleBar(customReticleStyles[1].transform, "Top", new Vector2(0, 15), new Vector2(3, 15), 0, c);
            AddReticleBar(customReticleStyles[1].transform, "Bottom", new Vector2(0, -15), new Vector2(3, 15), 0, c);
            AddReticleBar(customReticleStyles[1].transform, "Left", new Vector2(-15, 0), new Vector2(15, 3), 0, c);
            AddReticleBar(customReticleStyles[1].transform, "Right", new Vector2(15, 0), new Vector2(15, 3), 0, c);
            Img(Rt("Center", customReticleStyles[1].transform, C, C,
                Vector2.zero, new Vector2(5, 5)), c, dotSprite);

            // 2: دائرة
            Img(Rt("Ring", customReticleStyles[2].transform, C, C,
                Vector2.zero, new Vector2(48, 48)), c, ringSprite);
            Img(Rt("Center", customReticleStyles[2].transform, C, C,
                Vector2.zero, new Vector2(5, 5)), c, dotSprite);

            // 3: شيفرون
            AddReticleBar(customReticleStyles[3].transform, "LeftWing",
                new Vector2(-7, 4), new Vector2(25, 3), -28, c);
            AddReticleBar(customReticleStyles[3].transform, "RightWing",
                new Vector2(7, 4), new Vector2(25, 3), 28, c);
            Img(Rt("Center", customReticleStyles[3].transform, C, C,
                new Vector2(0, -8), new Vector2(4, 4)), c, dotSprite);

            // 4: ميل دوت
            AddReticleBar(customReticleStyles[4].transform, "Horizontal",
                Vector2.zero, new Vector2(78, 2), 0, c);
            AddReticleBar(customReticleStyles[4].transform, "Vertical",
                Vector2.zero, new Vector2(2, 48), 0, c);
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                Img(Rt("Mil" + i, customReticleStyles[4].transform, C, C,
                    new Vector2(i * 13, 0), new Vector2(4, 4)), c, dotSprite);
            }
            Img(Rt("Center", customReticleStyles[4].transform, C, C,
                Vector2.zero, new Vector2(3, 3)), c, dotSprite);

            // 5: دقيقة
            AddReticleBar(customReticleStyles[5].transform, "Top",
                new Vector2(0, 14), new Vector2(2, 18), 0, c);
            AddReticleBar(customReticleStyles[5].transform, "Bottom",
                new Vector2(0, -14), new Vector2(2, 18), 0, c);
            AddReticleBar(customReticleStyles[5].transform, "Left",
                new Vector2(-14, 0), new Vector2(18, 2), 0, c);
            AddReticleBar(customReticleStyles[5].transform, "Right",
                new Vector2(14, 0), new Vector2(18, 2), 0, c);
            Img(Rt("Center", customReticleStyles[5].transform, C, C,
                Vector2.zero, new Vector2(3, 3)), c, dotSprite);
        }

        static void AddReticleBar(Transform parent, string name, Vector2 position,
            Vector2 size, float angle, Color color)
        {
            var rt = Rt(name, parent, C, C, position, size);
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            Img(rt, color);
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
