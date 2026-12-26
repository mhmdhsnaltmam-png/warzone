using UnityEngine;

namespace WarZone
{
    public static class Arsenal
    {
        internal const int First = 11, Count = 20, Sights = 0;
        public static readonly string[] Names = { "قناصة الذهب", "الصاعقة", "المسدس الملكي", "خنجر الكريستال", "صيد الكرز", "الكاتم الجليدي", "التنين الأحمر", "القاذف الملكي", "قناصة الجليد", "رشاش مصر", "التنين الذهبي", "الأزرق الملكي", "زهرة الكرز", "الفأس الوردي", "فأس الذهب", "الساموراي", "البرق البنفسجي", "النجمة", "الزمرد", "التنين الأسود" };
        static readonly int[] Preset = {1,0,6,6,5,6,0,7,1,4,1,0,0,6,6,0,0,0,0,0};
        internal static int Zoom(int sight) => 1;
        internal static bool Blade(int n) => n == 3 || n == 13 || n == 14;
        internal static bool Mountable(int n) => false;
        internal static bool Valid(int n, int sight) => n >= 0 && n < Count && sight == -1;
        internal static WeaponStats[] Expand(WeaponStats[] originals)
        {
            System.Array.Resize(ref originals, First + Count);
            for (int n=0;n<Count;n++) originals[First+n] = Create(n,-1);
            return originals;
        }
        internal static WeaponStats Create(int n, int sight)
        {
            if (!Valid(n,sight)) return null;
            var s = WeaponStats.CopyPreset(Preset[n]);
            s.series = n;
            s.id = s.model = s.nameEn = "wz_drop" + (n==19 ? 20 : n).ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
            s.nameAr = Names[n];
            s.sound = "shot_w" + (First+n).ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            if (Blade(n))
            {
                s.damage = 45; s.mag = 1; s.reserve = 0;
                s.bodyLen = n==3 ? .22f : .58f;
                s.barrelLen = .08f; s.stockLen = .10f;
                s.hasGrip = false;
            }
            return s;
        }
        internal static float SightHeight(WeaponStats stats) => .065f;
        internal static float ReflexDepth(int n) => 0f;
        internal static GameObject Build(WeaponStats stats, out Transform muzzle) => GunModels.Build(stats,out muzzle);
    }
}
