using UnityEngine;

namespace WarZone
{
    // Visual feedback for the existing zone only. No damage or zone timing here.
    internal sealed class StormView : MonoBehaviour
    {
        static readonly int Air = Shader.PropertyToID("_WZAir");
        bool linear;
        void PublishAir(Color tint,float density)
        {
            if (linear) tint=tint.linear;
            Shader.SetGlobalVector(Air,new Vector4(tint.r,tint.g,tint.b,density*1.442695f));
        }
        static readonly int StormId = Shader.PropertyToID("_WZStorm");
        Transform eye;
        StormFront front;
        ParticleSystem drops;
        AudioSource wind;
        Material material;
        float nextCheck, strength, clearDensity;
        Color clearColor;
        bool exposed;

        SkyDome daylight;
        internal void Bind(Transform camera, SkyDome light)
        {
            eye=camera;
            daylight=light;
            front=new StormFront(transform.parent);
            clearDensity=RenderSettings.fogDensity;
            clearColor=RenderSettings.fogColor;
            linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
            PublishAir(clearColor,clearDensity);
            wind=gameObject.AddComponent<AudioSource>();
            wind.playOnAwake=false;
            wind.clip=Resources.Load<AudioClip>("Audio/Details/squall");
            wind.volume=0;
            wind.spatialBlend=0;
            wind.loop=true;
            var shader=Shader.Find("Sprites/Default");
            if (!shader) return;
            material=new Material(shader);
            drops=gameObject.AddComponent<ParticleSystem>();
            drops.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=drops.main;
            main.playOnAwake=false;
            main.maxParticles=144;
            main.startSize=.014f;
            main.startSpeed=17f;
            main.startLifetime=.56f;
            main.startColor=new Color(.72f,.86f,1f,.29f);
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var shape=drops.shape;
            shape.shapeType=ParticleSystemShapeType.Box;
            shape.scale=new Vector3(13,13,.15f);
            var renderer=drops.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=material;
            renderer.renderMode=ParticleSystemRenderMode.Stretch;
            renderer.velocityScale=.012f;
            renderer.lengthScale=1;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            transform.rotation=Quaternion.LookRotation(new Vector3(.18f,-1,.07f));
        }

        void LateUpdate()
        {
            if (!eye || !wind || Time.deltaTime<=0f) return;
            front?.Sample(eye.position);
            bool storm=Net.NetLobby.StormActive;
            if (daylight)
            {
                daylight.SampleLight();
                if (clearDensity != daylight.AirDensity || clearColor != daylight.AirColor)
                {
                    clearDensity = daylight.AirDensity;
                    clearColor = daylight.AirColor;
                    if (!storm && strength <= 0)
                    {
                        RenderSettings.fogDensity = clearDensity;
                        RenderSettings.fogColor = clearColor;
                        PublishAir(clearColor,clearDensity);
                    }
                }
            }
            if (!storm && strength<=0) return;
            strength=Mathf.MoveTowards(strength,storm ? 1 : 0,Time.deltaTime*1.35f);
            if (Time.time>=nextCheck)
            {
                nextCheck=Time.time+.25f;
                exposed=!Physics.Raycast(eye.position,Vector3.up,28f,~(1<<2),QueryTriggerInteraction.Ignore);
            }
            Shader.SetGlobalFloat(StormId,strength);
            float amount=strength*(exposed ? 1f : .25f);
            RenderSettings.fogDensity=clearDensity*(1+amount*.6f);
            RenderSettings.fogColor=Color.Lerp(clearColor,new Color(.48f,.62f,.78f),amount*.65f);
            PublishAir(RenderSettings.fogColor,RenderSettings.fogDensity);
            wind.volume=amount*.33f;
            if (strength>0 && !wind.isPlaying && wind.clip && Application.isFocused) wind.Play();
            if (strength<=0) wind.Stop();
            if (!drops) return;
            transform.position=eye.position+Vector3.up*5f-Vector3.right*.9f;
            int tier=AdaptiveGraphics.ActiveQuality;
            if (tier<1 || !exposed || strength<=0)
            {
                if (drops.isPlaying) drops.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            var emission=drops.emission;
            emission.rateOverTime=strength*(tier>=2 ? 220 : 95);
            if (!drops.isPlaying) drops.Play();
        }

        void OnDisable()
        {
            front?.Hide();
            PublishAir(clearColor,clearDensity);
            Shader.SetGlobalFloat(StormId,0);
            if (wind) wind.Stop();
            if (drops) drops.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if (strength>0)
            {
                RenderSettings.fogDensity=clearDensity;
                RenderSettings.fogColor=clearColor;
                strength=0;
            }
        }

        void OnDestroy() { front?.Release(); if (material) Destroy(material); }
    }
}
