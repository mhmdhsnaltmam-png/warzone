using UnityEngine;

namespace WarZone
{
    public static class Arsenal
    {
        internal const int First = 11, Count = 20, Sights = 0;
        internal const string RpgSound = "shot_w18";
        internal static bool FiresRpg(int n) => n == 6 || n == 7 || n == 19;
        public static readonly string[] Names = { "قناصة الذهب", "الصاعقة", "المسدس الملكي", "خنجر الكريستال", "صيد الكرز", "الكاتم الجليدي", "التنين الأحمر", "القاذف الملكي", "قناصة الجليد", "رشاش مصر", "التنين الذهبي", "الأزرق الملكي", "زهرة الكرز", "الفأس الوردي", "فأس الذهب", "الساموراي", "البرق البنفسجي", "النجمة", "الزمرد", "التنين الأسود" };
        static readonly int[] Preset = {1,0,6,6,5,6,0,7,1,4,1,0,0,6,6,0,0,0,0,0};
        internal static int Zoom(int sight) => 1;
        internal static bool Blade(int n) => n == 3 || n == 13 || n == 14;
        internal static bool Mountable(int n) => false;
        internal static bool Valid(int n, int sight) => n >= 0 && n < Count && sight == -1;
        // Grip centres in metres after GunModels normalizes each mesh. Each row
        // follows Names (including drop20 at index 19), not the ballistics preset.
        // Right Y/Z, left Y/Z. Pistols brace the firing hand on its outer side.
        static readonly Vector4[] Grips =
        {
            new Vector4(-.205f, .039f, -.122f, .258f),
            new Vector4(-.149f, .000f, -.109f, .251f),
            new Vector4(-.055f, .034f, -.064f, .043f),
            new Vector4(-.038f, .041f, -.038f,-.047f),
            new Vector4(-.109f, .007f, -.044f, .245f),
            new Vector4(-.056f, .035f, -.066f, .042f),
            new Vector4(-.235f, .261f, -.222f, .422f),
            new Vector4(-.208f, .245f, -.190f, .471f),
            new Vector4(-.187f, .045f, -.125f, .315f),
            new Vector4(-.205f, .081f, -.122f, .343f),
            new Vector4(-.333f, .142f, -.249f, .365f),
            new Vector4(-.258f, .084f, -.186f, .352f),
            new Vector4(-.207f, .066f, -.118f, .315f),
            new Vector4(-.105f, .052f, -.105f, .232f),
            new Vector4(-.112f, .038f, -.110f, .216f),
            new Vector4(-.190f, .067f, -.087f, .318f),
            new Vector4(-.119f, .049f, -.043f, .264f),
            new Vector4(-.247f, .192f, -.170f, .370f),
            new Vector4(-.209f, .034f, -.135f, .290f),
            new Vector4(-.235f, .261f, -.222f, .422f)
        };

        internal const int GreenIndex = First + Count;
        internal static WeaponStats[] Expand(WeaponStats[] originals)
        {
            System.Array.Resize(ref originals, GreenIndex + 1);
            for (int n=0;n<Count;n++) originals[First+n] = Create(n,-1);
            // Append after every existing slot. Retain the private automatic rifle balance.
            var green = WeaponStats.CopyPreset(9);
            green.id = "green"; green.nameAr = "الليزر الأخضر"; green.nameEn = "Green Sight";
            green.model = "wz_green"; green.sound = "shot_green";
            green.stockLen = .036f; green.bodyLen = .38f; green.barrelLen = .184f;
            green.gripR = new Vector3(-.007f,-.15f,.012f);
            green.gripL = new Vector3(0,-.024f,.36f);
            originals[GreenIndex] = green;
            return originals;
        }
        internal static WeaponStats Create(int n, int sight)
        {
            if (!Valid(n,sight)) return null;
            var s = WeaponStats.CopyPreset(Preset[n]);
            s.series = n;
            s.id = s.model = s.nameEn = "wz_drop" + (n==19 ? 20 : n).ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
            s.nameAr = Names[n];
            s.sound = FiresRpg(n) ? RpgSound : "shot_w" + (First+n).ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
            if (FiresRpg(n) && Preset[n] != 7)
            {
                // Keep each dragon's own dimensions, grips and sight.
                var launcher = WeaponStats.CopyPreset(7);
                s.damage = launcher.damage;
                s.blast = launcher.blast;
                s.range = launcher.range;
                s.mag = launcher.mag;
                s.reserve = launcher.reserve;
                s.auto = launcher.auto;
                s.fireRate = launcher.fireRate;
                s.reloadTime = launcher.reloadTime;
                s.spreadHip = launcher.spreadHip;
                s.spreadAds = launcher.spreadAds;
                s.recoilUp = launcher.recoilUp;
                s.recoilSide = launcher.recoilSide;
            }
            if (Blade(n))
            {
                s.damage = 45; s.mag = 1; s.reserve = 0;
                s.bodyLen = n==3 ? .22f : .58f;
                s.barrelLen = .08f; s.stockLen = .10f;
            }
            Vector4 grip = Grips[n];
            s.hasGrip = true;
            s.gripR = new Vector3(0f, grip.x, grip.y);
            s.gripL = new Vector3(s.IsHandgun ? -.018f : 0f, grip.z, grip.w);
            return s;
        }
        internal static float SightHeight(WeaponStats stats) => .065f;
        internal static float ReflexDepth(int n) => 0f;
        internal static GameObject Build(WeaponStats stats, out Transform muzzle) => GunModels.Build(stats,out muzzle);
    }
}
