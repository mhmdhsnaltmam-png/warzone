using UnityEngine;

namespace WarZone
{
    // The V5 arsenal was removed. This inert stub keeps the old call sites compiling
    // (no series weapons, no mountable sights) and the network wire format unchanged.
    public static class Arsenal
    {
        internal const int First = 11, Count = 0, Sights = 0;
        public static readonly string[] Names = new string[0];
        internal static int Zoom(int sight) => 1;
        internal static bool Blade(int n) => false;
        internal static bool Mountable(int n) => false;
        internal static bool Valid(int n, int sight) => false;
        internal static WeaponStats[] Expand(WeaponStats[] originals) => originals;
        internal static WeaponStats Create(int n, int sight) => null;
        internal static float SightHeight(WeaponStats stats) => .065f;
        internal static float ReflexDepth(int n) => 0f;
        internal static GameObject Build(WeaponStats stats, out Transform muzzle) { muzzle = null; return null; }
    }
}
