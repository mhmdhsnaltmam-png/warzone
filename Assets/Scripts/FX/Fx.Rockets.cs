using UnityEngine;
using Style = WarZone.BurstVisuals.Style;

namespace WarZone
{
    public static partial class Fx
    {
        // Two world-space emitters shared across all visible flights. Smoke remains
        // at its original location after a missile turns or returns to its pool.
        static ParticleSystem exhaust, flame;
        static void ClearExhaust()
        {
            if(exhaust) exhaust.Clear();
            if(flame) flame.Clear();
        }

        static ParticleSystem MotorLayer(Style style,int limit)
        {
            EnsureTracerPool();
            var root=new GameObject("Rocket "+style);
            root.transform.SetParent(tracerRoot.transform,false);
            var ps=root.AddComponent<ParticleSystem>();
            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=limit;
            main.loop=true;
            var emission=ps.emission;
            emission.enabled=false;
            var shape=ps.shape;
            shape.enabled=false;
            var color=ps.colorOverLifetime;
            color.enabled=true;
            var renderer=root.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            visuals.Apply(ps,renderer,Mat,style,style==Style.Fire?ShrinkCurve:GrowCurve);
            ps.Play();
            return ps;
        }

        internal static void Ignite(Vector3 at,bool mounted)
        {
            if(DistanceSquared(at)>400*400) return;
            Emit(at,Vector3.up,new Color(1,.95f,.72f),new Color(1,.56f,.2f),6,
                5,.85f,.21f,0,55,false,true,Style.Fire);
            if(!mounted) return;
            Emit(at,Vector3.up,new Color(.64f,.59f,.53f,.55f),new Color(.35f,.33f,.32f,.6f),
                10,6,2.4f,1.55f,-.04f,87,true,false,Style.Smoke);
            if(MobileDetail(at)>0)
                FlashLighting.Pulse(at,new Color(1,.68f,.35f),9,1.4f,.16f);
        }

        internal static void Motor(Vector3 from,Vector3 to,float length)
        {
            Vector3 path=to-from;
            float distance=path.magnitude;
            if(distance<.001f || DistanceSquared(to)>500*500) return;
            bool rich=AdaptiveGraphics.ActiveQuality>=2 && DistanceSquared(to)<180*180;
            if(!exhaust) exhaust=MotorLayer(Style.Smoke,384);
            if(!flame) flame=MotorLayer(Style.Fire,96);
            Vector3 dir=path/distance, nozzle=to-dir*length;
            float width=length<1 ? .55f : 1;
            var puff=new ParticleSystem.EmitParams {
                position=nozzle, velocity=-dir*12, startSize=.78f*width,
                startLifetime=.095f, startColor=new Color(1,.94f,.66f,.96f)
            };
            flame.Emit(puff,1);
            int n=Mathf.Clamp(Mathf.CeilToInt(distance/(width*1.65f)),1,rich?12:5);
            puff.startLifetime=rich?1.45f:.92f;
            puff.startColor=new Color(.78f,.77f,.73f,.43f);
            puff.velocity=Vector3.up*.45f-dir*.7f;
            for(int i=0;i<n;i++)
            {
                puff.position=nozzle-path*((i+.5f)/n);
                puff.startSize=width*(2.1f+.34f*Mathf.Sin(puff.position.x*3+puff.position.z));
                exhaust.Emit(puff,1);
            }
        }

        internal static void FleetBlast(Vector3 pos,bool air)
        {
            // Ground scenery cues remain in the shared world even for distant
            // listeners; the normal camera frustum and mobile tier handle cost.
            if(air && DistanceSquared(pos)>700*700) return;
            if(!air)
            {
                Vector3 scenePoint=pos;
                if(GameUI.Instance) pos=GameUI.Instance.StrikeSurface(pos);
                // Existing game event supplies the scene location. Only scenery
                // presentation is changed; no projectile or damage calculation.
                ProximityProp.CollapseScenery(scenePoint);
                SheetFx.SceneryHorizon(scenePoint);
                if(!SheetFx.Blast(pos,18f)) Explosion(pos,15);
                Emit(pos+Vector3.up*.4f,Vector3.up,new Color(1,.9f,.56f),
                    new Color(1,.31f,.045f),16,5.2f,10.5f,1.5f,-.06f,90,true,true,Style.Fire,true);
                Emit(pos-Vector3.up*.4f,Vector3.up,new Color(.51f,.43f,.34f,.84f),
                    new Color(.34f,.30f,.27f,.64f),16,6f,8.5f,4.5f,.08f,89,true,false,Style.Smoke,true);
                Emit(pos+Vector3.up*2,Vector3.up,new Color(.09f,.085f,.08f,.95f),
                    new Color(.27f,.25f,.23f,.86f),16,2.2f,14f,14f,-.025f,25,true,false,Style.Smoke,true);
                Emit(pos+Vector3.up*.4f,Vector3.up,new Color(1,.55f,.09f),
                    new Color(.54f,.16f,.04f),12,.85f,5f,8f,-.035f,70,true,false,Style.Fire,true);
                Emit(pos+Vector3.up*.8f,Vector3.up,new Color(.53f,.46f,.37f),
                    new Color(.24f,.22f,.21f),14,4.5f,.42f,2.5f,.75f,85,false,true,Style.Chip);
                if(MobileDetail(pos)>0) FlashLighting.Pulse(pos+Vector3.up,new Color(1,.58f,.22f),12,2.1f,.35f);
                return;
            }
            Emit(pos,Vector3.up,Color.white,new Color(1,.62f,.18f),10,7,2.2f,.48f,0,90,true,true,Style.Fire);
            Emit(pos,Vector3.up,new Color(.15f,.14f,.14f,.86f),new Color(.28f,.27f,.26f,.64f),
                10,3.4f,3.2f,2.7f,-.09f,90,true,true,Style.Smoke);
            Emit(pos,Vector3.up,new Color(1,.86f,.51f),new Color(1,.44f,.11f),
                14,15,.09f,1.3f,1.5f,90,false,true,Style.Spark);
            if(MobileDetail(pos)>0) FlashLighting.Pulse(pos,new Color(1,.65f,.34f),10,1.6f,.17f);
        }
    }
}
