using UnityEngine;

namespace WarZone
{
    public static class Arsenal
    {
        internal const int First = 10, Count = 27, Sights = 13;
        public static readonly string[] Names = { "ArcticPistol", "AshRifle", "BlackgoldLongshot", "BrassLMG", "CometPDW", "CrimsonShotgun", "EmberSaber", "FrostRail", "IceLongshot", "InfernalRotary", "IvoryLMG", "IvoryLongshot", "IvoryRevolver", "JadeLauncher", "MintSMG", "MoltenRifle", "PlasmaRepeater", "PolarBullpup", "PrismDagger", "RoseAxe", "RubyRifle", "SakuraRifle", "SapphireCarbine", "SunAxe", "VenomBow", "VioletBullpup", "VoltCarbine", "CarbonReflex", "Cobalt", "Crimson", "Dragon", "Glacier", "Nebula", "Obsidian", "PearlReflex", "PopReflex", "Ranger", "Reactor", "Sakura", "Sandstone" };
        internal static readonly string[] Labels = { "المسدس القطبي", "بندقية الرماد", "قناصة الذهب الأسود", "رشاش النحاس", "المذنب", "شوزن القرمز", "سيف الجمر", "مدفع الصقيع", "قناصة الجليد", "الرشاش الدوار", "رشاش العاج", "قناصة العاج", "مسدس العاج", "قاذف اليشم", "رشاش النعناع", "بندقية الحمم", "البلازما", "القطبية", "خنجر المنشور", "فأس الورد", "بندقية الياقوت", "بندقية ساكورا", "كاربين الياقوت", "فأس الشمس", "قوس السم", "البنفسجية", "كاربين البرق", "كربون", "كوبالت", "قرمزي", "التنين", "الجليد", "السديم", "السبج", "اللؤلؤ", "بوب", "الحارس", "المفاعل", "ساكورا", "رملي" };
        static readonly float[] Tips = { 0.342f, 0.64f, 1.009f, 0.876f, 0.427f, 0.808f, 0.779f, 0.99f, 0.985f, 0.847f, 0.858f, 0.911f, 0.338f, 0.617f, 0.451f, 0.673f, 0.671f, 0.518f, 0.35f, 0.801f, 0.674f, 0.702f, 0.596f, 0.801f, 0.579f, 0.574f, 0.62f };
        static readonly float[] Rails = { 0.029f, 0.045f, 0.103f, 0.06f, 0.039f, 0.052f, 0.089f, 0.117f, 0.102f, 0.097f, 0.058f, 0.121f, 0.03f, 0.066f, 0.074f, 0.074f, 0.073f, 0.129f, 0.038f, 0.047f, 0.087f, 0.12f, 0.124f, 0.044f, 0.138f, 0.123f, 0.051f };
        static readonly int[] Power = { 1,8,4,8,4,8,8,1,1,4,4,8,8 };
        internal static int Zoom(int sight) => sight < 0 ? 1 : Power[sight];
        internal static bool Blade(int n) => n == 6 || n == 18 || n == 19 || n == 23;
        internal static bool Mountable(int n) => n >= 0 && n < Count && !Blade(n) && n != 24;
        internal static bool Valid(int n, int sight) => n >= 0 && n < Count &&
            (sight == -1 || (Mountable(n) && sight >= 0 && sight < Sights));

        internal static WeaponStats[] Expand(WeaponStats[] originals)
        {
            if (originals.Length != First) throw new System.InvalidOperationException("Weapon IDs changed");
            System.Array.Resize(ref originals, First + Count);
            for (int i = 0; i < Count; i++) originals[First+i] = Create(i, -1);
            return originals;
        }

        internal static WeaponStats Create(int n, int sight)
        {
            bool blade = Blade(n), bow = n == 24, launcher = n == 13;
            bool pistol = n == 0 || n == 12, sniper = n == 2 || n == 7 || n == 8 || n == 11;
            bool heavy = n == 3 || n == 9 || n == 10, smg = n == 4 || n == 14, shotgun = n == 5;
            int zoom = Zoom(sight);
            int mag = blade || bow || launcher ? 1 : n == 12 ? 6 : pistol ? 15 : sniper ? 6 :
                heavy ? 75 : shotgun ? 8 : smg ? 35 : 30;
            return new WeaponStats {
                series = n, sight = sight, id = "v5_" + Names[n], model = Names[n],
                nameAr = Labels[n], nameEn = Names[n], color = Color.white,
                cls = pistol ? WeaponClass.Pistol : sniper || bow ? WeaponClass.Sniper :
                    smg ? WeaponClass.SMG : shotgun || launcher ? WeaponClass.Shotgun : WeaponClass.AssaultRifle,
                sound = pistol ? "shot_pistol" : smg ? "shot_smg" : sniper ? "shot_sniper" :
                    shotgun || launcher ? "shot_shotgun" : bow ? "bolt" : "shot_rifle",
                damage = blade ? (n == 18 ? 50 : 72) : launcher ? 120 : bow ? 82 : sniper ? 93 :
                    shotgun ? 14 : n == 12 ? 49 : smg ? 22 : heavy ? 34 : 30,
                range = blade ? 1.65f : bow ? 95 : sniper ? 600 : shotgun ? 55 : pistol ? 75 : smg ? 100 : 210,
                mag = mag, reserve = blade ? 0 : bow ? 24 : launcher ? 6 : mag * (heavy ? 3 : 5),
                pellets = shotgun ? 8 : 1, blast = launcher ? 5 : 0,
                auto = !(blade || bow || launcher || shotgun || pistol || sniper),
                fireRate = sniper || bow || launcher ? 1.2f : shotgun ? 1.6f : pistol ? 4 : smg || n == 9 ? 14 : 10,
                reloadTime = heavy ? 4 : bow ? .85f : sniper || launcher ? 3 : pistol ? 1.5f : 2.1f,
                spreadHip = shotgun ? 5 : sniper ? 4 : 2, spreadAds = shotgun ? 3 : sniper ? .035f : .32f,
                recoilUp = sniper ? 2.1f : shotgun || launcher ? 1.5f : bow ? .15f : .48f, recoilSide = .16f,
                adsFov = zoom == 8 ? 9 : zoom == 4 ? 22 : sight >= 0 ? 54 : 60,
                optic = zoom == 8 ? Optic.Scope8 : zoom == 4 ? Optic.Acog : sight < 0 ? Optic.Iron :
                    sight == 8 ? Optic.Holo : Optic.RedDot, scope = zoom > 1,
                stockLen = pistol || blade ? 0 : .21f, bodyLen = Tips[n]*.6f, barrelLen = Tips[n]*.4f,
                magH = blade || bow ? 0 : .12f, hasGrip = true,
                gripR = new Vector3(0, blade ? 0 : -.085f, .065f),
                gripL = new Vector3(-.02f, -.055f, pistol || blade ? .09f : Mathf.Min(.32f, Tips[n]*.66f))
            };
        }

        static GameObject Part(int id)
        {
            string path = "Arsenal/" + Names[id];
            var mesh = Resources.Load<Mesh>(path);
            var mat = Resources.Load<Material>(path + "_PBR") ?? Resources.Load<Material>(path);
            if (!mesh || !mat) return null;
            var go = new GameObject(Names[id]);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            if (mesh.subMeshCount == 2)
            {
                var lens = Resources.Load<Material>(path + "_PBRLens") ?? Resources.Load<Material>(path + "_Lens");
                if (!lens) { Object.Destroy(go); return null; }
                renderer.sharedMaterials = new[] { mat, lens };
            }
            else renderer.sharedMaterial = mat;
            return go;
        }

        // Scope axes pass through local Y=0, including the reflex lens.
        internal static float SightHeight(WeaponStats stats) =>
            stats.series >= 0 && stats.sight >= 0 ? stats.sightHeight : .065f;

        // Eye relief and glass diameter scale together on compact pistol mounts.
        static float MountScale(int n) => n == 0 || n == 12 ? .55f : 1f;
        internal static float ReflexDepth(int n) => .245f * MountScale(n) - .105f;

        internal static GameObject Build(WeaponStats stats, out Transform muzzle)
        {
            muzzle = null;
            int n = stats.series;
            if (!Valid(n, stats.sight)) return null;
            var root = Part(n);
            if (!root) return null;
            if (stats.sight >= 0)
            {
                var optic = Part(Count + stats.sight);
                if (!optic) { Object.Destroy(root); return null; }
                optic.transform.SetParent(root.transform, false);
                var bounds = optic.GetComponent<MeshFilter>().sharedMesh.bounds;
                float scale = MountScale(n);
                optic.transform.localScale = Vector3.one * scale;
                stats.sightHeight = Rails[n] - bounds.min.y * scale - .003f;
                // Keep the optical axis above the weapon's own sights and carry handle.
                float top = root.GetComponent<MeshFilter>().sharedMesh.bounds.max.y;
                float lift = top + .016f * scale - stats.sightHeight;
                if (lift > .001f)
                {
                    var mesh = Resources.Load<Mesh>("Arsenal/OpticRiser");
                    if (!mesh) { Object.Destroy(root); return null; }
                    var spacer = new GameObject("OpticRiser");
                    spacer.transform.SetParent(root.transform, false);
                    spacer.transform.localPosition = new Vector3(0, Rails[n] + .5f * lift - .003f, .105f);
                    spacer.transform.localScale = new Vector3(.032f * scale, lift + .009f, .092f * scale);
                    spacer.AddComponent<MeshFilter>().sharedMesh = mesh;
                    spacer.AddComponent<MeshRenderer>().sharedMaterial = optic.GetComponent<MeshRenderer>().sharedMaterial;
                    stats.sightHeight += lift;
                }
                optic.transform.localPosition = new Vector3(0, stats.sightHeight, .105f);
            }
            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(root.transform, false);
            muzzle.localPosition = Vector3.forward * Tips[n];
            return root;
        }
    }
}
