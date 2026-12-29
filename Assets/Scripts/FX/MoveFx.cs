using UnityEngine;

namespace WarZone
{
    /// مؤثرات حركة اللاعبين: بصمة الخطوات ومسار الجري. الاختيار يُحفظ في PlayerPrefs،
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
            Empty(),
            new Step { name="نار ذهبية واقعية", def=D("sole_fire",4,4), count=16, size=.65f, life=.72f, tint=W },
            new Step { name="جليد سماوي واقعي", def=D("sole_ice",4,4), count=16, size=.67f, life=.81f, tint=W },
            new Step { name="برق أحمر", def=D("sole_red",4,4), count=16, size=.68f, life=.62f, tint=W },
            new Step { name="دخان الظل البنفسجي", def=D("sole_shadow",4,4), count=16, size=.71f, life=.94f, tint=W }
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

        static readonly SheetDef iceMist = D("trail_ice", 8, 1), smoke = D("trail_smoke", 8, 1);
        static readonly Trail[] trails =
        {
            new Trail { name = "لهب ذهبي",   def = D("trail_flame", 8, 1),   count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "جليد",       def = iceMist,     count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "ريش طاقة",   def = D("trail_feather", 8, 1), count = 8, width = 1.6f, height = 1.6f, life = .8f },
            new Trail { name = "دخان مظلم",  def = smoke,   count = 8, width = 1.8f, height = 1.8f, life = .9f },
            new Trail { name = "نار واقعية", def = null,                     count = 32, width = 2.4f, height = 1.35f, life = 1f },
            new Trail { name="جري النار الذهبية", def=SheetFx.FireTrail, count=32, width=1.2f, height=.76f, life=.55f },
            new Trail { name="جري الجليد السماوي", def=iceMist, count=8, width=.95f, height=.74f, life=.48f },
            new Trail { name="جري البرق الأحمر", count=0 },
            new Trail { name="جري الظل البنفسجي", def=smoke, count=8, width=1.3f, height=1.45f, life=.66f }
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
            set { stepChoice = Mathf.Clamp(value, -1, StepCount - 1); PlayerPrefs.SetInt(StepKey, stepChoice); PlayerPrefs.Save(); Prime(); }
        }

        internal static int TrailChoice
        {
            get
            {
                if (trailChoice == int.MinValue) trailChoice = Mathf.Clamp(PlayerPrefs.GetInt(TrailKey, -1), -1, TrailCount - 1);
                return trailChoice;
            }
            set { trailChoice = Mathf.Clamp(value, -1, TrailCount - 1); PlayerPrefs.SetInt(TrailKey, trailChoice); PlayerPrefs.Save(); Prime(); }
        }

        internal static void SelectPair(int preset)
        {
            if (preset < -1 || preset > 3) return;
            stepChoice = preset < 0 ? -1 : 14 + preset;
            trailChoice = preset < 0 ? -1 : 5 + preset;
            PlayerPrefs.SetInt(StepKey, stepChoice);
            PlayerPrefs.SetInt(TrailKey, trailChoice);
            PlayerPrefs.Save();
            Prime();
        }

        // ---- التشغيل ----

        /// بصمة تحت القدم عند كل خطوة (تُستدعى من GroundContactFx لكل لاعب).
        internal static void FootStep(Vector3 at, Vector3 normal, Vector3 motion, bool run, bool left, int choice)
        {
            if (choice < 0 || choice >= StepCount) return;
            var st = steps[choice];
            if (st.def == null) return;
            Vector3 dir = motion.sqrMagnitude > 1e-6f ? motion : Vector3.forward;
            SheetFx.GroundMark(st.def, at, normal, dir, st.size * (run ? 1.12f : 1f), st.life, st.tint, st.first, st.count, left && choice >= 14);
        }

        internal static void Prime()
        {
            EnsureGlow();
            if (StepChoice >= 0) _ = steps[StepChoice].def.Material;
            if (TrailChoice >= 0 && TrailChoice != 7) _ = (trails[TrailChoice].def ?? SheetFx.FireTrail).Material;
        }

        internal static void Release()
        {
            foreach (var step in steps) step.def?.Release();
            foreach (var trail in trails) trail.def?.Release();
        }

        // 19 foot settings (including off) x 10 trail settings fit in one byte.
        internal static byte Selection => (byte)(StepChoice + 1 + 19 * (TrailChoice + 1));

        /// مسار خلف اللاعب أثناء الجري والقفز والانزلاق (يُستدعى كل إطار لكل لاعب).
        internal static void RunTrail(Vector3 feet, Vector3 delta, float dt, bool airborne,
            Transform chest, int choice, bool remote, ref float nextTrail)
        {
            if (choice < 0 || choice >= TrailCount || dt <= 0f) return;
            delta.y = 0f;
            float speed = delta.magnitude / dt;
            if (Fx.DistanceSquared(feet) > (remote ? 400f : 900f) || speed < (airborne ? 3.2f : .65f) || speed > 18f) return;
            Vector3 back = -delta.normalized;
            if (chest && (chest.position - feet).sqrMagnitude > 6.25f) chest = null;
            Vector3 anchor = chest ? chest.position : feet + Vector3.up * 1.1f;
            Vector3 pos = anchor + back * .32f;
            // The continuous lightning history belongs to the local runner only.
            if (choice == 7 && !remote) SheetFx.Lightning(pos);
            if (Time.time < nextTrail && nextTrail - Time.time <= .5f) return;
            int tier = AdaptiveGraphics.ActiveQuality;
            float interval = remote ? .32f : tier == 0 ? .27f : tier == 1 ? .17f : .11f;
            nextTrail = Time.time + (speed < 4.4f ? Mathf.Max(.29f, interval) : interval);
            var tr = trails[choice];
            var def = tr.def ?? SheetFx.FireTrail;
            int first = def == SheetFx.FireTrail ? 1 : 0;
            if (choice == 7)
            {
                def = steps[16].def;
                tr.width = .66f; tr.height = .85f; tr.life = .37f; tr.count = 16;
                first = 0;
            }
            if (choice >= 5)
            {
                Color tint = choice == 8 ? new Color(.74f,.32f,1f,.72f) :
                    choice == 6 ? new Color(.68f,.95f,1f,.68f) : new Color(1f,.88f,.65f,.74f);
                if (choice == 7) tint = Color.white;
                var wisp = SheetFx.Spawn(def,SheetFx.Face.Upright,pos,tr.width,tr.height,tr.life,tint,.5f,.5f,first,tr.count-first);
                if (wisp != null)
                {
                    wisp.anchor = chest;
                    wisp.offset = pos - anchor;
                    wisp.vel = back * .85f + Vector3.up * (choice == 8 ? .58f : .25f);
                    wisp.fadeIn = .045f;
                    wisp.fadeOut = tr.life * .5f;
                }
            }
            else
            {
                var puff = SheetFx.Spawn(def, SheetFx.Face.Camera, pos, tr.width, tr.height, tr.life,
                    Color.white, .5f, .5f, first, tr.count-first);
                if (puff == null) return;
                puff.anchor = chest;
                puff.offset = pos - anchor;
                puff.fadeOut = tr.life * .35f;
            }
        }
    }
}
