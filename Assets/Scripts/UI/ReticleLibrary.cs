using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    /// مكتبة أشكال التصويب الـ18 (مأخوذة من تصاميم المالك). تُرسم برمجياً بدون صور،
    /// بإحداثيات تصميم 1080 وحدة وأقصى امتداد ~420 من المركز.
    public static class ReticleLibrary
    {
        public const int Count = 18;

        public static readonly string[] Names =
        {
            "إشارة أساسية", "نقطة حمراء", "هولوغرافي", "ميل دوت", "دائرة دقيقة", "قناص كلاسيكية",
            "إشارة خضراء", "إشارة زرقاء", "إشارة ذهبية", "إشارة متطورة", "إشارة سهم", "أقواس متقدمة",
            "هدف متحرك", "إشارة ديناميكية", "منظار ليلي", "علامة X", "محدد المسافة", "منظار حراري"
        };

        const int NightId = 14, ThermalId = 17;

        public static bool IsTinted(int style) { return style == NightId || style == ThermalId; }

        static readonly Sprite[] realCache = new Sprite[18];
        static readonly bool[] realTried = new bool[18];

        // الرسم الحقيقي المستخرج من صور المستخدم (Resources/Reticles/ret_XX)
        static Sprite RealSprite(int style)
        {
            if (style < 0 || style >= 18) return null;
            if (!realTried[style])
            {
                realTried[style] = true;
                Texture2D t = Resources.Load<Texture2D>("Reticles/ret_" + style.ToString("00"));
                if (t != null)
                {
                    t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
                    realCache[style] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100f);
                }
            }
            return realCache[style];
        }

        public static Color Tint(int style)
        {
            if (RealSprite(style) != null) return Color.clear;
            if (style == NightId) return new Color(.12f, 1f, .28f, .30f);
            if (style == ThermalId) return new Color(1f, .58f, .12f, .22f);
            return Color.clear;
        }

        static readonly Color Black = new Color(.02f, .02f, .02f, .96f);
        static readonly Color White = new Color(.96f, .96f, .96f, .95f);
        static readonly Color Red = new Color(1f, .16f, .12f, .96f);
        static readonly Color RedSoft = new Color(1f, .16f, .12f, .30f);
        static readonly Color Green = new Color(.42f, 1f, .48f, .97f);
        static readonly Color Blue = new Color(.45f, .76f, 1f, .97f);
        static readonly Color Gold = new Color(1f, .80f, .32f, .96f);
        static readonly Color DarkGreen = new Color(.02f, .16f, .05f, .96f);
        static readonly Vector2 C = new Vector2(.5f, .5f);

        static Sprite disc, ringThin, ringMid, ringThick;

        static void EnsureSprites()
        {
            if (disc != null) return;
            disc = MakeDisc(64, 0f);
            ringThin = MakeDisc(256, .985f);
            ringMid = MakeDisc(256, .955f);
            ringThick = MakeDisc(256, .90f);
        }

        // ------------------------------------------------------------ البناء
        public static void Build(Transform parent, int style, Font font)
        {
            EnsureSprites();
            var p = (RectTransform)parent;
            Sprite real = RealSprite(style);
            if (real != null)
            {
                var rt = NewRt("Real", p, Vector2.zero, new Vector2(840f, 840f));
                Img(rt, Color.white, real);
                rt.GetComponent<Image>().preserveAspect = true;
                return;
            }
            switch (style)
            {
                case 0: Basic(p); break;
                case 1: RedDot(p); break;
                case 2: Holo(p); break;
                case 3: MilDot(p); break;
                case 4: FineCircle(p); break;
                case 5: ClassicSniper(p); break;
                case 6: TCross(p, Green); break;
                case 7: TCross(p, Blue); break;
                case 8: GoldRings(p); break;
                case 9: Advanced(p); break;
                case 10: Arrow(p); break;
                case 11: Brackets(p); break;
                case 12: MovingTarget(p); break;
                case 13: Dynamic(p); break;
                case 14: NightScope(p); break;
                case 15: XMark(p); break;
                case 16: RangeFinder(p, font); break;
                case 17: Thermal(p); break;
                default: Basic(p); break;
            }
        }

        static void Basic(RectTransform p)
        {
            Cross(p, 18, 300, 2, Black);
            for (int i = 1; i <= 2; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    Seg(p, new Vector2(s * i * 100, -7), new Vector2(s * i * 100, 7), 2, Black);
                    Seg(p, new Vector2(-7, s * i * 100), new Vector2(7, s * i * 100), 2, Black);
                }
            Dot(p, Vector2.zero, 10, Red);
        }

        static void RedDot(RectTransform p)
        {
            Cross(p, 60, 230, 2, new Color(.02f, .02f, .02f, .72f));
            Dot(p, Vector2.zero, 120, RedSoft);
            Dot(p, Vector2.zero, 56, new Color(1f, .16f, .12f, .55f));
            Dot(p, Vector2.zero, 30, Red);
            Dot(p, Vector2.zero, 11, new Color(1f, .92f, .88f, 1f));
        }

        static void Holo(RectTransform p)
        {
            Cross(p, 160, 340, 2, new Color(1f, .16f, .12f, .55f));
            Ring(p, 340, ringThick, new Color(1f, .16f, .12f, .28f));
            Ring(p, 330, ringThin, Red);
            Ring(p, 330, ringMid, new Color(1f, .16f, .12f, .55f));
            Cross(p, 8, 26, 2, Red);
            Dot(p, Vector2.zero, 8, Red);
            foreach (float s in new[] { -1f, 1f })
            {
                Seg(p, new Vector2(s * 190, -9), new Vector2(s * 190, 9), 2, Red);
                Seg(p, new Vector2(-9, s * 190), new Vector2(9, s * 190), 2, Red);
            }
        }

        static void MilDot(RectTransform p)
        {
            Cross(p, 0, 420, 2, White);
            for (int i = 1; i <= 8; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float d = i * 44f;
                    float size = (i % 2 == 0) ? 12f : 8f;
                    Dot(p, new Vector2(s * d, 0), size, White);
                    Dot(p, new Vector2(0, s * d), size, White);
                }
        }

        static void FineCircle(RectTransform p)
        {
            Color c = new Color(1f, .28f, .26f, .92f);
            Cross(p, 8, 410, 2, c);
            Ring(p, 130, ringThin, c);
            Ring(p, 250, ringThin, c);
            Ring(p, 420, ringThin, c);
            foreach (float s in new[] { -1f, 1f })
            {
                Dot(p, new Vector2(s * 30, 0), 5, c);
                Dot(p, new Vector2(0, s * 30), 5, c);
            }
            Dot(p, Vector2.zero, 6, c);
        }

        static void ClassicSniper(RectTransform p)
        {
            Cross(p, 20, 330, 2, Black);
            foreach (float s in new[] { -1f, 1f })
            {
                Seg(p, new Vector2(s * 330, 0), new Vector2(s * 420, 0), 9, Black);
                Seg(p, new Vector2(0, s * 330), new Vector2(0, s * 420), 9, Black);
                for (int i = 1; i <= 8; i++)
                {
                    float d = 20 + i * 37f;
                    Seg(p, new Vector2(s * d, -7), new Vector2(s * d, 7), 2, Black);
                    Seg(p, new Vector2(-7, s * d), new Vector2(7, s * d), 2, Black);
                }
            }
            Dot(p, Vector2.zero, 12, Red);
        }

        static void TCross(RectTransform p, Color c)
        {
            Cross(p, 16, 250, 2, c);
            foreach (float s in new[] { -1f, 1f })
            {
                Seg(p, new Vector2(s * 150, 0), new Vector2(s * 250, 0), 9, c);
                Seg(p, new Vector2(0, s * 150), new Vector2(0, s * 250), 9, c);
                Seg(p, new Vector2(s * 250, -34), new Vector2(s * 250, 34), 7, c);
                Seg(p, new Vector2(-34, s * 250), new Vector2(34, s * 250), 7, c);
                Seg(p, new Vector2(s * 70, -14), new Vector2(s * 70, 14), 5, c);
                Seg(p, new Vector2(-14, s * 70), new Vector2(14, s * 70), 5, c);
                Seg(p, new Vector2(s * 110, -8), new Vector2(s * 110, 8), 3, c);
                Seg(p, new Vector2(-8, s * 110), new Vector2(8, s * 110), 3, c);
            }
            Dot(p, Vector2.zero, 6, c);
        }

        static void GoldRings(RectTransform p)
        {
            Cross(p, 0, 390, 2, Gold);
            Ring(p, 60, ringThin, Gold);
            Ring(p, 150, ringThin, Gold);
            Ring(p, 270, ringThin, Gold);
            Ring(p, 400, ringMid, new Color(1f, .8f, .32f, .7f));
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                    Seg(p, new Vector2(sx * 190, sy * 190 - 7), new Vector2(sx * 190, sy * 190 + 7), 14, new Color(1f, .8f, .32f, .6f));
            for (int i = 1; i <= 3; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    Seg(p, new Vector2(s * i * 60, -8), new Vector2(s * i * 60, 8), 2, Gold);
                    Seg(p, new Vector2(-8, s * i * 60), new Vector2(8, s * i * 60), 2, Gold);
                }
        }

        static void Advanced(RectTransform p)
        {
            Color c = new Color(1f, .36f, .30f, .96f);
            Cross(p, 18, 120, 2, c);
            foreach (float s in new[] { -1f, 1f })
            {
                Seg(p, new Vector2(s * 150, 0), new Vector2(s * 330, 0), 11, c);
                Seg(p, new Vector2(0, s * 150), new Vector2(0, s * 330), 11, c);
            }
            Ring(p, 170, ringMid, c);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Seg(p, d * 190f, d * 270f, 9, c);
            }
            for (int k = 0; k < 8; k++)
            {
                float a = (22.5f + 45f * k) * Mathf.Deg2Rad;
                Dot(p, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 335f, 11, c);
            }
            Cross(p, 4, 16, 2, c);
        }

        static void Arrow(RectTransform p)
        {
            Color c = new Color(1f, .22f, .18f, .96f);
            Cross(p, 40, 400, 2, new Color(1f, .22f, .18f, .75f));
            Ring(p, 380, ringThin, new Color(1f, .22f, .18f, .5f));
            Vector2 apex = new Vector2(0, 100), bl = new Vector2(-95, -50), br = new Vector2(95, -50);
            Seg(p, apex, bl, 16, c);
            Seg(p, apex, br, 16, c);
            Seg(p, bl, br, 16, c);
            Seg(p, new Vector2(0, 100), new Vector2(0, 20), 4, c);
            for (int k = 0; k < 8; k++)
            {
                float a = (22.5f + 45f * k) * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Seg(p, d * 200f, d * 360f, 1.5f, new Color(1f, .22f, .18f, .35f));
            }
        }

        static void Brackets(RectTransform p)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * 190f;
                Seg(p, new Vector2(x, -78), new Vector2(x, 78), 6, White);
                Seg(p, new Vector2(x, 78), new Vector2(x - s * 40f, 78), 6, White);
                Seg(p, new Vector2(x, -78), new Vector2(x - s * 40f, -78), 6, White);
                for (int i = 0; i < 3; i++)
                {
                    float d = 270f + i * 30f;
                    Seg(p, new Vector2(s * d, -8), new Vector2(s * d, 8), 2, White);
                    Seg(p, new Vector2(-8, s * d), new Vector2(8, s * d), 2, White);
                }
            }
            Dot(p, Vector2.zero, 24, new Color(1f, .16f, .12f, .45f));
            Dot(p, Vector2.zero, 13, Red);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Seg(p, d * 235f, d * 255f, 2, White);
            }
        }

        static void MovingTarget(RectTransform p)
        {
            Color c = new Color(1f, .22f, .2f, .88f);
            foreach (float d in new[] { 50f, 110f, 180f, 260f, 350f, 440f })
                Ring(p, d, ringThin, c);
            Cross(p, 0, 440, 2, c);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Seg(p, d * 20f, d * 420f, 1.5f, new Color(1f, .22f, .2f, .55f));
                Dot(p, d * 215f, 11, c);
            }
            for (int i = 1; i <= 8; i++)
                foreach (float s in new[] { -1f, 1f })
                    Seg(p, new Vector2(s * i * 24f, -4), new Vector2(s * i * 24f, 4), 1.5f, c);
            Dot(p, Vector2.zero, 14, Red);
        }

        static void Dynamic(RectTransform p)
        {
            Color c = new Color(.42f, .76f, 1f, .96f);
            Cross(p, 18, 100, 2, c);
            foreach (float s in new[] { -1f, 1f })
            {
                Seg(p, new Vector2(s * 110, 0), new Vector2(s * 340, 0), 11, c);
                Seg(p, new Vector2(0, s * 110), new Vector2(0, s * 340), 11, c);
            }
            Ring(p, 190, ringMid, new Color(.42f, .76f, 1f, .85f));
            Ring(p, 330, ringThin, new Color(.42f, .76f, 1f, .6f));
            Ring(p, 84, ringThin, c);
            for (int k = 0; k < 6; k++)
            {
                float deg = 30f + 60f * k + (k % 2 == 0 ? 0f : 8f);
                float a = deg * Mathf.Deg2Rad;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Seg(p, d * 250f + new Vector2(-d.y, d.x) * 30f, d * 250f - new Vector2(-d.y, d.x) * 30f, 9, c);
            }
            for (int k = 0; k < 10; k++)
            {
                float a = (18f + 36f * k) * Mathf.Deg2Rad;
                Dot(p, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 385f, 9, c);
            }
            Dot(p, Vector2.zero, 7, c);
        }

        static void NightScope(RectTransform p)
        {
            Cross(p, 14, 400, 2, DarkGreen);
            foreach (float s in new[] { -1f, 1f })
                for (int i = 1; i <= 10; i++)
                {
                    float d = i * 40f;
                    float l = (i % 5 == 0) ? 16f : 8f;
                    Seg(p, new Vector2(s * d, -l), new Vector2(s * d, l), 2, DarkGreen);
                    Seg(p, new Vector2(-l, s * d), new Vector2(l, s * d), 2, DarkGreen);
                }
            Ring(p, 300, ringThin, new Color(.02f, .16f, .05f, .7f));
            Dot(p, Vector2.zero, 6, DarkGreen);
        }

        static void XMark(RectTransform p)
        {
            Color c = new Color(1f, .14f, .12f, .96f);
            Seg(p, new Vector2(-240, -240), new Vector2(240, 240), 18, new Color(1f, .14f, .12f, .88f));
            Seg(p, new Vector2(-240, 240), new Vector2(240, -240), 18, new Color(1f, .14f, .12f, .88f));
            Cross(p, 0, 420, 2, new Color(1f, .2f, .18f, .85f));
            for (int i = 1; i <= 13; i++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float l = (i % 2 == 0) ? 14f : 8f;
                    Seg(p, new Vector2(s * i * 30f, -l), new Vector2(s * i * 30f, l), 2, c);
                    Seg(p, new Vector2(-l, s * i * 30f), new Vector2(l, s * i * 30f), 2, c);
                }
        }

        static void RangeFinder(RectTransform p, Font font)
        {
            Cross(p, 10, 330, 2, White);
            foreach (float s in new[] { -1f, 1f })
                for (int i = 1; i <= 10; i++)
                {
                    float d = i * 25f;
                    float l = (i % 4 == 0) ? 18f : 9f;
                    Seg(p, new Vector2(s * d, -l), new Vector2(s * d, l), 2, White);
                }
            for (int i = 1; i <= 8; i++)
            {
                float d = i * 38f;
                float l = (i % 2 == 0) ? 16f : 8f;
                Seg(p, new Vector2(-l, -d), new Vector2(l, -d), 2, White);
            }
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                {
                    Vector2 c = new Vector2(sx * 190f, sy * 150f);
                    Cross(p, 0, 17, 2, White, c);
                }
            // مقياس المسافة على الجهة اليمنى
            string[] marks = { "100", "200", "400" };
            for (int i = 0; i < 3; i++)
            {
                float y = 80f - i * 80f;
                Seg(p, new Vector2(300, y), new Vector2(325, y), 2, White);
                Label(p, marks[i], new Vector2(372, y), 40, White, font);
            }
        }

        static void Thermal(RectTransform p)
        {
            Cross(p, 14, 400, 2, White);
            foreach (float s in new[] { -1f, 1f })
                for (int i = 1; i <= 10; i++)
                {
                    float d = i * 40f;
                    float l = (i % 5 == 0) ? 16f : 8f;
                    Seg(p, new Vector2(s * d, -l), new Vector2(s * d, l), 2, White);
                    Seg(p, new Vector2(-l, s * d), new Vector2(l, s * d), 2, White);
                }
            Ring(p, 34, ringThin, White);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                    Seg(p, new Vector2(sx * 230f, sy * 230f - 10), new Vector2(sx * 230f, sy * 230f + 10), 2, White);
        }

        // ------------------------------------------------------------ أدوات رسم
        static void Cross(RectTransform p, float gap, float len, float thick, Color c)
        {
            Cross(p, gap, len, thick, c, Vector2.zero);
        }

        static void Cross(RectTransform p, float gap, float len, float thick, Color c, Vector2 center)
        {
            Seg(p, center + new Vector2(-len, 0), center + new Vector2(-gap, 0), thick, c);
            Seg(p, center + new Vector2(gap, 0), center + new Vector2(len, 0), thick, c);
            Seg(p, center + new Vector2(0, gap), center + new Vector2(0, len), thick, c);
            Seg(p, center + new Vector2(0, -len), center + new Vector2(0, -gap), thick, c);
        }

        // قطعة مستقيمة بأي زاوية
        static void Seg(RectTransform parent, Vector2 a, Vector2 b, float thick, Color col)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < .5f) return;
            var rt = NewRt("S", parent, (a + b) * .5f, new Vector2(len, thick));
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            Img(rt, col, null);
        }

        static void Dot(RectTransform parent, Vector2 pos, float size, Color col)
        {
            Img(NewRt("D", parent, pos, new Vector2(size, size)), col, disc);
        }

        static void Ring(RectTransform parent, float diameter, Sprite ringSprite, Color col)
        {
            Img(NewRt("R", parent, Vector2.zero, new Vector2(diameter, diameter)), col, ringSprite);
        }

        static void Label(RectTransform parent, string s, Vector2 pos, int size, Color col, Font font)
        {
            var rt = NewRt("T", parent, pos, new Vector2(120, 60));
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font != null ? font : Font.CreateDynamicFontFromOSFont("Arial", size);
            t.fontSize = size; t.color = col; t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false; t.text = s;
        }

        static RectTransform NewRt(string n, RectTransform parent, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = C; rt.anchorMax = C; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static void Img(RectTransform rt, Color c, Sprite sp)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c; i.sprite = sp; i.raycastTarget = false;
        }

        // قرص ممتلئ (inner=0) أو حلقة (inner = نسبة نصف القطر الداخلي)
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
