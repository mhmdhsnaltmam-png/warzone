using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    /// أشكال التصويب الـ16 — الصور الأصلية للمالك كما هي بدون أي رسم برمجي (Resources/Reticles/ret_XX).
    public static class ReticleLibrary
    {
        public const int Count = 16;

        public static readonly string[] Names =
        {
            "إشارة أساسية", "نقطة حمراء", "دوائر حمراء", "ميل دوت", "T أخضر", "T أزرق",
            "دوائر ذهبية", "صليب أحمر", "مثلث", "أقواس", "دوائر دقيقة", "دائرة زرقاء",
            "علامة X", "حلقة صغيرة", "نقطة كبيرة", "مسطرة"
        };

        static readonly Sprite[] cache = new Sprite[Count];
        static readonly bool[] tried = new bool[Count];

        public static bool IsTinted(int style) { return false; }
        public static Color Tint(int style) { return Color.clear; }

        static Sprite Load(int style)
        {
            if (style < 0 || style >= Count) return null;
            if (!tried[style])
            {
                tried[style] = true;
                Texture2D t = Resources.Load<Texture2D>("Reticles/ret_" + style.ToString("00"));
                if (t != null)
                {
                    t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
                    cache[style] = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100f);
                }
            }
            return cache[style];
        }

        // الصورة مربعة 640×640 وتُعرض بحجم 840 وحدة (أقصى امتداد ~420 من المركز)
        public static void Build(Transform parent, int style, Font font)
        {
            Sprite sp = Load(style);
            if (sp == null) return;
            var rt = new GameObject("Real", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(.5f, .5f); rt.anchorMax = new Vector2(.5f, .5f);
            rt.anchoredPosition = Vector2.zero; rt.sizeDelta = new Vector2(840f, 840f);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp; img.color = Color.white; img.raycastTarget = false; img.preserveAspect = true;
        }
    }
}
