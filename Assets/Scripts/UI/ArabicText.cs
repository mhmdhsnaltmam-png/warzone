using System;
using System.Collections.Generic;
using System.Text;

namespace WarZone
{
    /// تشكيل الحروف العربية (ربط الحروف) + عكس الاتجاه، ليعمل مع UnityEngine.UI.Text.
    /// يتطلب خطاً يحتوي Arabic Presentation Forms-B (مثل Noto Sans Arabic أو Amiri).
    public static class ArabicText
    {
        // الرمز | منفصل | نهائي | أولي | وسطي  (0 = غير موجود)
        const string Table =
@"0621 FE80 0 0 0
0622 FE81 FE82 0 0
0623 FE83 FE84 0 0
0624 FE85 FE86 0 0
0625 FE87 FE88 0 0
0626 FE89 FE8A FE8B FE8C
0627 FE8D FE8E 0 0
0628 FE8F FE90 FE91 FE92
0629 FE93 FE94 0 0
062A FE95 FE96 FE97 FE98
062B FE99 FE9A FE9B FE9C
062C FE9D FE9E FE9F FEA0
062D FEA1 FEA2 FEA3 FEA4
062E FEA5 FEA6 FEA7 FEA8
062F FEA9 FEAA 0 0
0630 FEAB FEAC 0 0
0631 FEAD FEAE 0 0
0632 FEAF FEB0 0 0
0633 FEB1 FEB2 FEB3 FEB4
0634 FEB5 FEB6 FEB7 FEB8
0635 FEB9 FEBA FEBB FEBC
0636 FEBD FEBE FEBF FEC0
0637 FEC1 FEC2 FEC3 FEC4
0638 FEC5 FEC6 FEC7 FEC8
0639 FEC9 FECA FECB FECC
063A FECD FECE FECF FED0
0641 FED1 FED2 FED3 FED4
0642 FED5 FED6 FED7 FED8
0643 FED9 FEDA FEDB FEDC
0644 FEDD FEDE FEDF FEE0
0645 FEE1 FEE2 FEE3 FEE4
0646 FEE5 FEE6 FEE7 FEE8
0647 FEE9 FEEA FEEB FEEC
0648 FEED FEEE 0 0
0649 FEEF FEF0 0 0
064A FEF1 FEF2 FEF3 FEF4";

        static Dictionary<char, int[]> map;

        static void Init()
        {
            map = new Dictionary<char, int[]>();
            foreach (var line in Table.Split('\n'))
            {
                var p = line.Trim().Split(' ');
                if (p.Length < 5) continue;
                map[(char)Convert.ToInt32(p[0], 16)] = new[]
                {
                    Convert.ToInt32(p[1], 16), Convert.ToInt32(p[2], 16),
                    Convert.ToInt32(p[3], 16), Convert.ToInt32(p[4], 16)
                };
            }
        }

        static bool IsArabic(char c) => c >= 0x0600 && c <= 0x06FF;
        static bool HasArabic(string s) { foreach (var c in s) if (IsArabic(c)) return true; return false; }

        public static string Fix(string s)
        {
            if (string.IsNullOrEmpty(s) || !HasArabic(s)) return s;
            if (map == null) Init();
            var lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++) lines[i] = FixLine(lines[i]);
            return string.Join("\n", lines);
        }

        static string FixLine(string line)
        {
            var segs = new List<string>(); var ltr = new List<string>();
            foreach (var w in line.Split(' '))
            {
                if (HasArabic(w))
                {
                    if (ltr.Count > 0) { segs.Add(string.Join(" ", ltr)); ltr.Clear(); }
                    var a = Shape(w).ToCharArray(); Array.Reverse(a);
                    segs.Add(new string(a));
                }
                else ltr.Add(w);
            }
            if (ltr.Count > 0) segs.Add(string.Join(" ", ltr));
            segs.Reverse();
            return string.Join(" ", segs);
        }

        static string Shape(string word)
        {
            var sb = new StringBuilder();
            foreach (var c in word) if (!(c >= 0x064B && c <= 0x065F) && c != 0x0640) sb.Append(c);   // حذف التشكيل والتطويل
            var w = sb.ToString(); var o = new StringBuilder();
            for (int i = 0; i < w.Length; i++)
            {
                char c = w[i];
                if (!map.TryGetValue(c, out var f)) { o.Append(c); continue; }
                bool prevJ = i > 0 && map.TryGetValue(w[i - 1], out var pf) && pf[2] != 0;
                if (c == '\u0644' && i + 1 < w.Length && LamAlef(w[i + 1], prevJ, out char lig)) { o.Append(lig); i++; continue; }
                bool nextJ = f[2] != 0 && i + 1 < w.Length && map.TryGetValue(w[i + 1], out var nf) && nf[1] != 0;
                int form = prevJ && nextJ ? (f[3] != 0 ? 3 : 1) : prevJ ? 1 : nextJ ? 2 : 0;
                int cp = f[form] != 0 ? f[form] : f[0];
                o.Append((char)cp);
            }
            return o.ToString();
        }

        static bool LamAlef(char n, bool prevJ, out char lig)
        {
            int iso;
            switch (n)
            {
                case '\u0622': iso = 0xFEF5; break;
                case '\u0623': iso = 0xFEF7; break;
                case '\u0625': iso = 0xFEF9; break;
                case '\u0627': iso = 0xFEFB; break;
                default: lig = ' '; return false;
            }
            lig = (char)(iso + (prevJ ? 1 : 0));
            return true;
        }
    }
}
