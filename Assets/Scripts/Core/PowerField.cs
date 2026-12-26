using UnityEngine;
using System.Collections.Generic;

namespace WarZone
{
    // Only active casts are replicated. The room clock never changes.
    public sealed class PowerField : MonoBehaviour
    {
        internal static bool Allowed(byte skill) => skill==2 || (skill>=4 && skill<=8);
        internal const float Lifetime=24f;
        internal static readonly Color[] Tints={
            new Color(1,.32f,.08f),new Color(.42f,.91f,1),new Color(.68f,1,.93f),
            new Color(.55f,.94f,.24f),new Color(1,.76f,.2f),new Color(.8f,.38f,1),
            new Color(.38f,.65f,1),new Color(1,.92f,.56f),new Color(1,.78f,.28f)};
        internal static float Range(byte type) => type==5 ? 27 : type==4 ? 23 : type==8 ? 17 : 12;
        internal sealed class CastState
        {
            internal Vector3 point;
            internal float start;
            internal byte type;
            internal PowerDebris effect;
            internal float Radius => PowerField.Range(type);
            internal bool Breaks => Allowed(type) && type!=7;
            internal bool Covers(Vector3 p,float margin=0)
            {
                float dx=point.x-p.x,dz=point.z-p.z,r=Radius+margin;
                return dx*dx+dz*dz<=r*r;
            }
        }
        readonly List<CastState> active=new List<CastState>(8);
        internal int Count=>active.Count;
        internal CastState At(int i)=>active[i];
        ForestField forest;
        IslandTerrainStreamer terrain;
        ProximityProp[] sites;
        Transform viewer;
        void Start()
        {
            terrain=FindFirstObjectByType<IslandTerrainStreamer>();
            forest=FindFirstObjectByType<ForestField>();
            sites=FindObjectsByType<ProximityProp>(FindObjectsSortMode.None);
            var pc=FindFirstObjectByType<PlayerController>();
            if(pc) viewer=pc.transform;
        }

        internal bool Cleared(float x,float z)
        {
            for(int i=0;i<active.Count;i++)
                if(active[i].Breaks && active[i].Covers(new Vector3(x,0,z))) return true;
            return false;
        }

        internal bool Cast(byte type,Vector3 point,float age)
        {
            if(!Allowed(type) || sites==null) return false;
            var ui=GameUI.Instance;
            bool detailed=age<5f && viewer && (viewer.position-point).sqrMagnitude<240f*240f;
            if(ui && ui.Signals) ui.Signals.Play(type,point,age,detailed);
            // An extra near-field accent only for a live cast, never replay historical events.
            if (age<.18f && detailed && AdaptiveGraphics.ActiveQuality>=2 && Fx.DistanceSquared(point)<32*32)
            {
                Color edge=Tints[type];
                edge.a=.58f;
                Fx.Burst(point+Vector3.up*.24f,Vector3.up,edge,Color.white,
                    9,4.4f,.085f,.54f,.28f,74,false);
            }
            if(type==7)
            {
                bool visibleRewind=false;
                for(int i=active.Count-1;i>=0;i--)
                {
                    if (active[i].effect) visibleRewind=true;
                    Restore(i,true);
                }
                if (detailed && !visibleRewind && age<1.25f)
                {
                    var shell = new GameObject("Reverse pulse");
                    shell.transform.SetParent(transform,false);
                    shell.transform.position=point;
                    var pulse=shell.AddComponent<PowerDebris>();
                    pulse.Begin(new CastState { point=point, type=7, start=Time.time-age });
                    pulse.Return(true);
                }
                Fx.Burst(point+Vector3.up,Vector3.up,Tints[7],Color.clear,14,5,.45f,1,0,180,true,true);

                return true;
            }
            if(active.Count>=8) Restore(0,false);
            var cast=new CastState{type=type,point=point,start=Time.time-age};

            if(detailed)
            {
                var go=new GameObject("Element");
                go.transform.SetParent(transform,false);
                go.transform.position=point;
                cast.effect=go.AddComponent<PowerDebris>();
                cast.effect.Begin(cast);
            }
            if(cast.Breaks && forest && age<1) forest.Fell(cast);
            active.Add(cast);
            if(type==8 && terrain) terrain.SetCut(cast,true);
            if(cast.Breaks)
            {
                foreach(var site in sites)
                {
                    if(!site || !site.enterable || !cast.Covers(site.transform.position,site.size*.6f)) continue;
                    site.Break(cast.effect);
                }
                if(forest) forest.RefreshPower(this,cast);
            }
            return true;
        }

        void Restore(int i,bool rewind)
        {
            var c=active[i]; active.RemoveAt(i);
            if(c.type==8 && terrain) terrain.SetCut(c,false);
            if(c.effect) c.effect.Return(rewind);
            if(!c.Breaks) return;
            if(sites!=null) foreach(var site in sites)
                if(site && site.enterable && c.Covers(site.transform.position,site.size*.6f))
                    site.Restore(rewind);
            if(forest) forest.RefreshPower(this,c);
        }
        void Update()
        {
            for(int i=active.Count-1;i>=0;i--)
                if(Time.time-active[i].start>=Lifetime) Restore(i,true);
        }
        void OnDestroy()
        {
            if(!terrain) return;
            foreach(var state in active) if(state.type==8) terrain.SetCut(state,false);
        }

        internal void ClearAll()
        {
            var ui=GameUI.Instance;
            if(ui && ui.Signals) ui.Signals.Clear();
            for(int i=active.Count-1;i>=0;i--) Restore(i,false);
        }
    }
}
