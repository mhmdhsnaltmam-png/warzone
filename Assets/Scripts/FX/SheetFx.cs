using UnityEngine;

namespace WarZone
{
    /// شبكة إطارات (sprite sheet) محمّلة من Resources/FxSheets. الخامة تُنشأ مرة واحدة عند أول استعمال.
    internal sealed class SheetDef
    {
        internal readonly string key;
        internal readonly int cols, rows;
        internal readonly bool casing;
        Material material;
        bool tried;

        internal SheetDef(string key, int cols, int rows)
        {
            casing = key.StartsWith("shell_", System.StringComparison.Ordinal);
            this.key = key; this.cols = cols; this.rows = rows;
        }

        internal void Release()
        {
            if (material) Object.Destroy(material);
            material = null;
            tried = false;
        }

        internal int Frames => cols * rows;

        internal Material Material
        {
            get
            {
                if (tried) return material;
                tried = true;
                var tex = Resources.Load<Texture2D>("FxSheets/" + key);
                bool plate = key.StartsWith("sole_", System.StringComparison.Ordinal);
                bool light = plate || key == "muzzle" || key == "explosion";
                Shader shader = light ? Resources.Load<Shader>("Shaders/SheetLight") : null;
                bool custom = shader && shader.isSupported && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                if (!custom && !plate) shader = Shader.Find("Sprites/Default");
                if (plate && !custom) return null;
                if (tex && shader)
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    material = new Material(shader) { mainTexture = tex, name = "Sheet " + key };
                    if (custom)
                    {
                        var blend = plate ? UnityEngine.Rendering.BlendMode.OneMinusSrcColor :
                            UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha;
                        material.SetFloat("_Dest", (float)blend);
                        material.SetFloat("_Smoke", key == "explosion" ? 1f : 0f);
                        material.SetFloat("_BlackPlate", plate ? 1f : 0f);
                    }
                }
                else Debug.LogWarning("WAR ZONE: effect sheet unavailable: " + key);
                return material;
            }
        }
    }

    /// مؤثرات الإطارات المتتابعة (وميض الفوهة، الانفجار، الفوارغ، آثار الحركة).
    /// كل مؤثر لوح (quad) مُعاد استعماله من مجمّع ثابت العدد: لا إنشاء عناصر أثناء اللعب،
    /// وتُحدَّث إحداثيات الإطار في الشبكة فقط (4 رؤوس).
    [DefaultExecutionOrder(250)]
    internal sealed class SheetFx : MonoBehaviour
    {
        internal enum Face
        {
            Camera,   // موازٍ لمستوى الكاميرا
            Axis,     // المحور +X على اتجاه معيّن (وميض الفوهة)
            Upright,  // عمودي: الأعلى = أعلى العالم، يواجه الكاميرا
            Ground    // مسطّح على السطح، الأعلى = اتجاه الحركة
        }

        internal sealed class Inst
        {
            internal Transform t, muzzle;
            internal Mesh mesh;
            internal MeshRenderer renderer;
            internal bool active;
            internal Transform anchor;
            internal Vector3 offset;
            internal SheetDef def;
            internal Face face;
            internal float born, life, fadeIn, fadeOut, cycles = 1f;
            internal int first, count;
            internal Vector3 pos, vel, axis, normal = Vector3.up;
            internal float gravity, floorY = -1e9f;
            internal bool landed, flipX, bounced;
            internal Color tint = Color.white;
            internal int lastFrame = -1;
            internal float lastAlpha = -1f;
            internal readonly Vector3[] verts = new Vector3[4];
            internal readonly Vector2[] uv = new Vector2[4];
            internal readonly Color32[] colors = new Color32[4];
        }

        // ---- الشبكات ----
        internal static readonly SheetDef Muzzle = new SheetDef("muzzle", 5, 4);
        internal static readonly SheetDef Explosion = new SheetDef("explosion", 8, 8);
        internal static readonly SheetDef ShellEject = new SheetDef("shelleject", 6, 4);
        internal static readonly SheetDef FireTrail = new SheetDef("firetrail", 8, 4);
        internal static readonly SheetDef[] Shells =
        {
            new SheetDef("shell_762a", 8, 4), new SheetDef("shell_762b", 8, 4), new SheetDef("shell_762c", 8, 4),
            new SheetDef("shell_9mm", 8, 4),
            new SheetDef("shell_308a", 8, 4), new SheetDef("shell_308b", 8, 4), new SheetDef("shell_308c", 8, 4),
            new SheetDef("shell_40a", 8, 4), new SheetDef("shell_40b", 8, 4)
        };

        const int Limit = 28;
        static readonly Inst[] pool = new Inst[Limit];
        static SheetFx driver;
        static Camera cam;
        SprintArc arc;
        internal static void Lightning(Vector3 point)
        {
            if (driver && driver.arc && Near(point, 30f)) driver.arc.Track(point);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Prepare()
        {
            Ensure();
            MoveFx.Prime();
            if (AdaptiveGraphics.ActiveQuality > 0)
            {
                _ = Muzzle.Material;
                _ = Explosion.Material;
                _ = ShellEject.Material;
                if (AdaptiveGraphics.ActiveQuality >= 2)
                    foreach (var shell in Shells) _ = shell.Material;
            }
            for (int i = 0; i < Limit; i++)
                if (pool[i] == null) Make(i);
        }

        static void Ensure()
        {
            if (driver) return;
            var go = new GameObject("WAR ZONE Sheet FX");
            Object.DontDestroyOnLoad(go);
            driver = go.AddComponent<SheetFx>();
            driver.arc = go.AddComponent<SprintArc>();
            driver.arc.Prepare();
            for (int i = 0; i < Limit; i++) pool[i] = null;
        }

        void OnDestroy()
        {
            if (driver != this) return;
            driver = null;
            cam = null;
            Muzzle.Release();
            Explosion.Release();
            ShellEject.Release();
            FireTrail.Release();
            foreach (var shell in Shells) shell.Release();
            MoveFx.Release();
            for (int i = 0; i < Limit; i++)
            {
                if (pool[i] != null && pool[i].mesh) Destroy(pool[i].mesh);
                pool[i] = null;
            }
        }

        static Inst Make(int index)
        {
            var go = new GameObject("Sheet " + index);
            go.transform.SetParent(driver.transform, false);
            var inst = new Inst { t = go.transform };
            inst.mesh = new Mesh { name = "Sheet quad" };
            inst.mesh.MarkDynamic();
            inst.mesh.vertices = inst.verts;
            inst.mesh.uv = inst.uv;
            inst.mesh.colors32 = inst.colors;
            inst.mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };

            go.AddComponent<MeshFilter>().sharedMesh = inst.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            inst.renderer = r;
            go.SetActive(false);
            pool[index] = inst;
            return inst;
        }

        static Inst Acquire(bool decorative)
        {
            Ensure();
            int oldest = -1; float oldestBorn = float.MaxValue;
            for (int i = 0; i < Limit; i++)
            {
                var p = pool[i];
                if (p == null) return Make(i);
                if (!p.active) return p;
                if (decorative && (p.def == Muzzle || p.def == Explosion)) continue;
                if (p.born < oldestBorn) { oldestBorn = p.born; oldest = i; }
            }
            return oldest >= 0 ? pool[oldest] : null;
        }

        /// ينشئ مؤثراً. pivot: موضع نقطة الارتباط داخل الإطار (0..1) بالنسبة لأسفل-يسار الإطار.
        internal static Inst Spawn(SheetDef def, Face face, Vector3 pos, float width, float height, float life,
            Color tint, float pivotX = .5f, float pivotY = .5f, int first = 0, int count = -1)
        {
            if (def == null || life <= 0f) return null;
            var mat = def.Material;
            if (mat == null) return null;
            var inst = Acquire(def != Muzzle && def != Explosion);
            if (inst == null) return null;
            inst.def = def;
            inst.muzzle = null;
            inst.anchor = null;
            inst.face = face;
            inst.pos = pos;
            inst.vel = Vector3.zero;
            inst.axis = Vector3.forward;
            inst.normal = Vector3.up;
            inst.gravity = 0f;
            inst.floorY = -1e9f;
            inst.landed = inst.bounced = false;
            inst.flipX = false;
            inst.cycles = 1f;
            inst.fadeIn = 0f;
            inst.fadeOut = 0f;
            inst.born = Time.time;
            inst.life = life;
            inst.first = Mathf.Clamp(first, 0, def.Frames - 1);
            inst.count = count > 0 ? Mathf.Min(count, def.Frames - inst.first) : def.Frames - inst.first;
            inst.tint = tint;
            inst.lastFrame = -1;
            inst.lastAlpha = -1f;
            inst.verts[0] = new Vector3(-pivotX * width, -pivotY * height, 0);
            inst.verts[1] = new Vector3((1f - pivotX) * width, -pivotY * height, 0);
            inst.verts[2] = new Vector3((1f - pivotX) * width, (1f - pivotY) * height, 0);
            inst.verts[3] = new Vector3(-pivotX * width, (1f - pivotY) * height, 0);
            inst.mesh.vertices = inst.verts;
            inst.mesh.bounds = new Bounds((inst.verts[0] + inst.verts[2]) * .5f, new Vector3(width, height, .04f));
            inst.renderer.sharedMaterial = mat;
            inst.t.position = pos;
            inst.active = true;
            inst.t.gameObject.SetActive(true);
            SetFrame(inst, inst.first, 1f);
            return inst;
        }

        static void SetFrame(Inst s, int frame, float alpha)
        {
            var d = s.def;
            int col = frame % d.cols, row = frame / d.cols;
            const float inset = .0012f;
            float u0 = (float)col / d.cols + inset, u1 = (float)(col + 1) / d.cols - inset;
            float v0 = 1f - (float)(row + 1) / d.rows + inset, v1 = 1f - (float)row / d.rows - inset;
            // Central 168x168 window of the original 384x216 cell. No cropped rim.
            if (d.casing)
            {
                float u = (col + .5f) / d.cols, v = 1f - (row + .5f) / d.rows;
                u0 = u - 84f / 3072f; u1 = u + 84f / 3072f;
                v0 = v - 84f / 864f; v1 = v + 84f / 864f;
            }
            if (s.flipX) { float tmp = u0; u0 = u1; u1 = tmp; }
            s.uv[0] = new Vector2(u0, v0); s.uv[1] = new Vector2(u1, v0);
            s.uv[2] = new Vector2(u1, v1); s.uv[3] = new Vector2(u0, v1);
            s.mesh.uv = s.uv;
            s.lastFrame = frame;
            SetAlpha(s, alpha);
        }

        static void SetAlpha(Inst s, float alpha)
        {
            var c = new Color(s.tint.r, s.tint.g, s.tint.b, s.tint.a * alpha);
            Color32 c32 = c;
            for (int i = 0; i < 4; i++) s.colors[i] = c32;
            s.mesh.colors32 = s.colors;
            s.lastAlpha = alpha;
        }

        static void Deactivate(Inst s)
        {
            s.active = false;
            s.anchor = null;
            s.muzzle = null;
            s.t.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
            if (!cam) return;
            float dt = Time.deltaTime, now = Time.time;
            Quaternion camRot = cam.transform.rotation;
            Vector3 f = cam.transform.forward;
            for (int i = 0; i < Limit; i++)
            {
                var s = pool[i];
                if (s == null || !s.active) continue;
                float age = now - s.born;
                if (age >= s.life) { Deactivate(s); continue; }

                if (s.def == Muzzle)
                {
                    if (!s.muzzle || !s.muzzle.gameObject.activeInHierarchy) { Deactivate(s); continue; }
                    s.pos = s.muzzle.position;
                    s.axis = s.muzzle.forward;
                }
                if (s.anchor && age < .13f)
                {
                    Vector3 target = s.anchor.position + s.offset;
                    if (!s.anchor.gameObject.activeInHierarchy || (target - s.pos).sqrMagnitude > 4f)
                    { Deactivate(s); continue; }
                    s.pos = target;
                }
                else if (s.gravity != 0f && !s.landed)
                {
                    // Integrate the ballistic interval only since this case was emitted.
                    float step = Mathf.Min(age, dt);
                    s.pos += s.vel * step - Vector3.up * (.5f * s.gravity * step * step);
                    s.vel.y -= s.gravity * step;
                    if (s.pos.y <= s.floorY)
                    {
                        s.pos.y = s.floorY;
                        if (s.vel.y < -1.8f && !s.bounced)
                        {
                            s.vel = new Vector3(s.vel.x * .38f, -s.vel.y * .26f, s.vel.z * .38f);
                            s.bounced = true;
                        }
                        else { s.landed = true; s.vel = Vector3.zero; }
                    }
                }
                else if (!s.landed) s.pos += s.vel * Mathf.Min(age, dt);

                if (!s.landed || s.lastFrame < 0)
                {
                    float u = Mathf.Clamp01(age / s.life);
                    int idx = s.cycles > 1f
                        ? (int)(u * s.cycles * s.count) % s.count
                        : Mathf.Min(s.count - 1, (int)(u * s.count));
                    int frame = s.first + idx;
                    if (frame != s.lastFrame) SetFrame(s, frame, s.lastAlpha);
                }

                float alpha = 1f;
                if (s.fadeIn > 0f) alpha = Mathf.Min(alpha, age / s.fadeIn);
                if (s.fadeOut > 0f) alpha = Mathf.Min(alpha, (s.life - age) / s.fadeOut);
                alpha = Mathf.Clamp01(alpha);
                if (Mathf.Abs(alpha - s.lastAlpha) > .02f) SetAlpha(s, alpha);

                Quaternion rot;
                switch (s.face)
                {
                    case Face.Axis:
                    {
                        Vector3 a = Vector3.ProjectOnPlane(s.axis, f);
                        if (a.sqrMagnitude < 1e-4f) a = cam.transform.right;
                        a.Normalize();
                        rot = Quaternion.LookRotation(f, Vector3.Cross(f, a));
                        break;
                    }
                    case Face.Upright:
                    {
                        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, f);
                        if (up.sqrMagnitude < 1e-4f) up = cam.transform.up;
                        rot = Quaternion.LookRotation(f, up.normalized);
                        break;
                    }
                    case Face.Ground:
                    {
                        Vector3 fwd = Vector3.ProjectOnPlane(s.axis, s.normal);
                        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(Vector3.forward, s.normal);
                        rot = Quaternion.LookRotation(-s.normal, fwd.normalized);
                        break;
                    }
                    default:
                        rot = camRot;
                        break;
                }
                s.t.SetPositionAndRotation(s.pos, rot);
            }
        }

        // ---------------------------------------------------------------- واجهات الاستعمال

        static bool Near(Vector3 p, float meters) => Fx.DistanceSquared(p) <= meters * meters;

        /// وميض جانبي عند الفوهة. يعيد false إن لم تتوفر الشبكة فيُستعمل المؤثر البرمجي.
        internal static bool MuzzleFlash(Transform muzzle, float length, Color tint, bool fast)
        {
            if (!muzzle) return false;
            Vector3 pos = muzzle.position;
            if (!Near(pos, 80f)) return true;   // بعيد: لا يستحق رسماً ولا بديلاً
            // الإطاران الأولان فارغان في الشبكة؛ الوميض يبدأ من الحافة اليسرى للإطار (x≈.04).
            var s = Spawn(Muzzle, Face.Axis, pos, length / .9f, length / .9f, fast ? .075f : .11f, tint,
                .04f, .47f, 2, 18);
            if (s == null) return false;
            s.muzzle = muzzle;
            s.axis = muzzle.forward;
            return true;
        }

        /// كرة نار الانفجار (قاعدتها على الأرض).
        internal static bool Blast(Vector3 groundPoint, float height)
        {
            if (!Near(groundPoint, 220f)) return true;
            float width = height * (256f / 448f);
            var s = Spawn(Explosion, Face.Upright, groundPoint + Vector3.up * .05f, width, height, 1.5f,
                Color.white, .5f, .06f);
            if (s == null) return false;
            s.fadeOut = .3f;
            return true;
        }

        /// ظرف فارغ يتطاير ويسقط ثم يرتاح على الأرض ويتلاشى.
        internal static void Shell(SheetDef def, Vector3 pos, Vector3 velocity, float size)
        {
            if (!Near(pos, 24f)) return;
            var s = Spawn(def, Face.Camera, pos, size, size, 1.35f, Color.white);
            if (s == null) return;
            s.vel = velocity;
            s.gravity = 9.8f;
            s.cycles = 2.5f;
            s.fadeOut = .35f;
            float floor = float.NegativeInfinity;
            if (Physics.Raycast(pos, Vector3.down, out var hit, 2.4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                floor = hit.point.y + size * .35f;
            if (float.IsNegativeInfinity(floor))
            {
                // A case leaving a bridge must not come to rest in mid-air.
                s.life = .75f;
                s.fadeOut = .28f;
            }
            s.floorY = floor;
        }

        /// خروج ظرف مرسوم مسبقاً (مسار كامل داخل الإطارات) للأجهزة الأضعف.
        internal static void ShellSprite(Vector3 pos, Vector3 side)
        {
            if (!Near(pos, 24f)) return;
            const float width = .55f;
            var s = Spawn(ShellEject, Face.Upright, pos, width, width, .9f, Color.white, .23f, .36f);
            if (s == null) return;
            s.fadeOut = .25f;
            var c = cam ? cam : Camera.main;
            s.flipX = c && Vector3.Dot(side, c.transform.right) < 0f;
            if (s.flipX) SetFrame(s, s.first, 1f);
        }

        // تنويع بصري حتمي (بدون UnityEngine.Random كي لا يتأثر انتشار الرصاص ولا المحاكاة).
        internal static float Variation(int salt)
        {
            uint h = (uint)(Time.frameCount * 73856093) ^ (uint)(salt * 19349663);
            h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }

        /// ظرف فارغ يخرج من فتحة الإخراج عند كل طلقة (محلي فقط).
        internal static void EjectShell(Transform muzzle, WeaponStats s)
        {
            if (!muzzle || s == null) return;
            int tier = AdaptiveGraphics.ActiveQuality;
            if (!Near(muzzle.position, 25f) || tier < 1 || Arsenal.Blade(s.series) || s.blast > 0f || s.cls == WeaponClass.Shotgun || s.id == "energy") return;
            float v = Variation(1), w = Variation(2);
            SheetDef def; float port, size;
            switch (s.cls)
            {
                case WeaponClass.Sniper: def = Shells[4 + (int)(v * 2.99f)]; port = .46f; size = .105f; break;
                case WeaponClass.Pistol: def = Shells[v < .5f ? 3 : 7 + (w < .5f ? 0 : 1)]; port = .12f; size = .075f; break;
                case WeaponClass.SMG: def = Shells[3]; port = .2f; size = .08f; break;
                default: def = Shells[(int)(v * 2.99f)]; port = .34f; size = .09f; break;
            }
            Vector3 fwd = muzzle.forward, right = muzzle.right;
            Vector3 pos = muzzle.position - fwd * port + right * .03f - muzzle.up * .02f;
            if (tier >= 2)
                Shell(def, pos, right * (1.9f + w * .8f) + muzzle.up * (1.5f + v * .7f) - fwd * (.25f + w * .3f), size);
            else
                ShellSprite(pos, right);
        }

        /// أثر على الأرض (بصمة الخطوة).
        internal static void GroundMark(SheetDef def, Vector3 pos, Vector3 normal, Vector3 forward, float size,
            float life, Color tint, int first, int count, bool mirror = false)
        {
            if (!Near(pos, 30f)) return;
            var s = Spawn(def, Face.Ground, pos + normal * .025f, size, size, life, tint, .5f, .5f, first, count);
            if (s == null) return;
            if (mirror)
            {
                s.flipX = true;
                SetFrame(s, s.first, 1f);
            }
            s.normal = normal;
            s.axis = forward;
            s.fadeOut = life * .3f;
        }

        /// لوح يواجه الكاميرا يبقى في مكانه بالعالم (مسار خلف اللاعب).
        internal static void Puff(SheetDef def, Vector3 pos, float width, float height, float life, Color tint,
            int first, int count)
        {
            if (!Near(pos, 30f)) return;
            var s = Spawn(def, Face.Camera, pos, width, height, life, tint, .5f, .5f, first, count);
            if (s == null) return;
            s.fadeOut = life * .35f;
        }
    }
}
