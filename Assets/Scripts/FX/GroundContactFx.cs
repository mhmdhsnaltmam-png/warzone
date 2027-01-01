using UnityEngine;

namespace WarZone
{
    // One distance accumulator per actor. Remote avatars supply interpolated positions.
    internal struct GroundContactFx
    {
        Vector3 previous;
        float travel, airTime, nextSound;
        bool seen, left;

        internal void Sample(Vector3 feet, Vector3 right, bool airborne, bool crouch, bool remote)
        {
            Vector3 delta = feet-previous;
            previous = feet;
            if (!seen || delta.sqrMagnitude>4f || Fx.DistanceSquared(feet)>65f*65f)
            {
                seen=true;
                airTime=travel=0;
                return;
            }
            float dt=Time.deltaTime;
            if (dt<=0) return;
            if (!remote) MoveFx.RunTrail(feet,delta,dt,airborne);
            if (airborne || (remote && Mathf.Abs(delta.y)>dt*2.8f))
            {
                airTime+=dt;
                travel=0;
                return;
            }
            bool landing=airTime>.18f;
            float impact = Mathf.InverseLerp(.18f,1.05f,airTime);
            airTime=0;
            delta.y=0;
            float distance=delta.magnitude;
            bool run=distance>dt*4.6f;
            travel+=distance;
            if (!landing && (distance<=.0001f || travel<(run ? 1.76f : crouch ? .86f : 1.38f) || Time.time<nextSound)) return;
            // Keep the fractional stride so frame quantization does not drift over a long run.
            travel = landing ? 0f : Mathf.Clamp(travel - (run ? 1.76f : crouch ? .86f : 1.38f),0f,.32f);
            nextSound=Time.time+.16f;
            left=!left;
            Vector3 at=feet+right*(left ? -.105f : .105f);
            if (!Physics.Raycast(at+Vector3.up*.34f,Vector3.down,out var hit,.69f,~(1<<2),QueryTriggerInteraction.Ignore)
                || hit.normal.y<.6f) return;
            at=hit.point;
            if (!remote) MoveFx.FootStep(at,hit.normal,delta,run);
            float surface = at.y < River.Level ? River.SurfaceAt(at) : River.Level;
            bool wet=at.y<surface;
            bool hard=!wet && (!IslandTerrainStreamer.IsTerrain(hit.collider) ||
                at.y>42f || ForestField.HardSurface(at.x,at.z));
            if (wet) at.y=surface;
            float gain=landing ? .81f : crouch ? .14f : run ? .49f : .32f;
            Sfx.Play(wet ? "water" : Sfx.Footstep(run || landing,hard,left),at,gain,
                landing ? .72f : left ? .96f : 1.045f,remote ? 1f : .48f);
            if (hard || Fx.DistanceSquared(at)>28f*28f) return;
            if (!wet && AdaptiveGraphics.ActiveQuality>=2 && distance>.001f)
                FootprintPool.Print(at,hit.normal,delta);
            if (!landing && !run && !wet) return;
            float strength = landing ? Mathf.Lerp(.86f,1.46f,impact) : .72f;
            var drift = -Vector3.ClampMagnitude(delta / dt,6f)*.075f;
            Spray(at,wet,strength,drift);
            if (impact > .5f && AdaptiveGraphics.ActiveQuality >= 2 && Fx.DistanceSquared(at)<16*16)
                Spray(at + right*(left ? .21f : -.21f),wet,strength*.68f,drift + right*(left ? .78f : -.78f));
        }

        internal static void Spray(Vector3 at,bool wet,float strength,Vector3 drift=default)
        {
            if (wet) { Fx.Splash(at+Vector3.up*.035f,strength,drift); return; }
            Color tint=new Color(.61f,.49f,.32f,.42f);
            Fx.Burst(at+Vector3.up*.04f,Vector3.up+drift,tint,new Color(tint.r,tint.g,tint.b,.09f),
                AdaptiveGraphics.ActiveQuality>=2 ? 5 : 3,1.2f*strength,
                .28f*strength,.57f,-.02f,52,true);
        }
    }
}
