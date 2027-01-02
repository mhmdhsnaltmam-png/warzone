using System.Collections.Generic;
using UnityEngine;
using Style = WarZone.BurstVisuals.Style;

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

        // Only for private NewMat instances. Cached Mat and TexturedMat resources are shared.
        internal static void ReleasePrivate(Material owned)
        {
            if (!owned) return;
            for (int i=all.Count-1; i>=0; i--)
            {
                if (all[i].Item1 != owned) continue;
                all[i] = all[all.Count-1];
                all.RemoveAt(all.Count-1);
                break;
            }
            Object.Destroy(owned);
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
    public static partial class Fx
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
            void Update() { UpdateTracers(Time.unscaledTime); FlashLighting.Tick(); }
            void OnDestroy()
            {
                if (tracerRoot != gameObject) return;
                FlashLighting.Clear();
                visuals?.Release();
                visuals = null;
                if (_mat)
                {
                    if (_mat.mainTexture) Destroy(_mat.mainTexture);
                    Destroy(_mat);
                }
                tracerRoot = null;
                tracers = null;
                tracerExpiry = null;
                System.Array.Clear(bursts,0,bursts.Length);
                System.Array.Clear(renderers,0,renderers.Length);
            }
        }

        static void EnsureTracerPool()
        {
            if (tracerRoot && tracers != null) return;
            tracerRoot = new GameObject("WAR ZONE Tracer Pool");
            Object.DontDestroyOnLoad(tracerRoot);
            tracerRoot.AddComponent<TracerPoolDriver>();
            tracers = new LineRenderer[TracerPoolSize];
            tracerExpiry = new float[TracerPoolSize];
            visuals = new BurstVisuals(Mat);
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
        internal static Material Mat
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
            t.Apply(false,true);
            return t;
        }

        const int OrdinaryBurstCount = 32;
        const int SceneryBurstCount = 12;
        static readonly ParticleSystem[] bursts = new ParticleSystem[OrdinaryBurstCount + SceneryBurstCount];
        static readonly ParticleSystemRenderer[] renderers = new ParticleSystemRenderer[bursts.Length];
        static BurstVisuals visuals;
        static int nextBurst, nextSceneryBurst;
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
        internal static void BindListener(Transform view)
        {
            listener = view;
            ClearExhaust();
            EnsureTracerPool();
            FlashLighting.Clear();
            for (int i=0; i<bursts.Length; i++)
                if (bursts[i]) bursts[i].Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            int warm = AdaptiveGraphics.ActiveQuality >= 2 ? 12 : 6;
            for (int i=0; i<warm; i++) if (!bursts[i]) CreateBurst(i);
        }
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

        static ParticleSystem CreateBurst(int slot)
        {
            EnsureTracerPool();
            var go = new GameObject("Pooled burst");
            go.transform.SetParent(tracerRoot.transform,false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = Mat;
            renderers[slot] = renderer;
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 64;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            bursts[slot] = ps;
            return ps;
        }

        static ParticleSystem AcquireBurst(out ParticleSystemRenderer renderer, bool scenery)
        {
            int start = scenery ? OrdinaryBurstCount : 0;
            int count = scenery ? SceneryBurstCount : OrdinaryBurstCount;
            int cursor = scenery ? nextSceneryBurst : nextBurst;
            int slot = start + cursor;
            // Prefer a finished burst to interrupting long smoke with a short flash.
            for (int offset=0; offset<count; offset++)
            {
                int i = start + (cursor+offset) % count;
                if (!bursts[i] || !bursts[i].IsAlive(false)) { slot=i; break; }
            }
            if (scenery) nextSceneryBurst = (slot - start + 1) % count;
            else nextBurst = (slot + 1) % count;
            var ps = bursts[slot] ? bursts[slot] : CreateBurst(slot);
            renderer = renderers[slot];
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        public static void Burst(Vector3 pos, Vector3 dir, Color c0, Color c1, int count, float speed, float size,
            float life, float gravity, float angle, bool grow, bool sphere = false)
        {
            Emit(pos,dir,c0,c1,count,speed,size,life,gravity,angle,grow,sphere,grow ? Style.Smoke : Style.Sprite);
        }

        static void Emit(Vector3 pos, Vector3 dir, Color c0, Color c1, int count, float speed, float size,
            float life, float gravity, float angle, bool grow, bool sphere, Style style, bool scenery = false)
        {
            if (count <= 0 || life <= 0) return;
            int tier = MobileDetail(pos);
            int cap = tier == 0 ? 6 : tier == 1 ? 8 : tier == 2 ? 12 : 16;
            count = Mathf.Min(count,cap);
            var ps = AcquireBurst(out var renderer, scenery);
            var go = ps.gameObject;
            if (dir.sqrMagnitude < .001f) dir = Vector3.up;
            Vector3 up = Mathf.Abs(dir.normalized.y) > .99f ? Vector3.forward : Vector3.up;
            go.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(dir,up));

            var m = ps.main;
            m.duration = .1f;
            m.startLifetime = new ParticleSystem.MinMaxCurve(life*.74f,life);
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
            var col = ps.colorOverLifetime;
            col.enabled = true;
            if (style != Style.Smoke && style != Style.Fire) col.color = LifetimeGradient;
            visuals.Apply(ps,renderer,Mat,style,grow ? GrowCurve : ShrinkCurve);
            ps.Play();
        }

        internal static void Mantle(Vector3 at, bool warm, Vector3 velocity)
        {
            // Cosmetic calls yield to combat bursts when the shared pool is busy.
            int available = 0;
            for (int i=0; i<OrdinaryBurstCount && available<4; i++)
                if (!bursts[i] || !bursts[i].IsAlive(false)) available++;
            if (available < 4) return;
            Color edge = warm ? new Color(1,.25f,.025f,.83f) : new Color(.16f,.61f,1,.68f);
            Emit(at,Vector3.up-velocity*.14f,edge,new Color(1,.96f,.72f,.65f),2,
                1.05f,.026f,.42f,-.045f,24,false,false,Style.Spark);
            if (warm && AdaptiveGraphics.ActiveQuality == 3)
                Emit(at,Vector3.up-velocity*.07f,edge,new Color(1,.66f,.16f,.26f),1,
                    .48f,.09f,.32f,-.035f,14,false,false,Style.Fire);
        }

        internal static void OutfitChange(Vector3 feet,int outfit)
        {
            if (DistanceSquared(feet)>25*25) return;
            Sfx.Play("fabric",feet,.34f,1.28f,1f);
            if (outfit<5 || AdaptiveGraphics.ActiveQuality==0) return;
            bool warm=outfit==14;
            Color tint=warm ? new Color(1,.4f,.16f,.7f) : new Color(.34f,.78f,1,.64f);
            Vector3 origin=feet+Vector3.up*.22f;
            Emit(origin,Vector3.up,tint,new Color(.97f,.98f,1,.58f),9,2.35f,.035f,.58f,
                warm ? -.06f : .31f,26,false,false,warm ? Style.Spark : Style.Chip);
            FlashLighting.Pulse(origin+Vector3.up*.4f,tint,1.42f,.64f,.35f);
            if (warm && AdaptiveGraphics.ActiveQuality >= 2)
            {
                SurfaceMarks.Wave(origin,1.48f,true);
                Color gold = new Color(1f,.69f,.24f,.55f);
                Emit(origin,Vector3.up,gold,new Color(1f,.94f,.76f,.36f),12,3.15f,.055f,.41f,
                    .02f,82,false,false,Style.Spark);
                Emit(origin,Vector3.up,gold,new Color(1f,.98f,.89f,.25f),1,.1f,1.15f,.28f,
                    0,1,true,false,Style.Sprite);
            }
        }

        internal static void DanceAccent(Vector3 hand, Vector3 outwards, int dance)
        {
            if (AdaptiveGraphics.ActiveQuality<2 || DistanceSquared(hand)>14*14) return;
            int palette=dance%3;
            Color light=palette==0 ? new Color(.35f,.76f,1,.72f) :
                palette==1 ? new Color(1,.63f,.28f,.76f) : new Color(.57f,.94f,.78f,.66f);
            Emit(hand,Vector3.up+outwards,light,new Color(1,.94f,.77f,.54f),4,1.32f,.021f,.34f,
                .3f,29,false,false,Style.Spark);
        }

        public static void Muzzle(Transform muzzle, WeaponStats weapon = null)
        {
            if (!muzzle || (weapon != null && Arsenal.Blade(weapon.series))) return;
            Vector3 pos = muzzle.position, dir = muzzle.forward;
            int tier = MobileDetail(pos);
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
            // الوميض الجانبي المرسوم (شبكة إطارات) يحل محل الوميض البرمجي متى توفر؛ الشرارات والدخان تبقى.
            bool sheetFlash = false;
            if (!suppressed && tier >= 1)
            {
                float flashLength = launcher ? 1.05f : heavy ? .85f : compact ? .42f : .62f;
                Color flashTint = cold ? new Color(.72f,.93f,1f) : energy ? new Color(.8f,.62f,1f) :
                    fire ? new Color(1f,.82f,.64f) : Color.white;
                sheetFlash = SheetFx.MuzzleFlash(pos,dir,flashLength,flashTint,compact || tier < 2);
            }
            if (!sheetFlash)
                Emit(pos,dir,core,edge,count,suppressed ? 1f : 5f,size,heavy ? .064f : .048f,0,
                    heavy ? 24 : 13,false,false,Style.Flash);
            // Mobile devices use one short flash only at low detail.
            if (tier < 1 || suppressed) return;
            Color smoke = cold ? new Color(.55f,.89f,1f,.26f) : new Color(.72f,.69f,.64f,.21f);
            Burst(pos,dir,smoke,new Color(.42f,.44f,.46f,.08f),launcher ? 5 : 2,
                launcher ? 2.6f : 1.1f,size,launcher ? .53f : .24f,-.05f,18,true);
            if (tier >= 2 && (heavy || fire || energy))
                Emit(pos,dir,edge,core,3,7f,.024f,.11f,.6f,28,false,false,Style.Spark);
            FlashLighting.Pulse(pos+dir*.12f,edge,heavy ? 2.8f : 1.8f,compact ? .37f : .71f,.065f);
        }

        internal static void Splash(Vector3 pos, float strength, Vector3 drift=default)
        {
            SurfaceMarks.Wave(pos,strength,false);
            Emit(pos,Vector3.up+drift,new Color(.76f,.9f,1f,.68f),new Color(.48f,.72f,.84f,.31f),
                7,2.6f*strength,.052f*strength,.39f,1f,41f,false,false,Style.Splash);
            if (MobileDetail(pos)>=2)
                Burst(pos,Vector3.up,new Color(.77f,.91f,1,.37f),new Color(.78f,.91f,1,.21f),
                    3,.72f*strength,.29f*strength,.38f,.18f,75f,true);
        }

        public static void Impact(Vector3 pos, Vector3 normal, bool flesh)
        {
            Contact(pos,normal,flesh ? ImpactKind.Actor : ImpactKind.Hard);
        }

        internal static void Contact(Vector3 pos, Vector3 normal, ImpactKind kind)
        {
            int detail = MobileDetail(pos);
            bool far = DistanceSquared(pos)>150f*150f;
            if (kind == ImpactKind.Water)
            {
                pos.y = River.SurfaceAt(pos);
                Splash(pos,.82f);
                return;
            }
            pos += normal*.018f;
            if (kind == ImpactKind.Actor)
            {
                Burst(pos,normal,new Color(.54f,.06f,.04f,.84f),new Color(.25f,.035f,.025f,.6f),
                    far ? 2 : 6,2.4f,.054f,.24f,1.2f,38,false);
                return;
            }
            bool soil = kind == ImpactKind.Soil;
            if (!soil)
                Emit(pos,normal,new Color(1f,.87f,.54f),new Color(1f,.49f,.14f),far ? 2 : 5,
                    4.6f,.032f,.17f,1.3f,38,false,false,Style.Spark);
            if (soil || detail>=1)
                Burst(pos,normal,soil ? new Color(.52f,.42f,.27f,.67f) : new Color(.62f,.61f,.57f,.48f),
                    new Color(.4f,.36f,.31f,.26f),soil ? 5 : 3,1.65f,soil ? .32f : .21f,.46f,.07f,41,true);
            if (detail>=2)
                Emit(pos,normal,new Color(.36f,.32f,.25f),new Color(.19f,.17f,.13f),4,
                    3.15f,.043f,.35f,1.5f,54,false,false,Style.Chip);
        }

        // Visual feedback on nearby actors only. The network replay never applies damage.
        static readonly Collider[] grenadeContacts = new Collider[32];
        static readonly System.Collections.Generic.HashSet<Health> grenadeActors =
            new System.Collections.Generic.HashSet<Health>();

        static void GrenadeContacts(Vector3 pos,bool electric,int limit)
        {
            int count=Physics.OverlapSphereNonAlloc(pos,electric?5f:4f,grenadeContacts,
                Physics.AllLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var col=grenadeContacts[i];
                grenadeContacts[i]=null;
                if(!col || grenadeActors.Count>=limit) continue;
                var actor=col.GetComponentInParent<Health>();
                if(!actor || actor.IsDead || actor.invulnerable ||
                    !(actor.GetComponent<PlayerController>() || actor.GetComponent<EnemyAI>() ||
                      actor.GetComponent<Net.RemotePlayer>()) || !grenadeActors.Add(actor)) continue;
                var point=col.bounds.center;
                if(electric)
                    Emit(point,Vector3.up,Color.white,Color.cyan,16,2f,.09f,.42f,0,90,false,true,Style.Spark);
                else
                    Emit(point,Vector3.up,Color.yellow,Color.red,9,.9f,.44f,.85f,-.1f,38,true,false,Style.Fire);
            }
            grenadeActors.Clear();
        }

        internal static void GrenadeBurst(Vector3 pos,int kind)
        {
            var center=pos+Vector3.up*.35f;
            bool detail=MobileDetail(pos)>0;
            if(kind==2 || kind==3) GrenadeContacts(pos,kind==3,detail?6:3);
            if(kind==3)
            {
                Emit(center,Vector3.up,Color.cyan,Color.blue,detail?36:16,8f,.11f,.48f,0,90,false,true,Style.Spark);
                Burst(center,Vector3.up,Color.white,Color.cyan,8,3f,.34f,.32f,0,90,false,true);
                if(detail) FlashLighting.Pulse(center,Color.cyan,5f,1.7f,.25f);
                return;
            }
            Explosion(pos,kind==1?6f:kind==2?4f:5f);
            if(kind==2)
                Emit(center,Vector3.up,Color.yellow,Color.red,detail?30:14,1.8f,.75f,1.65f,-.1f,65,true,false,Style.Fire);
            else
                Emit(center,Vector3.up,new Color(.95f,.74f,.3f),Color.gray,detail?28:12,
                    9f,.12f,.65f,1.6f,86,false,false,Style.Chip);
        }

        public static void Explosion(Vector3 pos, float radius)
        {
            int tier = MobileDetail(pos);
            // Two bursts retain a fireball and smoke even at the lowest tier.
            // A short material pulse replaces a dynamic point light on mobile.
            float scale = Mathf.Clamp(radius*.15f,.48f,1.45f);
            var point = pos+Vector3.up*(.22f*scale);
            // كرة النار والدخان من شبكة الانفجار (64 إطاراً)؛ يبقى المؤثر البرمجي إن لم تتوفر.
            bool sheetBlast = tier >= 1 && SheetFx.Blast(pos,7.5f*scale);
            if (!sheetBlast)
            {
                Emit(point,Vector3.up,new Color(1,.91f,.61f),new Color(1,.54f,.17f),12,
                    6.2f*scale,1.38f*scale,.34f,-.1f,90,true,true,Style.Fire);
                Burst(point,Vector3.up,new Color(.32f,.30f,.28f,.88f),new Color(.12f,.13f,.14f,.75f),
                    8,3.3f*scale,2.05f*scale,1.82f,-.1f,61,true);
            }
            if (tier>=1)
                Emit(point,Vector3.up,new Color(1,.82f,.36f),new Color(1,.38f,.06f),
                    12,11f*scale,.062f,.61f,1.5f,76,false,false,Style.Spark);
            if (tier>=2)
            {
                Emit(point,Vector3.up,new Color(.27f,.24f,.2f),new Color(.1f,.09f,.08f),
                    9,6.6f*scale,.13f,.84f,1.65f,65,false,false,Style.Chip);
                FlashLighting.Pulse(point+Vector3.up*.5f,new Color(1,.58f,.23f),7*scale,1.8f,.23f);
            }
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
        const int LongCueVoiceCount = 4;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        static AudioSource[] voices;
        static float[] voiceStartedAt;
        static int nextVoice;
        static int nextLongCueVoice;
        static GameObject voiceRoot;

        // A small reusable pool avoids creating and destroying GameObjects/AudioSources
        // for every gunshot, reload click, and impact sound.
        static void EnsureVoicePool()
        {
            if (voices != null) return;
            voiceRoot = new GameObject("WAR ZONE SFX Pool");
            Object.DontDestroyOnLoad(voiceRoot);
            voices = new AudioSource[VoiceCount + LongCueVoiceCount];
            voiceStartedAt = new float[voices.Length];
            for (int i = 0; i < voices.Length; i++)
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

        static AudioSource AcquireVoice(bool longCue)
        {
            EnsureVoicePool();
            // Long presentation cues have their own bounded pool, so frequent
            // footsteps and short effects cannot cut off their audible tail.
            int start = longCue ? VoiceCount : 0;
            int count = longCue ? LongCueVoiceCount : VoiceCount;
            int cursor = longCue ? nextLongCueVoice : nextVoice;
            for (int offset = 0; offset < count; offset++)
            {
                int index = start + (cursor + offset) % count;
                if (!voices[index].isPlaying)
                {
                    if (longCue) nextLongCueVoice = (index - start + 1) % count;
                    else nextVoice = (index + 1) % count;
                    return voices[index];
                }
            }

            // Unity priorities run from 0 (critical) to 256 (least important).
            // Recycle the oldest voice in the least important band.
            int oldest = start;
            float oldestTime = voiceStartedAt[start];
            for (int i = start + 1; i < start + count; i++)
            {
                if (voices[i].priority > voices[oldest].priority ||
                    (voices[i].priority == voices[oldest].priority && voiceStartedAt[i] < oldestTime))
                {
                    oldest = i;
                    oldestTime = voiceStartedAt[i];
                }
            }
            if (longCue) nextLongCueVoice = (oldest - start + 1) % count;
            else nextVoice = (oldest + 1) % count;
            return voices[oldest];
        }

        public static AudioClip Get(string id)
        {
            if (!cache.TryGetValue(id, out var c) || c == null) { c = Make(id); cache[id] = c; }
            return c;
        }

        static readonly string[] WalkSteps = { "walk0", "walk1", "walk2", "walk3" };
        static readonly string[] RunSteps = { "run0", "run1", "run2", "run3" };
        internal static string Footstep(bool running, bool hard, bool left) =>
            (running ? RunSteps : WalkSteps)[(hard ? 2 : 0) + (left ? 0 : 1)];

        internal static void PrepareDetails()
        {
            Get("shot_rifle"); Get("shot_smg"); Get("shot_pistol"); Get("shot_sniper"); Get("shot_shotgun");
            Get("uav_launch"); Get("uav_impact"); Get("building_blast");
            Get("aks_out"); Get("aks_in"); Get("aks_rack"); Get("aks_fast"); Get("passby");
            Get("field_far0"); Get("field_far1"); Get("field_far2");
            foreach (var id in WalkSteps) Get(id);
            foreach (var id in RunSteps) Get(id);
            Get("water"); Get("tyre"); Get("fabric");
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
                case "walk0": case "walk1": case "walk2": case "walk3":
                case "run0": case "run1": case "run2": case "run3":
                case "water": case "tyre": case "fabric":
                case "open": case "close": case "heal": case "shield": case "alert":
                case "win": case "end": case "spark": case "latch":
                    return Resources.Load<AudioClip>("Audio/Details/"+id);
                case "aks_out": case "aks_in": case "aks_rack": case "aks_fast":
                case "uav_launch": case "uav_impact": case "building_blast":
                case "shot_green": case "shot_green_fast": case "green_out": case "green_in": case "green_rack":
                    return Resources.Load<AudioClip>("Audio/" + id);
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

        internal static void BuildingBlast(Vector3 point)
        {
            if(GameUI.Instance && GameUI.Instance.WatchingImpact(point))
                Play2D("building_blast", .9f);
            else
                Play("building_blast", point, .9f, 1f, .9f);
        }

        public static void Play(string id, Vector3 pos, float vol = 1f, float pitch = 1f, float spatial = .8f)
        {
            int priority = 32;
            // Existing shared game presentation cues have a quiet room-wide
            // audio layer, while nearby players still hear the positional sound.
            bool roomCue = Net.NetLobby.InRoom && (id == "uav_launch" || id == "building_blast");
            float reach=150f;
            if (spatial > 0f)
            {
                float distance = Mathf.Sqrt(Fx.DistanceSquared(pos));
                bool blast = id == "explosion" || id == "uav_impact" || id == "building_blast";
                bool detail = id=="aks_out" || id=="aks_in" || id=="aks_rack" || id=="aks_fast" ||
                    System.Array.IndexOf(WalkSteps,id)>=0 || System.Array.IndexOf(RunSteps,id)>=0 || id=="water" || id=="tyre" ||
                    id=="release" || id=="seat" || id=="slide" || id=="mag_in" || id=="mag_out" || id=="rack" || id=="spark" || id=="fabric" || id=="latch";
                reach = id == "shot_w16" ? 55f : blast ? 330f : detail ? 46f : 150f;
                if (distance >= reach && !roomCue) return;
                float distant = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(reach*.55f,reach,distance));
                vol *= roomCue ? Mathf.Lerp(1f,.20f,distant) : 1f-distant;
                spatial = Mathf.Lerp(spatial,1f,Mathf.InverseLerp(4f,32f,distance));
                if (roomCue) spatial *= 1f-distant;
                priority = detail ? (distance<8f ? 100 : 192) : distance < 8f ? 48 : blast ? 72 : distance < 45f ? 96 : 160;
            }
            var clip = Get(id);
            if (clip == null) return;
            bool longCue = id == "uav_launch" || id == "building_blast";
            if (longCue) priority = Mathf.Min(priority, 24);
            var a = AcquireVoice(longCue);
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
