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
            void Update()
            {
                UpdateTracers(Time.unscaledTime);
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null && lights[i].enabled && Time.time >= lightExpiry[i])
                        lights[i].enabled = false;
            }
        }

        const int ParticleCount = 32;
        static readonly ParticleSystem[] particles = new ParticleSystem[ParticleCount];
        static readonly Light[] lights = new Light[4];
        static readonly float[] lightExpiry = new float[4];
        static int nextParticle, nextLight;

        internal static void WarmUp()
        {
            EnsureTracerPool();
        }

        static void CreateParticles()
        {
            for (int i = 0; i < particles.Length; i++)
            {
                var go = new GameObject("FX " + i);
                go.transform.SetParent(tracerRoot.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = .5f;
                main.maxParticles = 64;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.rateOverTime = 0;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                col.color = LifetimeGradient;
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mat;
                particles[i] = ps;
            }
        }

        static void Flash(Vector3 position, Color color, float range, float intensity, float duration)
        {
            if (Application.isMobilePlatform) return;
            int i = nextLight;
            nextLight = (i + 1) % lights.Length;
            var light = lights[i];
            if (light == null) return;
            light.transform.position = position;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            lightExpiry[i] = Time.time + duration;
            light.enabled = true;
        }

        static void EnsureTracerPool()
        {
            if (tracerRoot != null) return;
            tracerRoot = new GameObject("WAR ZONE Tracer Pool");
            Object.DontDestroyOnLoad(tracerRoot);
            tracerRoot.AddComponent<TracerPoolDriver>();
            tracers = new LineRenderer[TracerPoolSize];
            tracerExpiry = new float[TracerPoolSize];
            for (int i = 0; i < tracers.Length; i++) CreateTracer(i);
            CreateParticles();
            if (Application.isMobilePlatform) return;
            for (int i = 0; i < lights.Length; i++)
            {
                var go = new GameObject("FX Light " + i);
                go.transform.SetParent(tracerRoot.transform, false);
                var light = go.AddComponent<Light>();
                light.enabled = false;
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                lights[i] = light;
            }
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

        public static void Burst(Vector3 pos, Vector3 dir, Color c0, Color c1, int count, float speed, float size,
            float life, float gravity, float angle, bool grow, bool sphere = false)
        {
            if (Application.isMobilePlatform) count = Mathf.Min(count, count > 12 ? 12 : 6);
            EnsureTracerPool();
            int index = nextParticle;
            for (int offset = 0; offset < ParticleCount; offset++)
            {
                int candidate = (nextParticle + offset) % ParticleCount;
                if (!particles[candidate].IsAlive(false)) { index = candidate; break; }
            }
            nextParticle = (index + 1) % ParticleCount;
            var ps = particles[index];
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.sqrMagnitude < .001f ? Vector3.up : dir));
            var m = ps.main;
            m.startLifetime = life;
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * .5f, speed);
            m.startSize = new ParticleSystem.MinMaxCurve(size * .5f, size);
            m.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
            m.gravityModifier = gravity;
            var e = ps.emission;
            SingleBurst[0] = new ParticleSystem.Burst(0f, (short)count);
            e.SetBursts(SingleBurst);
            var s = ps.shape;
            s.shapeType = sphere ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Cone;
            s.angle = angle; s.radius = sphere ? .3f : .02f;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, grow ? GrowCurve : ShrinkCurve);
            ps.Play(false);
        }

        public static void Muzzle(Transform muzzle)
        {
            // Mobile devices use one short flash only: avoid extra smoke systems
            // and a transient point light for every shot in automatic fire.
            if (Application.isMobilePlatform)
            {
                Burst(muzzle.position, muzzle.forward, new Color(1f, .9f, .5f),
                    new Color(1f, .5f, .1f), 6, 6f, .14f, .07f, 0, 18, false);
                return;
            }

            Burst(muzzle.position, muzzle.forward, new Color(1f, .9f, .5f), new Color(1f, .5f, .1f), 6, 6f, .14f, .07f, 0, 18, false);
            Burst(muzzle.position, muzzle.forward, new Color(.75f, .75f, .75f, .5f), new Color(.5f, .5f, .5f, .3f), 2, 1.2f, .25f, .7f, -.05f, 20, true);
            Flash(muzzle.position, new Color(1f, .7f, .3f), 6f, 2.5f, .05f);
        }

        public static void Impact(Vector3 pos, Vector3 normal, bool flesh)
        {
            if (Application.isMobilePlatform)
            {
                if (flesh)
                    Burst(pos, normal, new Color(.7f, .05f, .05f), new Color(.4f, 0, 0), 6, 3f, .08f, .3f, 1.5f, 40, false);
                else
                    Burst(pos, normal, new Color(1f, .85f, .4f), new Color(1f, .6f, .2f), 5, 4f, .05f, .22f, 2f, 35, false);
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
                // Two bursts retain a fireball and smoke while avoiding a third
                // particle object and a transient dynamic point light on mobile.
                Burst(pos, Vector3.up, new Color(1f, .8f, .3f), new Color(1f, .35f, .05f),
                    12, radius * 1.5f, 1.4f, .45f, 0, 180, true, true);
                Burst(pos, Vector3.up, new Color(.25f, .25f, .25f, .8f), new Color(.1f, .1f, .1f, .6f),
                    6, radius * .6f, 2.2f, 1.4f, -.06f, 180, true, true);
                return;
            }

            Burst(pos, Vector3.up, new Color(1f, .8f, .3f), new Color(1f, .35f, .05f), 40, radius * 1.5f, 1.4f, .6f, 0, 180, true, true);
            Burst(pos, Vector3.up, new Color(.25f, .25f, .25f, .8f), new Color(.1f, .1f, .1f, .6f), 25, radius * .6f, 2.8f, 3f, -.06f, 180, true, true);
            Burst(pos, Vector3.up, new Color(1f, .8f, .4f), new Color(1f, .4f, .1f), 30, radius * 2.2f, .12f, 1.2f, 1.2f, 180, false, true);
            Flash(pos + Vector3.up, new Color(1f, .6f, .25f), radius * 3f, 8f, .25f);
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
            if (voiceRoot != null) return;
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

        static readonly string[] WarmClips =
        {
            "shot_rifle", "hit", "shot_smg", "shot_pistol", "shot_shotgun", "shot_sniper",
            "explosion", "bolt", "empty", "mag_in", "mag_out",
            "drone_start", "drone_motor", "uav_large_motor"
        };

        internal static System.Collections.IEnumerator WarmUp()
        {
            EnsureVoicePool();
            for (int i = 0; i < WarmClips.Length; i++)
            {
                yield return null;
                Get(WarmClips[i]);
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

            // If all voices are occupied, recycle the oldest one rather than allocate.
            int oldest = 0;
            float oldestTime = voiceStartedAt[0];
            for (int i = 1; i < VoiceCount; i++)
            {
                if (voiceStartedAt[i] < oldestTime)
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

        static AudioClip Make(string id)
        {
            switch (id)
            {
                case "shot_rifle": return Gun(id, .45f, 14f, 85f, .8f, .35f);
                case "shot_smg": return Gun(id, .3f, 20f, 110f, .6f, .45f);
                case "shot_pistol": return Gun(id, .3f, 22f, 130f, .5f, .5f);
                case "shot_shotgun": return Gun(id, .7f, 9f, 60f, 1f, .25f);
                case "shot_sniper": return Gun(id, 1.1f, 6f, 50f, 1f, .2f);
                case "drone_start": return Gun(id, .65f, 3f, 125f, .65f, .3f);
                case "drone_motor": return Motor(id);
                case "uav_large_motor": return LargeUavMotor(id);
                case "explosion": return Gun(id, 2.2f, 2.2f, 40f, 1f, .06f);
                case "mag_out": return Click(id, 900f, .05f);
                case "mag_in": return Click(id, 600f, .07f);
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

        public static void Play(string id, Vector3 pos, float vol = 1f, float pitch = 1f, float spatial = .8f)
        {
            var clip = Get(id);
            if (clip == null) return;
            var a = AcquireVoice();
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