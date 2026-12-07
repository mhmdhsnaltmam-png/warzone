using UnityEngine;

namespace WarZone
{
    public enum WeaponClass { AssaultRifle, Sniper, Pistol, Shotgun, SMG }

    public class WeaponStats
    {
        public string id;
        public WeaponClass cls;
        public string nameAr, nameEn, sound, model;
        public float damage, fireRate, reloadTime, range;
        public float spreadHip, spreadAds, recoilUp, recoilSide, adsFov;
        public int mag, reserve, pellets = 1;
        public bool auto, scope;
        public float bodyLen, barrelLen, magH, stockLen;
        public Color color;

        public static WeaponStats[] CreateAll()
        {
            return new[]
            {
                new WeaponStats
                {
                    id = "m4_ice",
                    cls = WeaponClass.AssaultRifle,
                    nameAr = "M4 الجليدية",
                    nameEn = "M4 Ice",
                    model = "AssaultRifle_1",
                    sound = "shot_rifle",
                    damage = 30f,
                    fireRate = 10f,
                    reloadTime = 2.1f,
                    range = 180f,
                    spreadHip = 2f,
                    spreadAds = .4f,
                    recoilUp = .48f,
                    recoilSide = .14f,
                    adsFov = 48f,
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
                    model = "SniperRifle_1",
                    sound = "shot_sniper",
                    damage = 100f,
                    fireRate = 1f,
                    reloadTime = 3f,
                    range = 600f,
                    spreadHip = 5f,
                    spreadAds = .03f,
                    recoilUp = 2.7f,
                    recoilSide = .22f,
                    adsFov = 14f,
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
            };
        }
    }
}
