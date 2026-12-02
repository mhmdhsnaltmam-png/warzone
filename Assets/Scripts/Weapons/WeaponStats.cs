using UnityEngine;

namespace WarZone
{
    public enum WeaponClass { AssaultRifle, Sniper, Pistol, Shotgun, SMG }

    /// بيانات الأسلحة. أضف سلاحاً جديداً بإضافة عنصر في CreateAll فقط.
    public class WeaponStats
    {
        public WeaponClass cls;
        public string nameAr, nameEn, sound, model;
        public float damage, fireRate, reloadTime, range;
        public float spreadHip, spreadAds, recoilUp, recoilSide, adsFov;
        public int mag, reserve, pellets = 1;
        public bool auto, scope;
        // أبعاد المجسم
        public float bodyLen, barrelLen, magH, stockLen;
        public Color color;

        public static WeaponStats[] CreateAll()
        {
            return new[]
            {
                new WeaponStats { cls = WeaponClass.AssaultRifle, nameAr = "بندقية هجومية", nameEn = "Assault Rifle", model = "AssaultRifle_1", sound = "shot_rifle",
                    damage = 28, fireRate = 9.5f, reloadTime = 2.3f, range = 150, spreadHip = 2.2f, spreadAds = .5f,
                    recoilUp = .55f, recoilSide = .18f, adsFov = 52, mag = 30, reserve = 120, auto = true,
                    bodyLen = .38f, barrelLen = .3f, magH = .16f, stockLen = .2f, color = new Color(.16f, .16f, .15f) },
                new WeaponStats { cls = WeaponClass.SMG, nameAr = "رشاش", nameEn = "SMG", model = "SubmachineGun_1", sound = "shot_smg",
                    damage = 19, fireRate = 13f, reloadTime = 1.9f, range = 80, spreadHip = 3f, spreadAds = 1.4f,
                    recoilUp = .35f, recoilSide = .25f, adsFov = 58, mag = 25, reserve = 100, auto = true,
                    bodyLen = .3f, barrelLen = .12f, magH = .2f, stockLen = .12f, color = new Color(.14f, .14f, .16f) },
                new WeaponStats { cls = WeaponClass.Pistol, nameAr = "مسدس", nameEn = "Pistol", model = "Pistol_1", sound = "shot_pistol",
                    damage = 22, fireRate = 6f, reloadTime = 1.6f, range = 70, spreadHip = 1.8f, spreadAds = .6f,
                    recoilUp = .7f, recoilSide = .2f, adsFov = 60, mag = 12, reserve = 60, auto = false,
                    bodyLen = .16f, barrelLen = .06f, magH = .1f, stockLen = 0f, color = new Color(.1f, .1f, .1f) },
                new WeaponStats { cls = WeaponClass.Shotgun, nameAr = "بندقية صيد", nameEn = "Shotgun", model = "Shotgun_1", sound = "shot_shotgun",
                    damage = 12, pellets = 8, fireRate = 1.2f, reloadTime = 2.6f, range = 40, spreadHip = 4.5f, spreadAds = 3.5f,
                    recoilUp = 4f, recoilSide = .6f, adsFov = 60, mag = 6, reserve = 30, auto = false,
                    bodyLen = .45f, barrelLen = .35f, magH = 0f, stockLen = .25f, color = new Color(.32f, .2f, .1f) },
                new WeaponStats { cls = WeaponClass.Sniper, nameAr = "قناصة", nameEn = "Sniper", model = "SniperRifle_1", sound = "shot_sniper",
                    damage = 95, fireRate = .9f, reloadTime = 3.2f, range = 500, spreadHip = 6f, spreadAds = .05f,
                    recoilUp = 3f, recoilSide = .3f, adsFov = 14, mag = 5, reserve = 25, auto = false, scope = true,
                    bodyLen = .5f, barrelLen = .5f, magH = .07f, stockLen = .28f, color = new Color(.12f, .15f, .1f) },
                new WeaponStats { cls = WeaponClass.AssaultRifle, nameAr = "بندقية ثقيلة", nameEn = "Heavy Rifle", model = "AssaultRifle2_1", sound = "shot_rifle",
                    damage = 34, fireRate = 7.5f, reloadTime = 2.6f, range = 170, spreadHip = 2.4f, spreadAds = .45f,
                    recoilUp = .7f, recoilSide = .22f, adsFov = 50, mag = 30, reserve = 90, auto = true,
                    bodyLen = .4f, barrelLen = .32f, magH = .16f, stockLen = .22f, color = new Color(.18f, .17f, .14f) },
                new WeaponStats { cls = WeaponClass.AssaultRifle, nameAr = "بولباب", nameEn = "Bullpup", model = "Bullpup_1", sound = "shot_rifle",
                    damage = 26, fireRate = 10.5f, reloadTime = 2.1f, range = 140, spreadHip = 2f, spreadAds = .5f,
                    recoilUp = .45f, recoilSide = .15f, adsFov = 54, mag = 35, reserve = 140, auto = true,
                    bodyLen = .5f, barrelLen = .2f, magH = .15f, stockLen = 0f, color = new Color(.15f, .16f, .15f) },
                new WeaponStats { cls = WeaponClass.Pistol, nameAr = "مسدس ثقيل", nameEn = "Revolver", model = "Revolver_1", sound = "shot_pistol",
                    damage = 48, fireRate = 2.2f, reloadTime = 2.4f, range = 90, spreadHip = 1.4f, spreadAds = .3f,
                    recoilUp = 1.6f, recoilSide = .3f, adsFov = 58, mag = 6, reserve = 36, auto = false,
                    bodyLen = .17f, barrelLen = .1f, magH = 0f, stockLen = 0f, color = new Color(.12f, .12f, .12f) },
            };
        }
    }
}
