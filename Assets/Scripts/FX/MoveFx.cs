using UnityEngine;

namespace WarZone
{
    /// مؤثرات حركة اللاعب المحلي: بصمة الخطوات ومسار الجري. الاختيار يُحفظ في PlayerPrefs،
    /// والافتراضي «بدون» حتى لا يتغير شكل اللعبة إلا بطلب اللاعب.
    internal static class MoveFx
    {
        struct Step
        {
            internal string name;
            internal SheetDef def;
            internal int first, count;
            internal float size, life;
            internal Color tint;
        }

        static SheetDef D(string key, int cols, int rows) => new SheetDef(key, cols, rows);
        static readonly Color W = Color.white;

        static readonly Step[] steps =
        {
            new Step { name = "أورورا",          def = D("walk_aurora", 8, 1),       first = 0, count = 8, size = 1.05f, life = .8f,  tint = W },
            new Step { name = "نار",             def = D("walk_fire", 8, 1),         first = 0, count = 8, size = 1.0f,  life = .75f, tint = W },
            new Step { name = "جرافيتي",         def = D("walk_graffiti", 8, 1),     first = 0, count = 8, size = 1.0f,  life = .8f,  tint = W },
            new Step { name = "جليد",            def = D("walk_ice", 8, 1),          first = 0, count = 8, size = 1.05f, life = .8f,  tint = W },
            new Step { name = "أجنحة زرقاء",     def = D("walk_blue_wings", 8, 1),   first = 0, count = 8, size = 1.3f,  life = .8f,  tint = W },
            new Step { name = "دائرة ذهبية",     def = D("walk_gold_circle", 8, 1),  first = 0, count = 8, size = 1.0f,  life = .8f,  tint = W },
            new Step { name = "نجوم بنفسجية",    def = D("walk_stars", 8, 1),        first = 0, count = 8, size = 1.0f,  life = .8f,  tint = W },
            new Step { name = "مثلثات صفراء",    def = D("walk_triangles", 8, 1),    first = 0, count = 8, size = 1.0f,  life = .8f,  tint = W },
            new Step { name = "أجنحة الشفق",     def = D("walk_aurora_wings", 8, 1), first = 0, count = 8, size = 1.3f,  life = .8f,  tint = W },
            new Step { name = "أجنحة ذهبية",     def = D("walk_gold_wings", 8, 1),   first = 0, count = 8, size = 1.3f,  life = .8f,  tint = W },
            Empty(),
            Empty(),
            Empty(),
            Empty()
        };

        // بصمة التوهج (صفّان: سماوي وذهبي) تتشارك الخامة نفسها: صف لكل لون.
        static Step Empty() => default;
        static bool glowReady;
        static void EnsureGlow()
        {
            if (glowReady) return;
            glowReady = true;
            var glow = D("step_glow", 8, 2);
            var wings = D("step_glow_wings", 8, 2);
            steps[10] = new Step { name = "توهج سماوي",        def = glow,  first = 0, count = 8, size = .95f, life = .8f, tint = W };
            steps[11] = new Step { name = "توهج ذهبي",         def = glow,  first = 8, count = 8, size = .95f, life = .8f, tint = W };
            steps[12] = new Step { name = "توهج مجنح أزرق",    def = wings, first = 0, count = 8, size = 1.3f, life = .8f, tint = W };
            steps[13] = new Step { name = "توهج مجنح ذهبي",    def = wings, first = 8, count = 8, size = 1.3f, life = .8f, tint = W };
        }

        struct Trail
        {
            internal string name;
            internal SheetDef def;
            internal int count;
            internal float width, height, life;
        }

        static readonly Trail[] trails =
        {
            new Trail { name = "لهب ذهبي",   def = D("trail_flame", 8, 1),   count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "جليد",       def = D("trail_ice", 8, 1),     count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "ريش طاقة",   def = D("trail_feather", 8, 1), count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "دخان مظلم",  def = D("trail_smoke", 8, 1),   count = 8, width = 1.8f, height = 1.8f, life = .9f },
            new Trail { name = "نار واقعية", def = null,                     count = 32, width = 2.4f, height = 1.35f, life = 1f }
        };

        // ---- الاختيار (-1 = بدون) ----
        const string StepKey = "fx_step", TrailKey = "fx_trail";
        static int stepChoice = int.MinValue, trailChoice = int.MinValue;

        internal static int StepCount { get { EnsureGlow(); return steps.Length; } }
        internal static int TrailCount => trails.Length;
        internal static string StepName(int i) { EnsureGlow(); return i < 0 ? "بدون" : steps[i].name; }
        internal static string TrailName(int i) => i < 0 ? "بدون" : trails[i].name;

        internal static int StepChoice
        {
            get
            {
                if (stepChoice == int.MinValue) stepChoice = Mathf.Clamp(PlayerPrefs.GetInt(StepKey, -1), -1, StepCount - 1);
                return stepChoice;
            }
            set { stepChoice = Mathf.Clamp(value, -1, StepCount - 1); PlayerPrefs.SetInt(StepKey, stepChoice); PlayerPrefs.Save(); }
        }

        internal static int TrailChoice
        {
            get
            {
                if (trailChoice == int.MinValue) trailChoice = Mathf.Clamp(PlayerPrefs.GetInt(TrailKey, -1), -1, TrailCount - 1);
                return trailChoice;
            }
            set { trailChoice = Mathf.Clamp(value, -1, TrailCount - 1); PlayerPrefs.SetInt(TrailKey, trailChoice); PlayerPrefs.Save(); }
        }

        // ---- التشغيل ----

        /// بصمة تحت القدم عند كل خطوة (تُستدعى من GroundContactFx للاعب المحلي).
        internal static void FootStep(Vector3 at, Vector3 normal, Vector3 motion, bool run)
        {
            int choice = StepChoice;
            if (choice < 0 || AdaptiveGraphics.ActiveQuality < 1) return;
            var st = steps[choice];
            if (st.def == null) return;
            Vector3 dir = motion.sqrMagnitude > 1e-6f ? motion : Vector3.forward;
            SheetFx.GroundMark(st.def, at, normal, dir, st.size * (run ? 1.12f : 1f), st.life, st.tint, st.first, st.count);
        }

        static float nextTrail;

        /// مسار خلف اللاعب أثناء الجري والقفز والانزلاق (يُستدعى كل إطار للاعب المحلي).
        internal static void RunTrail(Vector3 feet, Vector3 delta, float dt, bool airborne)
        {
            int choice = TrailChoice;
            if (choice < 0 || dt <= 0f || AdaptiveGraphics.ActiveQuality < 1) return;
            delta.y = 0f;
            float speed = delta.magnitude / dt;
            if (speed < (airborne ? 3.2f : 4.4f) || Time.time < nextTrail) return;
            nextTrail = Time.time + (AdaptiveGraphics.ActiveQuality >= 2 ? .11f : .17f);
            var tr = trails[choice];
            var def = tr.def ?? SheetFx.FireTrail;
            Vector3 back = -delta.normalized;
            Vector3 pos = feet + back * .35f + Vector3.up * (tr.height * .5f + .12f);
            SheetFx.Puff(def, pos, tr.width, tr.height, tr.life, Color.white, 0, tr.count);
        }
    }
}
