using UnityEngine;

namespace WarZone
{
    /// شبكة إطارات (sprite sheet) محمّلة من Resources/FxSheets. الخامة تُنشأ مرة واحدة عند أول استعمال.
    internal sealed class SheetDef
    {
        internal readonly string key;
        internal readonly int cols, rows;
        Material material;
        bool tried;

        internal SheetDef(string key, int cols, int rows)
        {
            this.key = key; this.cols = cols; this.rows = rows;
        }

        internal int Frames => cols * rows;

        internal Material Material
        {
            get
            {
                if (tried) return material;
                tried = true;
                var tex = Resources.Load<Texture2D>("FxSheets/" + key);
                var shader = Shader.Find("Sprites/Default");
                if (tex && shader)
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    material = new Material(shader) { mainTexture = tex, name = "Sheet " + key };
                }
                else Debug.LogWarning("WAR ZONE: effect sheet unavailable: " + key);
                return material;
            }
        }
    }

    /// مؤثرات الإطارات المتتابعة (وميض الفوهة، الانفجار، الفوارغ، آثار الحركة).
    /// كل مؤثر لوح (quad) مُعاد استعماله من مجمّع ثابت العدد: لا إنشاء عناصر أثناء اللعب،
    /// وتُحدَّث إحداثيات الإطار في الشبكة فقط (4 رؤوس).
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
            internal Transform t;
            internal Mesh mesh;
            internal MeshRenderer renderer;
            internal bool active;
            internal SheetDef def;
            internal Face face;
            internal float born, life, fadeIn, fadeOut, cycles = 1f;
            internal int first, count;
            internal Vector3 pos, vel, axis, normal = Vector3.up;
            internal float gravity, floorY = -1e9f;
            internal bool landed, flipX, sceneryHorizon;
            internal float sceneryHeight;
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

        const int OrdinaryLimit = 28;
        const int HorizonLimit = 8;
        const int Limit = OrdinaryLimit + HorizonLimit;
        static readonly Inst[] pool = new Inst[Limit];
        static SheetFx driver;
        static Camera cam;

        static void Ensure()
        {
            if (driver) return;
            var go = new GameObject("WAR ZONE Sheet FX");
            Object.DontDestroyOnLoad(go);
            driver = go.AddComponent<SheetFx>();
            for (int i = 0; i < Limit; i++) pool[i] = null;
        }

        void OnDestroy()
        {
            if (driver == this) driver = null;
            for (int i = 0; i < Limit; i++) pool[i] = null;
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
            inst.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 40f);
            go.AddComponent<MeshFilter>().sharedMesh = inst.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            inst.renderer = r;
            go.SetActive(false);
            pool[index] = inst;
            return inst;
        }

        static Inst Acquire(bool horizon)
        {
            Ensure();
            int start = horizon ? OrdinaryLimit : 0;
            int end = horizon ? Limit : OrdinaryLimit;
            int oldest = start; float oldestBorn = float.MaxValue;
            for (int i = start; i < end; i++)
            {
                var p = pool[i];
                if (p == null) return Make(i);
                if (!p.active) return p;
                if (p.born < oldestBorn) { oldestBorn = p.born; oldest = i; }
            }
            return pool[oldest];
        }

        /// ينشئ مؤثراً. pivot: موضع نقطة الارتباط داخل الإطار (0..1) بالنسبة لأسفل-يسار الإطار.
        internal static Inst Spawn(SheetDef def, Face face, Vector3 pos, float width, float height, float life,
            Color tint, float pivotX = .5f, float pivotY = .5f, int first = 0, int count = -1, bool horizon = false)
        {
            if (def == null || life <= 0f) return null;
            var mat = def.Material;
            if (mat == null) return null;
            var inst = Acquire(horizon);
            if (inst == null) return null;
            inst.def = def;
            inst.face = face;
            inst.sceneryHorizon = horizon;
            inst.sceneryHeight = height;
            inst.t.localScale = Vector3.one;
            inst.renderer.enabled = !horizon;
            inst.pos = pos;
            inst.vel = Vector3.zero;
            inst.axis = Vector3.forward;
            inst.normal = Vector3.up;
            inst.gravity = 0f;
            inst.floorY = -1e9f;
            inst.landed = false;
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
            if(horizon) inst.mesh.RecalculateBounds();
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
            s.t.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!cam) cam = Camera.main;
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

                if (s.gravity != 0f && !s.landed)
                {
                    s.vel.y -= s.gravity * dt;
                    s.pos += s.vel * dt;
                    if (s.pos.y <= s.floorY)
                    {
                        s.pos.y = s.floorY;
                        s.landed = true;
                        s.vel = Vector3.zero;
                    }
                }
                else if (!s.landed) s.pos += s.vel * dt;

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
                Vector3 displayPosition=s.pos;
                if(s.sceneryHorizon)
                {
                    // Decorative atmospheric view only: preserve the source in
                    // world space, with a screen-readable silhouette on distant
                    // views. Do not feed the proxy back to any gameplay system.
                    Vector3 delta=s.pos-cam.transform.position;
                    float distance=delta.magnitude;
                    float distant=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(185f,280f,distance));
                    bool visible=distant>.002f && cam.farClipPlane>100f && !cam.orthographic;
                    s.renderer.enabled=visible;
                    alpha*=distant;
                    if(visible)
                    {
                        float displayDistance=Mathf.Min(distance,cam.farClipPlane*.70f);
                        displayPosition=cam.transform.position+delta*(displayDistance/Mathf.Max(.01f,distance));
                        float viewHeight=2f*displayDistance*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad);
                        // A bounded atmospheric sprite occupies a small part of
                        // the screen even when the actual scenery is far away.
                        float height=Mathf.Max(s.sceneryHeight,viewHeight*.08f);
                        s.t.localScale=Vector3.one*(height/Mathf.Max(1f,s.sceneryHeight));
                    }
                }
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
                s.t.SetPositionAndRotation(displayPosition, rot);
            }
        }

        // ---------------------------------------------------------------- واجهات الاستعمال

        static bool Near(Vector3 p, float meters) => Fx.DistanceSquared(p) <= meters * meters;

        /// وميض جانبي عند الفوهة. يعيد false إن لم تتوفر الشبكة فيُستعمل المؤثر البرمجي.
        internal static bool MuzzleFlash(Vector3 pos, Vector3 dir, float length, Color tint, bool fast)
        {
            if (!Near(pos, 80f)) return true;   // بعيد: لا يستحق رسماً ولا بديلاً
            // الإطاران الأولان فارغان في الشبكة؛ الوميض يبدأ من الحافة اليسرى للإطار (x≈.04).
            var s = Spawn(Muzzle, Face.Axis, pos, length / .9f, length / .9f, fast ? .075f : .11f, tint,
                .04f, .47f, 2, 16);
            if (s == null) return false;
            s.axis = dir;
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

        // Distant scenery art reuses the game's existing painted atlas. This
        // does not move, identify or modify any interactive object in the scene.
        internal static void SceneryHorizon(Vector3 point)
        {
            var fire=Spawn(Explosion,Face.Upright,point+Vector3.up*.2f,24f,42f,2.5f,
                new Color(1f,.93f,.8f,.92f),.5f,.06f,0,25,true);
            if(fire!=null) fire.fadeOut=.65f;
            var smoke=Spawn(Explosion,Face.Upright,point+Vector3.up*3f,34f,60f,14f,
                new Color(.75f,.74f,.72f,.88f),.5f,.06f,25,28,true);
            if(smoke!=null) { smoke.fadeIn=.75f; smoke.fadeOut=3f; }
        }

        internal static void ClearSceneryHorizon()
        {
            for(int i=OrdinaryLimit;i<Limit;i++)
                if(pool[i]!=null && pool[i].active) Deactivate(pool[i]);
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
            float floor = pos.y - 1.25f;
            if (Physics.Raycast(pos, Vector3.down, out var hit, 2.4f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                floor = hit.point.y + size * .35f;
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
            if (tier < 1 || s.blast > 0f || s.cls == WeaponClass.Shotgun || s.id == "energy") return;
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
            float life, Color tint, int first, int count)
        {
            if (!Near(pos, 30f)) return;
            var s = Spawn(def, Face.Ground, pos + normal * .025f, size, size, life, tint, .5f, .5f, first, count);
            if (s == null) return;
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
