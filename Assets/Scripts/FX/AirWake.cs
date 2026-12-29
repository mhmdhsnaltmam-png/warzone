using UnityEngine;

namespace WarZone
{
    internal struct AirWake
    {
        float next;
        bool wasHigh;
        internal void Sample(Vector3 at,int mode)
        {
            if (Time.time<next) return;
            next=Time.time+(AdaptiveGraphics.ActiveQuality>=2 ? .16f : .29f);
            if (Fx.DistanceSquared(at)>52*52) { wasHigh=false; return; }
            bool jet=mode==3;
            float reach=jet ? .65f : mode==1 ? 1.6f : 3.8f;
            if (!Physics.Raycast(at+Vector3.up*.3f,Vector3.down,out var hit,reach+.3f,
                ~(1<<2),QueryTriggerInteraction.Ignore))
            {
                wasHigh=true;
                return;
            }
            bool emit=!jet || wasHigh;
            wasHigh=false;
            if (!emit || hit.normal.y<.7f) return;
            var point=hit.point;
            float surface = point.y < River.Level ? River.SurfaceAt(point) : River.Level;
            bool water=point.y<surface;
            if (water) point.y=surface;
            if (jet) Sfx.Play("tyre",point,.72f,.73f,1f);
            if (!jet && !water && (!IslandTerrainStreamer.IsTerrain(hit.collider) ||
                ForestField.HardSurface(point.x,point.z))) return;
            float strength = jet ? 1.8f : (mode==1 ? .6f : 1.15f) *
                Mathf.Lerp(1f,.29f,Mathf.Clamp01((hit.distance-.3f)/reach));
            if (!jet && AdaptiveGraphics.ActiveQuality>=2)
            {
                float angle = Time.time*6.4f;
                Vector3 outward = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Vector3 offset = outward*(mode==1 ? .22f : .76f);
                GroundContactFx.Spray(point+offset,water,strength,outward*1.65f);
                GroundContactFx.Spray(point-offset,water,strength,-outward*1.65f);
            }
            else GroundContactFx.Spray(point,water,strength);
        }
    }
}
