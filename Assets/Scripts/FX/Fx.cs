using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// أدوات إنشاء المجسمات والخامات من الكود (تعمل مع URP والـ Built-in)
    public static class Gfx
    {
        static readonly Dictionary<(Color, float, float), Material> cache = new Dictionary<(Color, float, float), Material>();
        static readonly Dictionary<(Color, int), Material> texturedCache = new Dictionary<(Color, int), Material>();

        public static string LastShaderName = "none";
        /// true = خامات بسيطة بلا إضاءة (مضمونة الظهور). يمكن التبديل من زر في الشاشة.
        public static bool Unlit = false;
        static readonly List<(Material m, Color c)> all = new List<(Material, Color)>();

        static Shader LitShader()
        {
            return UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
                ? Shader.Find("Universal Render Pipeline/Lit") : null;
        }

        static Shader PickShader()
        {
            Shader shader = null;
            if (!Unlit && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null)
            {
                shader = Shader.Find("WarZone/Lit");
                if (shader != null && !shader.isSupported) shader = null;
                if (shader == null) shader = LitShader();
            }
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = LitShader();
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            return shader;
        }

        /// تبديل كل الخامات الحالية بين Lit وUnlit أثناء اللعب
        public static void ToggleShaders()
        {
            Unlit = !Unlit;
            var sh = PickShader();
            if (sh == null) return;
            LastShaderName = sh.name;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var (m, c) = all[i];
                if (m == null) { all.RemoveAt(i); continue; }
                var tex = m.mainTexture;
                m.shader = sh;
                m.color = c;
                if (tex != null) m.mainTexture = tex;
            }
        }

        public static Material NewMat(Color c, float smooth = .3f, float metal = 0f)
        {
            Shader shader = PickShader();
            if (shader == null)
            {
                Debug.LogError("WAR ZONE: no compatible material shader was found.");
                return null;
            }
            LastShaderName = shader.name;
            var m = new Material(shader) { color = c };
            all.Add((m, c));
            m.enableInstancing = true;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material TexturedMat(Color c, Texture texture)
        {
            var key = (c, texture == null ? 0 : texture.GetInstanceID());
            if (!texturedCache.TryGetValue(key, out var material) || material == null)
            {
                material = NewMat(c, .45f);
                if (material != null)
                {
                    material.mainTexture = texture;
                    material.mainTextureScale = new Vector2(4f, 4f);
                    material.enableInstancing = true;
                }
                texturedCache[key] = material;
            }
            return material;
        }

        public static Material Mat(Color c, float smooth = .3f, float metal = 0f)
        {
            var k = (c, smooth, metal);
            if (!cache.TryGetValue(k, out var m) || m == null) { m = NewMat(c, smooth, metal); cache[k] = m; }
            return m;
        }

        public static GameObject Prim(PrimitiveType t, Transform parent, Vector3 lp, Vector3 scale, Color c,
            bool collider = false, float smooth = .3f, float metal = 0f)
        {
            var g = GameObject.CreatePrimitive(t);
            if (!collider)
            {
                var primitiveCollider = g.GetComponent<Collider>();
                if (primitiveCollider != null) Object.Destroy(primitiveCollider);
            }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = lp;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = Mat(c, smooth, metal);
            return g;
        }

        public static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayer(t.gameObject, layer);
        }
    }

    /// مؤثرات بصرية: وميض الفوهة، دخان، شرر، انفجارات، خطوط الرصاص
    public static class Fx
    {
        // Reuse managed FX configuration objects; Burst is called frequently during automatic fire.
        static readonly ParticleSystem.Burst[] SingleBurst = new ParticleSystem.Burst[1];
        static readonly GradientColorKey[] GradientColors =
        {
            new GradientColorKey(Color.white, 0f),
            new GradientColorKey(Color.white, 1f)
        };
        static readonly GradientAlphaKey[] GradientAlphas =
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(0f, 1f)
        };
        static readonly Gradient LifetimeGradient = CreateLifetimeGradient();
        static readonly AnimationCurve GrowCurve = AnimationCurve.Linear(0f, .4f, 1f, 1.6f);
        static readonly AnimationCurve ShrinkCurve = AnimationCurve.Linear(0f, 1f, 1f, .2f);

        static Gradient CreateLifetimeGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(GradientColors, GradientAlphas);
            return gradient;
        }

        const int TracerPoolSize = 16;
        static LineRenderer[] tracers;
        static float[] tracerExpiry;
        static int nextTracer;
        static GameObject tracerRoot;

        sealed class TracerPoolDriver : MonoBehaviour
        {
            void Update() { UpdateTracers(Time.unscaledTime); }
        }

        static void EnsureTracerPool()
        {
            if (tracers != null) return;
            tracerRoot = new GameObject("WAR ZONE Tracer Pool");
            Object.DontDestroyOnLoad(tracerRoot);
            tracerRoot.AddComponent<TracerPoolDriver>();
            tracers = new LineRenderer[TracerPoolSize];
            tracerExpiry = new float[TracerPoolSize];
        }

        static LineRenderer CreateTracer(int index)
        {
            var go = new GameObject("Tracer " + index);
            go.transform.SetParent(tracerRoot.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = .025f;
            line.endWidth = .01f;
            var material = Mat;
            if (material == null)
            {
                Object.Destroy(go);
                return null;
            }
            line.sharedMaterial = material;
            line.startColor = new Color(1f, .9f, .5f, .9f);
            line.endColor = new Color(1f, .9f, .5f, 0f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            tracers[index] = line;
            return line;
        }

        static void UpdateTracers(float now)
        {
            if (tracers == null) return;
            for (int i = 0; i < tracers.Length; i++)
                if (tracers[i] != null && tracers[i].enabled && now >= tracerExpiry[i])
                    tracers[i].enabled = false;
        }

        static Material _mat;
        static Material Mat
        {
            get
            {
                if (_mat == null)
                {
                    // Sprites/Default: alpha-blended, supports vertex colour, works in URP and Built-in,
                    // and is always included in player builds (URP Particles/Unlit is opaque by default).
                    Shader shader = Shader.Find("Sprites/Default");
                    if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    if (shader == null) shader = Shader.Find("UI/Default");
                    if (shader == null)
                    {
                        Debug.LogError("WAR ZONE: no compatible FX shader was found.");
                        return null;
                    }
                    _mat = new Material(shader);
                    _mat.mainTexture = SoftCircle();
                }
                return _mat;
            }
        }

        static Texture2D SoftCircle()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - d); a *= a;
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return t;
        }

        static readonly ParticleSystem[] bursts = new ParticleSystem[32];
        static int nextBurst;
        // Presentation only. Local and replicated effects share the active audio viewpoint.
        static Transform listener;
        static float lastPass = -1f;
        internal static void BulletPass(Vector3 start, Vector3 end)
        {
            if (!listener || Time.unscaledTime - lastPass < .075f) return;
            Vector3 ray = end - start;
            float length = ray.sqrMagnitude;
            if (length < 9f) return;
            float u = Vector3.Dot(listener.position - start, ray) / length;
            if (!(u > 0f && u < 1f) || u*u*length < 4f) return;
            Vector3 close = start + ray*u;
            float distance = DistanceSquared(close);
            if (distance >= 6.25f) return;
            lastPass = Time.unscaledTime;
            Sfx.Play("passby", close, .52f*(1f-distance/6.25f), 1f, 1f);
        }
        internal static void BindListener(Transform view) => listener = view;
        internal static float DistanceSquared(Vector3 point) =>
            listener ? (listener.position - point).sqrMagnitude : 0f;

        static int MobileDetail(Vector3 point)
        {
            int tier = AdaptiveGraphics.ActiveQuality;
            float d = DistanceSquared(point);
            if (d > 100f*100f) return 0;
            if (d > 35f*35f) return Mathf.Min(tier,1);
            return tier;
        }

        static ParticleSystem AcquireBurst()
        {
            int slot = nextBurst;
            // Prefer a finished burst to interrupting long smoke with a short flash.
            for (int offset=0; offset<bursts.Length; offset++)
            {
                int i = (nextBurst+offset) % bursts.Length;
                if (!bursts[i] || !bursts[i].IsAlive(false)) { slot=i; break; }
            }
            nextBurst = (slot + 1) % bursts.Length;
            var ps = bursts[slot];
            if (ps == null)
            {
                EnsureTracerPool();
                var go = new GameObject("Pooled burst");
                go.transform.SetParent(tracerRoot.transform, false);
                ps = go.AddComponent<ParticleSystem>();
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mat;
                bursts[slot] = ps;
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        public static void Burst(Vector3 pos, Vector3 dir, Color c0, Color c1, int count, float speed, float size,
            float life, float gravity, float angle, bool grow, bool sphere = false)
        {
            if (Application.isMobilePlatform)
            {
                int tier = MobileDetail(pos);
                int cap = tier == 0 ? 6 : tier == 1 ? 8 : 12;
                count = Mathf.Min(count,cap);
            }
            var ps = AcquireBurst();
            var go = ps.gameObject;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude < .001f ? Vector3.up : dir);

            var m = ps.main;
            m.duration = .5f; m.loop = false; m.playOnAwake = false;
            m.startLifetime = life;
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * .5f, speed);
            m.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size);
            m.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
            m.gravityModifier = gravity;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var e = ps.emission; e.rateOverTime = 0;
            SingleBurst[0] = new ParticleSystem.Burst(0f, (short)count);
            e.SetBursts(SingleBurst);
            var s = ps.shape;
            s.shapeType = sphere ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Cone;
            s.angle = angle; s.radius = sphere ? .3f : .02f;
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = LifetimeGradient;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, grow ? GrowCurve : ShrinkCurve);
            ps.Play();
        }

        internal static void OutfitChange(Vector3 feet,int outfit)
        {
            if (DistanceSquared(feet)>25*25) return;
            Sfx.Play("fabric",feet,.34f,1.28f,1f);
            if (outfit<5 || AdaptiveGraphics.ActiveQuality==0) return;
            Color tint=outfit==14 ? new Color(1,.4f,.16f,.7f) : new Color(.34f,.78f,1,.64f);
            Burst(feet+Vector3.up*.22f,Vector3.up,tint,Color.white,10,2.35f,.05f,.66f,.04f,22,false);
        }

        public static void Muzzle(Transform muzzle, WeaponStats weapon = null)
        {
            if (!muzzle || (weapon != null && Arsenal.Blade(weapon.series))) return;
            Vector3 pos = muzzle.position, dir = muzzle.forward;
            int tier = Application.isMobilePlatform ? MobileDetail(pos) : 3;
            bool suppressed = weapon?.series == 5;
            bool launcher = weapon != null && weapon.blast > 0f;
            bool heavy = weapon?.cls == WeaponClass.Sniper || weapon?.cls == WeaponClass.Shotgun;
            bool compact = weapon?.cls == WeaponClass.Pistol || weapon?.cls == WeaponClass.SMG;
            bool cold = weapon?.id == "m4_ice" || weapon?.id == "ice_sniper" || weapon?.series == 8;
            bool energy = weapon?.id == "energy" || weapon?.series == 16;
            bool fire = weapon?.id == "m4_fire" || weapon?.series == 6;
            Color core = cold ? new Color(.82f,.97f,1f) : new Color(1f,.94f,.74f);
            Color edge = energy ? new Color(.55f,.34f,1f) : cold ? new Color(.38f,.8f,1f) :
                fire ? new Color(1,.26f,.04f) : new Color(1,.58f,.17f);
            float size = suppressed ? .036f : launcher ? .19f : heavy ? .17f : compact ? .088f : .13f;
            int count = suppressed ? 1 : tier == 0 ? 2 : heavy ? 7 : compact ? 3 : 5;
            Burst(pos,dir,core,edge,count,suppressed ? 1f : 5f,size,heavy ? .064f : .044f,0,heavy ? 24 : 13,false);
            // Mobile devices use one short flash only at low detail.
            if (tier < 1 || suppressed) return;
            Color smoke = cold ? new Color(.55f,.89f,1f,.26f) : new Color(.72f,.69f,.64f,.21f);
            Burst(pos,dir,smoke,new Color(.42f,.44f,.46f,.08f),launcher ? 5 : 2,
                launcher ? 2.6f : 1.1f,size,launcher ? .53f : .24f,-.05f,18,true);
            if (tier >= 2 && (heavy || fire || energy))
                Burst(pos,dir,edge,core,3,7f,.026f,.11f,.6f,28,false);
            if (Application.isMobilePlatform) return;
            var go = new GameObject("MuzzleLight");
            go.transform.position = muzzle.position;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, .7f, .3f); l.range = 6; l.intensity = 2.5f; l.shadows = LightShadows.None;
            Object.Destroy(go, .05f);
        }

        public static void Impact(Vector3 pos, Vector3 normal, bool flesh)
        {
            if (Application.isMobilePlatform)
            {
                // Keep distant hits visible through high-magnification optics.
                bool far = DistanceSquared(pos)>150f*150f;
                if (flesh)
                    Burst(pos, normal, new Color(.7f, .05f, .05f), new Color(.4f, 0, 0), far ? 2 : 6, 3f, .08f, .3f, 1.5f, 40, false);
                else
                    Burst(pos, normal, new Color(1f, .85f, .4f), new Color(1f, .6f, .2f), far ? 2 : 5, 4f, .05f, .22f, 2f, 35, false);
                if (!flesh && MobileDetail(pos)>=2)
                    Burst(pos,normal,new Color(.62f,.59f,.53f,.4f),new Color(.46f,.44f,.42f,.2f),
                        3,1.1f,.22f,.42f,-.04f,32,true);
                return;
            }

            if (flesh)
                Burst(pos, normal, new Color(.7f, .05f, .05f), new Color(.4f, 0, 0), 8, 3f, .08f, .4f, 1.5f, 40, false);
            else
            {
                Burst(pos, normal, new Color(1f, .85f, .4f), new Color(1f, .6f, .2f), 6, 5f, .05f, .3f, 2f, 35, false);
                Burst(pos, normal, new Color(.6f, .58f, .52f, .6f), new Color(.45f, .43f, .4f, .4f), 3, 1.2f, .3f, .6f, -.05f, 30, true);
            }
        }

        public static void Explosion(Vector3 pos, float radius)
        {
            if (Application.isMobilePlatform)
            {
                // Two bursts retain a fireball and smoke at every tier.
                // No dynamic point light on mobile. Near high-tier blasts also throw sparks.
                Burst(pos, Vector3.up, new Color(1f, .8f, .3f), new Color(1f, .35f, .05f),
                    12, radius * 1.5f, 1.4f, .45f, 0, 180, true, true);
                Burst(pos, Vector3.up, new Color(.25f, .25f, .25f, .8f), new Color(.1f, .1f, .1f, .6f),
                    6, radius * .6f, 2.2f, 1.4f, -.06f, 180, true, true);
                if (MobileDetail(pos)>=2)
                    Burst(pos,Vector3.up,new Color(1f,.84f,.35f),new Color(1f,.32f,.06f),
                        10,radius*1.9f,.085f,.72f,1.3f,80,false);
                return;
            }

            Burst(pos, Vector3.up, new Color(1f, .8f, .3f), new Color(1f, .35f, .05f), 40, radius * 1.5f, 1.4f, .6f, 0, 180, true, true);
            Burst(pos, Vector3.up, new Color(.25f, .25f, .25f, .8f), new Color(.1f, .1f, .1f, .6f), 25, radius * .6f, 2.8f, 3f, -.06f, 180, true, true);
            Burst(pos, Vector3.up, new Color(1f, .8f, .4f), new Color(1f, .4f, .1f), 30, radius * 2.2f, .12f, 1.2f, 1.2f, 180, false, true);
            var go = new GameObject("ExplosionLight");
            go.transform.position = pos + Vector3.up;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, .6f, .25f); l.range = radius * 3f; l.intensity = 8f; l.shadows = LightShadows.None;
            Object.Destroy(go, .25f);
        }

        public static void Tracer(Vector3 a, Vector3 b)
        {
            EnsureTracerPool();
            float now = Time.unscaledTime;
            int chosen = -1;
            for (int offset = 0; offset < TracerPoolSize; offset++)
            {
                int index = (nextTracer + offset) % TracerPoolSize;
                if (tracers[index] == null || !tracers[index].enabled || now >= tracerExpiry[index])
                {
                    chosen = index;
                    break;
                }
            }
            if (chosen < 0) chosen = nextTracer;

            var line = tracers[chosen];
            if (line == null) line = CreateTracer(chosen);
            if (line == null) return;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
            tracerExpiry[chosen] = now + .04f;
            line.enabled = true;
            nextTracer = (chosen + 1) % TracerPoolSize;
        }
    }

    /// أصوات مولّدة برمجياً (لا تحتاج ملفات صوت) — استبدلها لاحقاً بتسجيلات حقيقية
    public static class Sfx
    {
        const int SR = 44100;
        const int VoiceCount = 16;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        static AudioSource[] voices;
        static float[] voiceStartedAt;
        static int nextVoice;
        static GameObject voiceRoot;

        // A small reusable pool avoids creating and destroying GameObjects/AudioSources
        // for every gunshot, reload click, and impact sound.
        static void EnsureVoicePool()
        {
            if (voices != null) return;
            voiceRoot = new GameObject("WAR ZONE SFX Pool");
            Object.DontDestroyOnLoad(voiceRoot);
            voices = new AudioSource[VoiceCount];
            voiceStartedAt = new float[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var voiceObject = new GameObject("SFX Voice " + i);
                voiceObject.transform.SetParent(voiceRoot.transform, false);
                var source = voiceObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = .8f;
                source.minDistance = 3f;
                source.maxDistance = 150f;
                source.dopplerLevel = 0f;
                voices[i] = source;
            }
        }

        static AudioSource AcquireVoice()
        {
            EnsureVoicePool();
            for (int offset = 0; offset < VoiceCount; offset++)
            {
                int index = (nextVoice + offset) % VoiceCount;
                if (!voices[index].isPlaying)
                {
                    nextVoice = (index + 1) % VoiceCount;
                    return voices[index];
                }
            }

            // Unity priorities run from 0 (critical) to 256 (least important).
            // Recycle the oldest voice in the least important band.
            int oldest = 0;
            float oldestTime = voiceStartedAt[0];
            for (int i = 1; i < VoiceCount; i++)
            {
                if (voices[i].priority > voices[oldest].priority ||
                    (voices[i].priority == voices[oldest].priority && voiceStartedAt[i] < oldestTime))
                {
                    oldest = i;
                    oldestTime = voiceStartedAt[i];
                }
            }
            nextVoice = (oldest + 1) % VoiceCount;
            return voices[oldest];
        }

        public static AudioClip Get(string id)
        {
            if (!cache.TryGetValue(id, out var c) || c == null) { c = Make(id); cache[id] = c; }
            return c;
        }

        internal static void PrepareDetails()
        {
            Get("shot_rifle"); Get("shot_smg"); Get("shot_pistol"); Get("shot_sniper"); Get("shot_shotgun");
            Get("mag_in"); Get("mag_out"); Get("rack"); Get("passby"); Get("seat"); Get("release"); Get("slide");
            Get("field_far0"); Get("field_far1"); Get("field_far2");
            Get("earth"); Get("stone"); Get("water"); Get("tyre"); Get("fabric");
            Get("open"); Get("close"); Get("latch"); Get("heal"); Get("shield");
            Get("alert"); Get("win"); Get("end"); Get("spark");
        }

        static AudioClip Make(string id)
        {
            if (id.Length == 8 && id.StartsWith("shot_w", System.StringComparison.Ordinal) &&
                id[6] >= '0' && id[6] <= '3' && id[7] >= '0' && id[7] <= '9')
            {
                if (id != "shot_w14" && id != "shot_w24" && id != "shot_w25")
                {
                    var mixed = Resources.Load<AudioClip>("Audio/Details/field_" + id.Substring(5));
                    if (mixed != null) return mixed;
                }
                return Resources.Load<AudioClip>("Audio/Details/" + id);
            }
            switch (id)
            {
                case "field_far0": case "field_far1": case "field_far2":
                case "release": case "seat": case "slide":
                case "passby": case "rack":
                case "earth": case "water": case "stone": case "tyre": case "fabric":
                case "open": case "close": case "heal": case "shield": case "alert":
                case "win": case "end": case "spark": case "latch":
                    return Resources.Load<AudioClip>("Audio/Details/"+id);
                case "shot_camo4": return Resources.Load<AudioClip>("Audio/shot_camo4") ?? Gun(id, .52f, 13f, 96f, .78f, .44f);
                case "shot_gold8": return Resources.Load<AudioClip>("Audio/shot_gold8") ?? Gun(id, 1.05f, 6.8f, 61f, .94f, .26f);
                case "shot_rifle": return Resources.Load<AudioClip>("Audio/Details/shot_rifle") ?? Gun(id, .45f, 14f, 85f, .8f, .35f);
                case "shot_smg": return Resources.Load<AudioClip>("Audio/Details/shot_smg") ?? Gun(id, .3f, 20f, 110f, .6f, .45f);
                case "shot_pistol": return Resources.Load<AudioClip>("Audio/Details/shot_pistol") ?? Gun(id, .3f, 22f, 130f, .5f, .5f);
                case "shot_shotgun": return Resources.Load<AudioClip>("Audio/Details/shot_shotgun") ?? Gun(id, .7f, 9f, 60f, 1f, .25f);
                case "shot_sniper": return Resources.Load<AudioClip>("Audio/Details/shot_sniper") ?? Gun(id, 1.1f, 6f, 50f, 1f, .2f);
                case "drone_start": return Gun(id, .65f, 3f, 125f, .65f, .3f);
                case "drone_motor": return Motor(id);
                case "uav_large_motor": return LargeUavMotor(id);
                case "explosion": return Gun(id, 2.2f, 2.2f, 40f, 1f, .06f);
                case "mag_out": return Resources.Load<AudioClip>("Audio/Details/mag_out") ?? Click(id, 900f, .05f);
                case "mag_in": return Resources.Load<AudioClip>("Audio/Details/mag_in") ?? Click(id, 600f, .07f);
                case "bolt": return Click(id, 1400f, .06f);
                case "empty": return Click(id, 2200f, .03f);
                case "hit": return Click(id, 3000f, .04f);
                default: return Click(id, 1000f, .05f);
            }
        }

        static AudioClip LargeUavMotor(string name)
        {
            int n = SR * 4;
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;

                float rotorPulse =
                    1f
                    + .18f * Mathf.Sin(6.283185f * 18f * t)
                    + .07f * Mathf.Sin(6.283185f * 36f * t);

                float engine =
                    Mathf.Sin(6.283185f * 45f * t) * .20f
                    + Mathf.Sin(6.283185f * 90f * t) * .30f
                    + Mathf.Sin(6.283185f * 180f * t) * .22f
                    + Mathf.Sin(6.283185f * 360f * t) * .12f
                    + Mathf.Sin(6.283185f * 720f * t) * .045f;

                data[i] = Mathf.Clamp(engine * rotorPulse * .85f, -1f, 1f);
            }

            var clip = AudioClip.Create(name, n, 1, SR, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Motor(string name)
        {
            int n = SR * 2;
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;

                float rotor =
                    1f
                    + .16f * Mathf.Sin(6.283185f * 22f * t)
                    + .06f * Mathf.Sin(6.283185f * 44f * t);

                float low =
                    Mathf.Sin(6.283185f * 92f * t) * .30f
                    + Mathf.Sin(6.283185f * 184f * t) * .24f
                    + Mathf.Sin(6.283185f * 276f * t) * .17f;

                float buzz =
                    Mathf.Sin(6.283185f * 368f * t) * .13f
                    + Mathf.Sin(6.283185f * 552f * t) * .09f
                    + Mathf.Sin(6.283185f * 736f * t) * .06f
                    + Mathf.Sin(6.283185f * 1104f * t) * .035f;

                data[i] = Mathf.Clamp((low + buzz) * rotor * 1.15f, -1f, 1f);
            }

            var clip = AudioClip.Create(name, n, 1, SR, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Gun(string name, float dur, float decay, float thumpF, float thumpA, float lp)
        {
            int n = (int)(SR * dur);
            var d = new float[n];
            var rnd = new System.Random(name.Length * 7919);
            float y = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                y += (noise - y) * lp;
                float env = Mathf.Exp(-t * decay);
                float v = y * 1.6f * env + Mathf.Sin(6.2831f * thumpF * t) * thumpA * Mathf.Exp(-t * decay * 1.4f);
                d[i] = Mathf.Clamp(v, -1f, 1f);
            }
            var c = AudioClip.Create(name, n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        static AudioClip Click(string name, float freq, float dur)
        {
            int n = (int)(SR * dur);
            var d = new float[n];
            var rnd = new System.Random(name.Length * 31);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float env = Mathf.Exp(-t * 90f);
                d[i] = ((float)(rnd.NextDouble() * 2 - 1) * .4f + Mathf.Sin(6.2831f * freq * t) * .6f) * env;
            }
            var c = AudioClip.Create(name, n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        internal static void PlayWeapon(string id, Vector3 position, float pitch)
        {
            bool suppressed = id == "shot_w16";
            if (!suppressed && id != "shot_w07" && id != "shot_w18" && id != "shot_w08" &&
                Fx.DistanceSquared(position) > 65f * 65f)
            {
                string distant = id == "shot_w01" || id == "shot_w11" || id == "shot_w19" ||
                    id == "shot_w21" || id == "shot_gold8" ? "field_far1" :
                    id == "shot_w04" || id == "shot_w20" ? "field_far0" : "field_far2";
                Play(distant, position, .78f, pitch, 1f);
                return;
            }
            Play(id, position, suppressed ? .42f : .9f, pitch, .9f);
        }

        public static void Play(string id, Vector3 pos, float vol = 1f, float pitch = 1f, float spatial = .8f)
        {
            int priority = 32;
            float reach=150f;
            if (spatial > 0f)
            {
                float distance = Mathf.Sqrt(Fx.DistanceSquared(pos));
                bool blast = id == "explosion";
                bool detail = id=="earth" || id=="stone" || id=="water" || id=="tyre" ||
                    id=="release" || id=="seat" || id=="slide" || id=="mag_in" || id=="mag_out" || id=="rack" || id=="spark" || id=="fabric" || id=="latch";
                reach = id == "shot_w16" ? 55f : blast ? 330f : detail ? 46f : 150f;
                if (distance >= reach) return;
                // Fade the remaining 2D component too, including the final rolloff interval.
                vol *= 1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(reach*.55f,reach,distance));
                spatial = Mathf.Lerp(spatial,1f,Mathf.InverseLerp(4f,32f,distance));
                priority = detail ? (distance<8f ? 100 : 192) : distance < 8f ? 48 : blast ? 72 : distance < 45f ? 96 : 160;
            }
            var clip = Get(id);
            if (clip == null) return;
            var a = AcquireVoice();
            if (a.isPlaying && a.priority < priority) return;
            a.priority = priority;
            a.maxDistance = reach;
            a.transform.position = pos;
            a.clip = clip;
            a.volume = vol;
            a.pitch = pitch;
            a.spatialBlend = spatial;
            a.Play();
            int index = System.Array.IndexOf(voices, a);
            if (index >= 0) voiceStartedAt[index] = Time.unscaledTime;
        }

        public static void Play2D(string id, float vol = 1f, float pitch = 1f) => Play(id, Vector3.zero, vol, pitch, 0f);
    }
}
