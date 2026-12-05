using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// أدوات واجهة IMGUI موحّدة: أزرار بزوايا دائرية وحدود ملوّنة ولوحات شفافة (بدل أزرار Unity الافتراضية).
    public static class UiKit
    {
        public static readonly Color Accent = new Color(1f, .62f, .1f);
        public static readonly Color Dark = new Color(.06f, .07f, .08f, .78f);
        static readonly Dictionary<string, Texture2D> tex = new Dictionary<string, Texture2D>();
        static GUIStyle btn, btnOn, label, panel, labelC;
        static int lastH;

        static Texture2D Rounded(string key, Color fill, Color border, int radius, int bw)
        {
            if (tex.TryGetValue(key, out var t) && t != null) return t;
            const int n = 64;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(radius - x, x - (n - 1 - radius), 0f), dy = Mathf.Max(radius - y, y - (n - 1 - radius), 0f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);            // المسافة خارج الزاوية
                    float inside = Mathf.Clamp01(radius - d + .5f);       // 1 داخل الشكل
                    float edge = Mathf.Clamp01(d - (radius - bw) + .5f);  // 1 عند الحدّ
                    Color c = Color.Lerp(fill, border, edge);
                    c.a *= inside;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            tex[key] = t;
            return t;
        }

        static void Build()
        {
            if (btn != null && lastH == Screen.height) return;
            lastH = Screen.height;
            int fs = Mathf.Max(12, Screen.height / 52);
            var n = Rounded("n", new Color(.08f, .09f, .1f, .82f), new Color(1f, 1f, 1f, .35f), 14, 3);
            var h = Rounded("h", new Color(.16f, .17f, .19f, .9f), new Color(1f, 1f, 1f, .55f), 14, 3);
            var a = Rounded("a", new Color(1f, .62f, .1f, .95f), new Color(1f, .85f, .5f, 1f), 14, 3);
            var on = Rounded("on", new Color(.95f, .55f, .08f, .88f), new Color(1f, .85f, .5f, 1f), 14, 3);
            btn = new GUIStyle(GUI.skin.button) { fontSize = fs, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, border = new RectOffset(16, 16, 16, 16), padding = new RectOffset(6, 6, 4, 4) };
            btn.normal.background = n; btn.hover.background = n; btn.focused.background = n; btn.active.background = a;
            btn.normal.textColor = btn.hover.textColor = btn.focused.textColor = Color.white; btn.active.textColor = Color.black;
            btnOn = new GUIStyle(btn);
            btnOn.normal.background = on; btnOn.hover.background = on; btnOn.focused.background = on; btnOn.active.background = a;
            btnOn.normal.textColor = btnOn.hover.textColor = btnOn.focused.textColor = Color.black;
            panel = new GUIStyle(GUI.skin.box) { border = new RectOffset(16, 16, 16, 16) };
            panel.normal.background = Rounded("p", new Color(.04f, .05f, .06f, .72f), new Color(1f, 1f, 1f, .22f), 14, 2);
            label = new GUIStyle(GUI.skin.label) { fontSize = fs, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            label.normal.textColor = Color.white;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
        }

        public static bool Button(Rect r, string text, bool active = false, bool repeat = false)
        {
            Build();
            var st = active ? btnOn : btn;
            return repeat ? GUI.RepeatButton(r, text, st) : GUI.Button(r, text, st);
        }

        public static void Panel(Rect r) { Build(); GUI.Box(r, GUIContent.none, panel); }

        public static void Label(Rect r, string text, Color c, bool center = false)
        {
            Build();
            var st = center ? labelC : label;
            var old = st.normal.textColor; st.normal.textColor = c;
            GUI.Label(r, text, st);
            st.normal.textColor = old;
        }

        public static void Rect2(Rect r, Color c, float th)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - th, r.width, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, th, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - th, r.y, th, r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
