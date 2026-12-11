using UnityEngine;

namespace WarZone
{
    public static class WeaponProgression
    {
        public const int MaxLevel = 5;

        static string Key(string id)
        {
            return "weapon_level_" + id;
        }

        public static int GetLevel(string id)
        {
            return Mathf.Clamp(PlayerPrefs.GetInt(Key(id), 1), 1, MaxLevel);
        }

        public static int Upgrade(string id)
        {
            int level = GetLevel(id);
            if (level >= MaxLevel) return level;

            level++;
            PlayerPrefs.SetInt(Key(id), level);
            PlayerPrefs.Save();
            return level;
        }

        public static void Apply(WeaponStats stats)
        {
            if (stats == null || string.IsNullOrEmpty(stats.id)) return;

            int level = GetLevel(stats.id);
            int step = level - 1;

            stats.damage *= 1f + step * .10f;
            stats.range *= 1f + step * .06f;
            stats.spreadHip *= 1f - step * .07f;
            stats.spreadAds *= 1f - step * .08f;
            stats.recoilUp *= 1f - step * .08f;
            stats.recoilSide *= 1f - step * .08f;
            stats.reloadTime *= 1f - step * .045f;

            if (stats.optic == Optic.Scope8)
                stats.adsFov = Mathf.Max(6f, stats.adsFov - step * .6f);
            else if (stats.optic == Optic.Acog)
                stats.adsFov = Mathf.Max(15f, stats.adsFov - step * 1.2f);

            stats.mag += step * (stats.scope ? 1 : 2);
            stats.reserve += step * 10;
        }
    }
}
