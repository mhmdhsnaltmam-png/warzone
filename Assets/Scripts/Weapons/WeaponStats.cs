using UnityEngine;

namespace WarZone
{
    public enum WeaponClass { AssaultRifle, Sniper, Pistol, Shotgun, SMG }

    /// نوع المنظار: Iron = مشاهد حديدية (بدون تكبير)، RedDot/Holo = بدون قناع،
    /// Acog = 4x بقناع دائري، Scope8 = قناص 8x بقناع كامل.
    public enum Optic { Iron, RedDot, Holo, Acog, Scope8 }

    public class WeaponStats
    {
        public string id;
        internal int series = -1, sight = -1;
        internal float sightHeight = .065f;
        public WeaponClass cls;
        public string nameAr, nameEn, sound, model;
        public float damage, fireRate, reloadTime, range;
        public float spreadHip, spreadAds, recoilUp, recoilSide, adsFov;
        public int mag, reserve, pellets = 1;
        public bool auto, scope;
        public Optic optic = Optic.Iron;
        public float blast; // نصف قطر الانفجار (0 = رصاصة عادية)
        public float bodyLen, barrelLen, magH, stockLen;
        // Grip centres in weapon space. The hand solver adds the wrist offsets.
        public bool hasGrip;
        public Vector3 gripR, gripL;
        public Color color;

        // Slots 0..7 are also the original deterministic crate pool.
        internal const int StandardCount = 9;
        internal bool PrivateRifle => id == "camo4" || id == "gold8" || GreenSight;
        internal bool GreenSight => id == "green";

        internal float VisualKick => id == "gold8" ? 1.35f : id == "camo4" ? .78f : 1f;

        internal bool IsHandgun => cls == WeaponClass.Pistol && !Arsenal.Blade(series);

        internal void GetGrips(bool imported, out Vector3 right, out Vector3 left)
        {
            if (hasGrip && imported)
            {
                right = gripR;
                left = gripL;
                return;
            }
            float z = Mathf.Clamp(bodyLen * .3f, .05f, .16f);
            right = new Vector3(0f, -.12f, z);
            left = stockLen > .01f ? new Vector3(0f, -.075f, bodyLen * .9f + barrelLen * .22f)
                : new Vector3(-.02f, -.13f, z);
        }

        static readonly WeaponStats[] Defaults = OriginalStats();
        internal static WeaponStats CopyPreset(int i) => (WeaponStats)Defaults[i].MemberwiseClone();
        public static WeaponStats[] CreateAll() => Arsenal.Expand(OriginalStats());

        static WeaponStats[] OriginalStats()
        {
            return new[]
            {
                new WeaponStats
                {
                    id = "m4_ice", hasGrip = true, gripR = new Vector3(0f, -.15f, .08f), gripL = new Vector3(0f, -.12f, .33f),
                    cls = WeaponClass.AssaultRifle,
                    nameAr = "M4 الجليدية",
                    nameEn = "M4 Ice",
                    model = "wz_m4_ice_hd",
                    sound = "shot_w00",
                    damage = 30f,
                    fireRate = 10f,
                    reloadTime = 2.1f,
                    range = 180f,
                    spreadHip = 2f,
                    spreadAds = .4f,
                    recoilUp = .48f,
                    recoilSide = .14f,
                    adsFov = 42f, optic = Optic.Acog,
                    mag = 30,
                    reserve = 150,
                    auto = true,
                    scope = true,
                    bodyLen = .4f,
                    barrelLen = .32f,
                    magH = .16f,
                    stockLen = .22f,
                    color = new Color(.35f, .82f, 1f)
                },
                new WeaponStats
                {
                    id = "ice_sniper",
                    cls = WeaponClass.Sniper,
                    nameAr = "قناصة الجليد",
                    nameEn = "Ice Sniper",
                    model = "wz_sniper",
                    sound = "shot_w01",
                    damage = 100f,
                    fireRate = 1f,
                    reloadTime = 3f,
                    range = 600f,
                    spreadHip = 5f,
                    spreadAds = .03f,
                    recoilUp = 2.7f,
                    recoilSide = .22f,
                    adsFov = 9f, optic = Optic.Scope8,
                    mag = 5,
                    reserve = 40,
                    auto = false,
                    scope = true,
                    bodyLen = .5f,
                    barrelLen = .5f,
                    magH = .07f,
                    stockLen = .28f,
                    color = new Color(.55f, .85f, 1f)
                }
                ,
                new WeaponStats
                {
                    id = "m4_fire", hasGrip = true, gripR = new Vector3(0f, -.12f, .07f), gripL = new Vector3(0f, -.10f, .36f), cls = WeaponClass.AssaultRifle, nameAr = "M4 النارية", nameEn = "M4 Fire",
                    model = "wz_m4_hd", sound = "shot_w02",
                    damage = 32f, fireRate = 9f, reloadTime = 2.2f, range = 170f,
                    spreadHip = 2.2f, spreadAds = 0.45f, recoilUp = 0.55f, recoilSide = 0.18f,
                    adsFov = 42f, optic = Optic.Acog, mag = 30, reserve = 150, auto = true,
                    bodyLen = 0.4f, barrelLen = 0.32f, stockLen = 0.22f,
                    color = new Color(.3f, .3f, .32f)
                }
                ,
                new WeaponStats
                {
                    id = "smg", cls = WeaponClass.SMG, nameAr = "رشاش", nameEn = "SMG",
                    model = "wz_smg", sound = "shot_w03",
                    damage = 22f, fireRate = 13f, reloadTime = 1.8f, range = 90f,
                    spreadHip = 2.4f, spreadAds = 0.8f, recoilUp = 0.32f, recoilSide = 0.18f,
                    adsFov = 54f, optic = Optic.RedDot, mag = 35, reserve = 175, auto = true,
                    bodyLen = 0.32f, barrelLen = 0.2f, stockLen = 0.16f,
                    color = new Color(.3f, .3f, .32f)
                }
                ,
                new WeaponStats
                {
                    id = "lmg", hasGrip = true, gripR = new Vector3(0f, -.18f, .06f), gripL = new Vector3(0f, -.08f, .38f), cls = WeaponClass.AssaultRifle, nameAr = "ثقيل", nameEn = "LMG",
                    model = "wz_lmg", sound = "shot_w04",
                    damage = 34f, fireRate = 8f, reloadTime = 4f, range = 200f,
                    spreadHip = 3.2f, spreadAds = 0.7f, recoilUp = 0.62f, recoilSide = 0.25f,
                    adsFov = 40f, optic = Optic.Holo, mag = 75, reserve = 225, auto = true,
                    bodyLen = 0.48f, barrelLen = 0.4f, stockLen = 0.24f,
                    color = new Color(.3f, .3f, .32f)
                }
                ,
                new WeaponStats
                {
                    id = "shotgun", cls = WeaponClass.Shotgun, nameAr = "صيد", nameEn = "Shotgun",
                    model = "wz_shotgun", sound = "shot_w05",
                    damage = 14f, fireRate = 1.2f, reloadTime = 2.8f, range = 45f,
                    spreadHip = 5f, spreadAds = 3.5f, recoilUp = 2f, recoilSide = 0.5f,
                    adsFov = 56f, optic = Optic.RedDot, mag = 8, reserve = 40, auto = false, pellets = 8,
                    bodyLen = 0.4f, barrelLen = 0.35f, stockLen = 0.22f,
                    color = new Color(.3f, .3f, .32f)
                }
                ,
                new WeaponStats
                {
                    id = "pistol", hasGrip = true, gripR = new Vector3(0f, -.055f, .032f), gripL = new Vector3(-.018f, -.064f, .042f), cls = WeaponClass.Pistol, nameAr = "مسدس", nameEn = "Pistol",
                    model = "wz_pistol", sound = "shot_w06",
                    damage = 28f, fireRate = 5f, reloadTime = 1.4f, range = 60f,
                    spreadHip = 2.2f, spreadAds = 0.8f, recoilUp = 0.7f, recoilSide = 0.2f,
                    adsFov = 58f, mag = 15, reserve = 90, auto = false,
                    bodyLen = 0.18f, barrelLen = 0.08f, stockLen = 0f,
                    color = new Color(.3f, .3f, .32f)
                }
                ,
                new WeaponStats
                {
                    id = "launcher", hasGrip = true, gripR = new Vector3(0f, -.25f, -.11f), gripL = new Vector3(0f, -.12f, .12f), cls = WeaponClass.Shotgun, nameAr = "قاذف", nameEn = "Launcher",
                    model = "wz_launcher", sound = "shot_w07",
                    damage = 120f, fireRate = 0.8f, reloadTime = 3.2f, range = 120f,
                    spreadHip = 1.5f, spreadAds = 0.5f, recoilUp = 2.4f, recoilSide = 0.4f,
                    adsFov = 50f, optic = Optic.Holo, mag = 6, reserve = 18, auto = false, blast = 6f,
                    bodyLen = 0.4f, barrelLen = 0.25f, stockLen = 0.18f,
                    color = new Color(.3f, .3f, .32f)
                },
                new WeaponStats
                {
                    id = "energy", nameAr = "الطاقة 4×", nameEn = "Energy Rifle",
                    cls = WeaponClass.AssaultRifle, model = "wz_energy_rifle", sound = "shot_w08",
                    damage = 34f, fireRate = 9f, reloadTime = 2.2f, range = 300f,
                    spreadHip = 2.1f, spreadAds = .2f, recoilUp = .62f, recoilSide = .2f,
                    adsFov = 22f, optic = Optic.Acog, mag = 30, reserve = 150, auto = true, scope = true,
                    stockLen = .27f, bodyLen = .52f, barrelLen = .21f, magH = .17f,
                    hasGrip = true, gripR = new Vector3(0f, -.11f, .05f),
                    gripL = new Vector3(0f, -.05f, .4f), color = new Color(.3f, .95f, .8f)
                },
                new WeaponStats
                {
                    id = "camo4", nameAr = "المموهة", nameEn = "Camo 4X",
                    cls = WeaponClass.AssaultRifle, model = "wz_camo4", sound = "shot_camo4",
                    damage = 32f, fireRate = 9.5f, reloadTime = 2.25f, range = 330f,
                    spreadHip = 2.3f, spreadAds = .17f, recoilUp = .82f, recoilSide = .29f,
                    adsFov = 22f, optic = Optic.Acog, mag = 30, reserve = 150, auto = true,
                    stockLen = .22f, bodyLen = .38f, barrelLen = .1974f, magH = .155f,
                    hasGrip = true, gripR = new Vector3(0, -.103f, .023f),
                    gripL = new Vector3(0, -.086f, .315f), color = new Color(.35f,.4f,.23f)
                },
                new WeaponStats
                {
                    id = "gold8", nameAr = "الذهبية", nameEn = "Gold 8X",
                    cls = WeaponClass.Sniper, model = "wz_gold8", sound = "shot_gold8",
                    damage = 68f, fireRate = 3.2f, reloadTime = 2.75f, range = 580f,
                    spreadHip = 3.1f, spreadAds = .055f, recoilUp = 1.65f, recoilSide = .34f,
                    adsFov = 9f, optic = Optic.Scope8, mag = 10, reserve = 60, scope = true, auto = false,
                    stockLen = .235f, bodyLen = .4f, barrelLen = .2123f, magH = .18f,
                    hasGrip = true, gripR = new Vector3(0, -.11f, .024f),
                    gripL = new Vector3(0, -.028f, .34f), color = new Color(.85f,.62f,.2f)
                }
            };
        }
    }
}
