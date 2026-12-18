using UnityEngine;
using System.Collections.Generic;

namespace WarZone
{
    // Reversible paths, bounded independently of the number of triangles in a building.
    public sealed class PowerDebris : MonoBehaviour
    {
        struct Piece
        {
            public Transform t;
            public Vector3 start,scale,velocity;
            public Quaternion basis;
            public float floor;
            public Mesh owned;
            public bool tree;
        }
        readonly List<Piece> pieces=new List<Piece>(48);
        PowerField.CastState cast;
        LineRenderer trace;
        Material glow;
        GameObject heart;
        float rewindAt=-1,rewindAge,pulse;
        int budget;
        Color tint;
        Vector3 Target=>cast.point;
        internal void Begin(PowerField.CastState state)
        {
            cast=state; tint=PowerField.Tints[state.type];
            budget=AdaptiveGraphics.ActiveQuality>=2?44:26;
            var shader=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if(shader)
            {
                glow=new Material(shader);
                trace=gameObject.AddComponent<LineRenderer>();
                trace.sharedMaterial=glow; trace.useWorldSpace=true;
                trace.positionCount=49; trace.startWidth=.28f; trace.endWidth=.1f;
                trace.startColor=Color.white; trace.endColor=tint;
                trace.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if(state.type==5)
                heart=Gfx.Prim(PrimitiveType.Sphere,transform,Vector3.up*10,Vector3.one*4,Color.black);
            if(Time.time-state.start<.5f)
            {
                if(state.type==4 || state.type==0) Fx.Explosion(Target,8);
                Fx.Burst(Target,Vector3.up,tint,Color.clear,20,13,.8f,1.4f,.4f,120,true);
            }
            if(state.type==1 || state.type==3) Spires();
            else Scatter();
        }

        static Vector3 Radial(float a)=>new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        void Scatter()
        {
            for(int i=0;i<12;i++)
            {
                Vector3 dir=Radial(2.4f*i);
                var g=Gfx.Prim(PrimitiveType.Cube,transform,dir*(1+i%5),new Vector3(.29f,.23f,.69f)*(1+i%3),
                    i%2==0 ? new Color(.38f,.29f,.17f) : new Color(.46f,.44f,.4f));
                Add(g.transform,null);
            }
        }
        void Spires()
        {
            bool ice=cast.type==1;
            for(int i=0;i<14;i++)
            {
                var d=Radial(i*2.4f);
                var p=Target+d*(2+i%7);
                p.y=IslandTerrainStreamer.MeshHeight(p.x,p.z);
                var g=Gfx.Prim(ice?PrimitiveType.Cube:PrimitiveType.Cylinder,transform,p-Target,
                    new Vector3(.48f,ice?4+i%4:2+i%3,.5f),ice?tint:new Color(.28f,.4f,.1f));
                g.transform.up=(Vector3.up+d*(ice ? .4f:-.65f)).normalized;
                Add(g.transform,null);
            }
        }
        internal void AddTree(Vector3 p,Mesh mesh,Material material)
        {
            var g=new GameObject("FallingTree");
            g.transform.SetParent(transform,false); g.transform.position=p;
            g.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=g.AddComponent<MeshRenderer>();r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Add(g.transform,mesh,true);
        }
        void Add(Transform t,Mesh owned,bool tree=false)
        {
            int i=pieces.Count;
            Vector3 p=t.position;
            pieces.Add(new Piece{t=t,tree=tree,start=p,scale=t.localScale,basis=t.rotation,owned=owned,
                floor=IslandTerrainStreamer.MeshHeight(p.x,p.z)+.2f,
                velocity=Radial(2.4f*i)*(4+i%9)+Vector3.up*(7+i%11)});
        }

        // Reuse original UVs and materials. Partition nearby walls by triangle centroid.
        internal void Fracture(GameObject model)
        {
            if(pieces.Count>=budget || !model) return;
            int left=30000;
            foreach(var mf in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh=mf.sharedMesh;
                var renderer=mf.GetComponent<MeshRenderer>();
                if(!mesh || !mesh.isReadable || !renderer || !renderer.enabled || mesh.vertexCount>85000) continue;
                var verts=mesh.vertices; var uv=mesh.uv; var materials=renderer.sharedMaterials;
                for(int sub=0;sub<mesh.subMeshCount && sub<materials.Length;sub++)
                {
                    var ids=mesh.GetTriangles(sub);
                    if(ids.Length<3) continue;
                    int stride=3*Mathf.Max(1,Mathf.CeilToInt(ids.Length/(3f*left)));
                    int n=Mathf.Clamp(ids.Length/1800,1,Mathf.Min(20,budget-pieces.Count));
                    var groups=new List<int>[n];
                    for(int j=0;j+2<ids.Length && left>0;j+=stride)
                    {
                        Vector3 center=mf.transform.TransformPoint((verts[ids[j]]+verts[ids[j+1]]+verts[ids[j+2]])/3f);
                        int k=(Mathf.FloorToInt(center.x*.38f)+5*Mathf.FloorToInt(center.y*.45f)+
                            3*Mathf.FloorToInt(center.z*.38f))%n;
                        if(k<0) k+=n;
                        var list=groups[k]??(groups[k]=new List<int>());
                        list.Add(ids[j]); list.Add(ids[j+1]); list.Add(ids[j+2]); left--;
                    }
                    foreach(var group in groups)
                    {
                        if(group==null) continue;
                        var v=new Vector3[group.Count]; var u=new Vector2[v.Length]; var ix=new int[v.Length];
                        Vector3 pivot=Vector3.zero;
                        for(int i=0;i<v.Length;i++)
                        {
                            v[i]=mf.transform.TransformPoint(verts[group[i]]); pivot+=v[i];
                            if(uv.Length==verts.Length) u[i]=uv[group[i]];
                            ix[i]=i;
                        }
                        pivot/=v.Length;
                        for(int i=0;i<v.Length;i++) v[i]-=pivot;
                        var chunk=new Mesh();
                        if(v.Length>65000) chunk.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                        chunk.vertices=v; chunk.uv=u; chunk.triangles=ix;
                        chunk.RecalculateNormals(); chunk.UploadMeshData(true);
                        var go=new GameObject("Fragment");
                        go.transform.SetParent(transform,false); go.transform.position=pivot;
                        go.AddComponent<MeshFilter>().sharedMesh=chunk;
                        var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=materials[sub];
                        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                        Add(go.transform,chunk);
                        if(pieces.Count>=budget) return;
                    }
                    if(left<=0) return;
                }
            }
        }

        internal void Return(bool animate)
        {
            if(!animate){ Destroy(gameObject); return; }
            rewindAt=Time.time; rewindAge=Mathf.Min(Time.time-cast.start,4f);
            tint=PowerField.Tints[7];
        }

        void Update()
        {
            float age=Time.time-cast.start;
            if(rewindAt>=0)
            {
                float t=(Time.time-rewindAt)/1.25f;
                if(t>=1){ Destroy(gameObject);return; }
                age=rewindAge*(1-Mathf.SmoothStep(0,1,t));
            }
            else if(age>5f)
            {
                if(trace) trace.enabled=false;
                if(heart) heart.SetActive(false);
                return;
            }
            if(trace)
            {
                trace.enabled=age<2.8f || cast.type==5 || cast.type==2;
                if(trace.enabled) DrawShape(trace,cast.type,Target,age,1f);
            }
            if(heart) heart.transform.localScale=Vector3.one*(4*Mathf.Clamp01(5-age));
            if(Time.time>=pulse && age<4)
            {
                pulse=Time.time+.28f;
                bool fire=cast.type==0;
                Fx.Burst(Target+Radial(age*6)*3,Vector3.up,tint,fire?Color.gray:Color.clear,9,fire?5:9,fire?1.6f:.38f,1.1f,0,42,true);
            }
            for(int i=0;i<pieces.Count;i++)
            {
                var v=pieces[i];
                float a=Mathf.Min(age,4f);
                var d=Radial(i*2.4f+a*4);
                if(!cast.Breaks)
                {
                    float grow=Mathf.SmoothStep(0,1,a*2-i*.04f);
                    v.t.localScale=v.scale*grow;
                    v.t.position=v.start+v.t.up*(grow*v.scale.y*(cast.type==1 ? .5f:1));
                    continue;
                }
                if(v.tree && cast.type!=5 && cast.type!=2)
                {
                    v.t.rotation=Quaternion.AngleAxis(88*Mathf.SmoothStep(0,1,a/1.55f),Radial(i*2.4f));
                    v.t.localScale=v.scale*(1-Mathf.SmoothStep(0,1,a-3));
                    continue;
                }
                float t=Mathf.Min(a,2.6f);
                Vector3 p=v.start+v.velocity*t-Vector3.up*(9*t*t);
                p.y=Mathf.Max(v.floor,p.y);
                if(cast.type==2 || cast.type==5)
                {
                    float r=cast.type==5 ? Mathf.Max(0,1-a*.3f)*(6+i%10) : 3+a*2;
                    p=Vector3.Lerp(v.start,Target+d*r+Vector3.up*(cast.type==5?10:a*6+i%5),a*1.6f);
                }
                if(cast.type==8) p.x+=Mathf.Sign(v.start.x-Target.x)*t*4;
                v.t.SetPositionAndRotation(p,Quaternion.Euler(t*(65+i*4),t*124,t*49)*v.basis);
                v.t.localScale=v.scale*(1-Mathf.SmoothStep(0,1,(a-3f)));
            }
        }

        internal static void DrawShape(LineRenderer line,byte skill,Vector3 origin,float t,float size)
        {
            var center=Vector3.up*.6f;
            for(int i=0;i<=48;i++)
            {
                float u=i/48f, angle=u*Mathf.PI*2+t*3;
                Vector3 p=center+Radial(angle)*Mathf.Min(PowerField.Range(skill),.5f+t*16);
                switch(skill)
                {
                    case 0: p=center+Radial(angle*3)*(1+u*4)+Vector3.up*u*8; break;
                    case 1: p.y+=Mathf.Abs(Mathf.Sin(8*angle))*3; break;
                    case 2: p=center+Radial(4*angle)*(1+u*8)+Vector3.up*(u*22); break;
                    case 3: p.y+=Mathf.Sin(angle*6)*2+2; break;
                    case 5: p=center+Vector3.up*9.4f+Radial(angle*2)*(2+6*u)+Vector3.up*Mathf.Sin(angle)*2; break;
                    case 6: p=center+Vector3.up*(u*48)+Radial(i*7.3f+Mathf.Floor(t*10))*Mathf.Min(u*14,2); break;
                    case 7: p=center+Radial(-angle*2)*(2+10*(1-Mathf.Repeat(t*.7f+u,1)) )+Vector3.up*u*6; break;
                    case 8: p=center+new Vector3((u-.5f)*34,4+Mathf.Sin(u*3.14f)*2,Mathf.Sin(t*6)*3); break;
                }
                line.SetPosition(i,origin+p*size);
            }
        }
        void OnDestroy()
        {
            foreach(var v in pieces) if(v.owned) Destroy(v.owned);
            if(glow) Destroy(glow);
        }
    }
}
