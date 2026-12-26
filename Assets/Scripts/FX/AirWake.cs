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
            bool water=point.y<River.Level && River.Distance(point.x,point.z)<12;
            if (water) point.y=River.Level;
            if (jet) Sfx.Play("tyre",point,.72f,.73f,1f);
            if (jet || water || !ForestField.HardSurface(point.x,point.z))
                GroundContactFx.Spray(point,water,jet ? 1.8f : mode==1 ? .6f : 1.15f);
        }
    }
}
