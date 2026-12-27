using UnityEngine;

namespace WarZone
{
    // Persistent resources shared by the burst pool. No UnityEngine.Random calls here:
    // visual variation must not change weapon spread or game simulation.
    internal sealed class BurstVisuals
    {
        internal enum Style { Sprite, Smoke, Spark, Flash, Splash, Fire, Chip }
        readonly Material cloud;
        readonly Texture2D density;
        readonly Gradient smoke = new Gradient();
        readonly Gradient fire = new Gradient();
        readonly AnimationCurve billow = AnimationCurve.EaseInOut(0,.26f,1,1.55f);
        readonly AnimationCurve drift = AnimationCurve.EaseInOut(0,1,1,.13f);
        readonly AnimationCurve flash = AnimationCurve.Linear(0,1,1,.15f);

        internal BurstVisuals(Material source)
        {
            var white = new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) };
            smoke.SetKeys(white,new[] { new GradientAlphaKey(.08f,0),new GradientAlphaKey(1,.16f),
                new GradientAlphaKey(.55f,.55f),new GradientAlphaKey(0,1) });
            fire.SetKeys(new[] { new GradientColorKey(Color.white,0),
                    new GradientColorKey(new Color(1,.63f,.23f),.38f),
                    new GradientColorKey(new Color(.39f,.21f,.12f),1) },
                new[] { new GradientAlphaKey(1,0),new GradientAlphaKey(.88f,.34f),new GradientAlphaKey(0,1) });
            if (!source) return;
            density = DensityMap();
            cloud = new Material(source) { mainTexture = density, name = "Suspended dust" };
        }

        static Texture2D DensityMap()
        {
            const int size = 96;
            var map = new Texture2D(size,size,TextureFormat.RGBA32,true)
                { wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
            var pixels = new Color32[size*size];
            for (int y=0; y<size; y++)
                for (int x=0; x<size; x++)
                {
                    float u=(x+.5f)/size, v=(y+.5f)/size;
                    float d=4*((u-.5f)*(u-.5f)+(v-.5f)*(v-.5f));
                    float n=.6f*Mathf.PerlinNoise(4*u+11,4*v+8)+.28f*Mathf.PerlinNoise(10*u,10*v)
                        +.12f*Mathf.PerlinNoise(24*u,24*v);
                    float a=Mathf.SmoothStep(0,1,(1-d)*1.55f)*Mathf.Clamp01((n-.2f)*1.85f);
                    pixels[y*size+x]=new Color32(255,255,255,(byte)(255*a));
                }
            map.SetPixels32(pixels);
            map.Apply(true,true);
            return map;
        }

        internal void Apply(ParticleSystem ps, ParticleSystemRenderer renderer, Material sprite, Style style,
            AnimationCurve shape)
        {
            bool haze = style == Style.Smoke;
            bool flame = style == Style.Fire;
            bool stretch = style == Style.Spark || style == Style.Flash || style == Style.Splash;
            renderer.sharedMaterial = (haze || flame || style == Style.Chip) && cloud ? cloud : sprite;
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.velocityScale = style == Style.Spark ? .018f : style == Style.Splash ? .009f : .006f;
            renderer.lengthScale = style == Style.Flash ? 1.35f : 1f;
            var main = ps.main;
            main.startRotation = haze || flame || style == Style.Chip ?
                new ParticleSystem.MinMaxCurve(-Mathf.PI,Mathf.PI) : new ParticleSystem.MinMaxCurve(0);
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = haze || flame;
            if (rotation.enabled) rotation.z = new ParticleSystem.MinMaxCurve(-.87f,.87f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = haze;
            if (haze)
            {
                velocity.space = ParticleSystemSimulationSpace.World;
                velocity.speedModifier = new ParticleSystem.MinMaxCurve(1,drift);
                velocity.x = .32f;
                velocity.y = .28f;
                velocity.z = .14f;
            }
            if (haze || flame)
            {
                var color = ps.colorOverLifetime;
                color.color = haze ? smoke : fire;
            }
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1,haze ? billow : style == Style.Flash ? flash : shape);
        }

        internal void Release()
        {
            if (cloud) Object.Destroy(cloud);
            if (density) Object.Destroy(density);
        }
    }
}
