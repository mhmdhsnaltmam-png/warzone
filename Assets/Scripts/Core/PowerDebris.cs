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
        PowerArt art;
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
                var rig=CameraRig.I;
                art=new PowerArt(transform,glow,state.type,rig && rig.cam ? rig.cam.transform : null);
            }
            if(state.type==5)
                heart=Gfx.Prim(PrimitiveType.Sphere,transform,Vector3.up*10,Vector3.one*4,Color.black);
            if(Time.time-state.start<.5f)
            {
                if(state.type==4 || state.type==8)
                    Fx.Burst(Target,Vector3.up,new Color(.64f,.5f,.33f,.65f),Color.clear,12,6,.9f,1.2f,.32f,85,true);
                Fx.Burst(Target,Vector3.up,tint,Color.clear,20,13,.8f,1.4f,.4f,120,true);
            }
            if(state.type!=8) Scatter();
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

        struct Corner
        {
            internal Vector3 point;
            internal Vector2 uv;
        }

        // Clip each triangle to both half spaces and interpolate UVs at the seam.
        static int Clip(Corner[] triangle,Corner[] output,float height,bool top)
        {
            int count=0;
            var a=triangle[2];
            foreach(var b in triangle)
            {
                bool insideA=(a.point.y>=height)==top,insideB=(b.point.y>=height)==top;
                if(insideA!=insideB)
                {
                    float t=(height-a.point.y)/(b.point.y-a.point.y);
                    output[count++]=new Corner {point=Vector3.Lerp(a.point,b.point,t),uv=Vector2.Lerp(a.uv,b.uv,t)};
                }
                if(insideB) output[count++]=b;
                a=b;
            }
            return count;
        }

        void Slice(Transform source,Vector3[] vertices,Vector2[] uv,int[] ids,Material surface,ref int left)
        {
            var triangle=new Corner[3];
            var polygon=new Corner[4];
            var halves=new List<Corner>[] {new List<Corner>(),new List<Corner>()};
            for(int j=0;j+2<ids.Length && left>0;j+=3,left--)
            {
                for(int k=0;k<3;k++)
                {
                    int id=ids[j+k];
                    triangle[k].point=source.TransformPoint(vertices[id]);
                    if(uv.Length==vertices.Length) triangle[k].uv=uv[id];
                }
                for(int h=0;h<2;h++)
                {
                    int count=Clip(triangle,polygon,Target.y,h==1);
                    for(int k=2;k<count;k++)
                    {
                        halves[h].Add(polygon[0]); halves[h].Add(polygon[k-1]); halves[h].Add(polygon[k]);
                    }
                }
            }
            foreach(var half in halves)
            {
                if(half.Count==0 || pieces.Count>=budget) continue;
                var v=new Vector3[half.Count]; var u=new Vector2[v.Length]; var ix=new int[v.Length];
                Vector3 pivot=Vector3.zero;
                for(int k=0;k<v.Length;k++)
                {
                    v[k]=half[k].point; pivot+=v[k]; u[k]=half[k].uv; ix[k]=k;
                }
                Emit(v,u,ix,pivot/v.Length,surface);
            }
        }

        void Emit(Vector3[] v,Vector2[] u,int[] ix,Vector3 pivot,Material surface)
        {
            for(int i=0;i<v.Length;i++) v[i]-=pivot;
            var chunk=new Mesh();
            if(v.Length>65000) chunk.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            chunk.vertices=v; chunk.uv=u; chunk.triangles=ix;
            chunk.RecalculateNormals(); chunk.UploadMeshData(true);
            var go=new GameObject("Fragment");
            go.transform.SetParent(transform,false); go.transform.position=pivot;
            go.AddComponent<MeshFilter>().sharedMesh=chunk;
            var r=go.AddComponent<MeshRenderer>(); r.sharedMaterial=surface;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Add(go.transform,chunk);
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
                    if(cast.type==8)
                    {
                        Slice(mf.transform,verts,uv,ids,materials[sub],ref left);
                        if(left<=0 || pieces.Count>=budget) return;
                        continue;
                    }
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
                        Emit(v,u,ix,pivot/v.Length,materials[sub]);
                        if(pieces.Count>=budget) return;
                    }
                    if(left<=0) return;
                }
            }
        }

        internal void Return(bool animate)
        {
            if(!animate){ Destroy(gameObject); return; }
            enabled=true;
            rewindAt=Time.time; rewindAge=Mathf.Min(Time.time-cast.start,4f);
            tint=PowerField.Tints[7];
            if(heart) heart.SetActive(false);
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
                art?.Hide();
                enabled=false;
                if(heart) heart.SetActive(false);
                return;
            }
            art?.Draw(rewindAt>=0 ? Time.time-rewindAt : age,rewindAt>=0);
            if(heart) heart.transform.localScale=Vector3.one*(4*Mathf.Clamp01(5-age));
            if(rewindAt<0 && Time.time>=pulse && age<(cast.type==8?.55f:cast.type==6 || cast.type==4 ? 1.45f : 4f))
            {
                pulse=Time.time+.28f;

                Vector3 radial=Radial(age*6);
                if(cast.type==4)
                {
                    float r=Mathf.Min(23,.5f+age*20);
                    for(int n=0;n<4;n++)
                    {
                        Vector3 pos=Target+Radial(age*3+n*1.571f)*r;
                        pos.y=IslandTerrainStreamer.MeshHeight(pos.x,pos.z)+.2f;
                        Fx.Burst(pos,Vector3.up,new Color(.63f,.53f,.39f,.55f),Color.clear,4,3,1,1,.2f,65,true);
                    }
                }
                else if(cast.type==5)
                    Fx.Burst(Target+radial*5+Vector3.up*7,Vector3.up*3-radial*5,tint,Color.clear,6,7,.14f,.9f,0,9,false);
                else Fx.Burst(Target+radial*3,Vector3.up,tint,Color.clear,9,9,.22f,.8f,.3f,42,false);
            }
            for(int i=0;i<pieces.Count;i++)
            {
                var v=pieces[i];
                float a=Mathf.Min(age,4f);
                var d=Radial(i*2.4f+a*4);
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
                    float r=cast.type==5 ? Mathf.Max(0,1-a*.3f)*(6+i%10) : 1.5f+a*1.7f;
                    if(cast.type==5) v.t.localScale=v.scale*(1-Mathf.SmoothStep(0,1,(a-2.25f)/.95f));
                    p=Vector3.Lerp(v.start,Target+d*r+Vector3.up*(cast.type==5?10:a*6+i%5),a*1.6f);
                }
                if(cast.type==8)
                {
                    bool top=v.start.y>=Target.y;
                    float fall=Mathf.Max(0,t-(top?.12f:.62f));
                    float slide=Mathf.SmoothStep(0,1,fall/.76f);
                    p=v.start+Vector3.right*(top?3f:-.7f)*slide;
                    p.y=Mathf.Max(Mathf.Min(v.floor,v.start.y),v.start.y-4.905f*fall*fall);
                    v.t.SetPositionAndRotation(p,Quaternion.AngleAxis((top?-21f:6f)*slide,Vector3.forward)*v.basis);
                    v.t.localScale=v.scale*(1-Mathf.SmoothStep(0,1,a-3f));
                    continue;
                }
                v.t.SetPositionAndRotation(p,Quaternion.Euler(t*(65+i*4),t*124,t*49)*v.basis);
                if(cast.type!=5) v.t.localScale=v.scale*(1-Mathf.SmoothStep(0,1,(a-3f)));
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
                    case 2: p=center+Radial(4*angle)*(1+u*8)+Vector3.up*(u*22); break;
                    case 5: p=center+Vector3.up*9.4f+Radial(angle*2)*(2+6*u)+Vector3.up*Mathf.Sin(angle)*2; break;
                    case 6: p=center+Vector3.up*(u*48)+Radial(i*7.3f+Mathf.Floor(t*10))*Mathf.Min(u*14,2); break;
                    case 7: p=center+Radial(-angle*2)*(2+10*(1-Mathf.Repeat(t*.7f+u,1)) )+Vector3.up*u*6; break;
                    case 8:
                        float r=17*Mathf.SmoothStep(0,1,t/.28f);
                        p=Radial(angle)*r;
                        break;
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
    // Visual-only layers. The room still owns impact position, age and restoration.
    internal sealed class PowerArt
    {
        readonly LineRenderer[] strokes;
        readonly Transform view;
        readonly Light flash;
        readonly bool rich;
        readonly byte skill;
        readonly Color tint;
        const float Tau=2f*Mathf.PI;
        const int Steps=64;

        internal PowerArt(Transform parent, Material material, byte type, Transform camera)
        {
            view=camera;
            skill=type;
            tint=PowerField.Tints[type];
            rich=AdaptiveGraphics.ActiveQuality>=2;
            int count=type==7 ? 5 : type==8 ? 3 : rich ? 5 : 3;
            strokes=new LineRenderer[count];
            for(int i=0;i<count;i++)
            {
                var child=new GameObject("Power arc");
                child.transform.SetParent(parent,false);
                var line=strokes[i]=child.AddComponent<LineRenderer>();
                line.sharedMaterial=material;
                line.useWorldSpace=false;
                line.positionCount=Steps+1;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows=false;
                line.enabled=false;
            }
            if(rich && (type==6 || type==8 || type==4))
            {
                flash=parent.gameObject.AddComponent<Light>();
                flash.type=LightType.Point;
                flash.color=tint;
                flash.range=14;
                flash.shadows=LightShadows.None;
                flash.enabled=false;
            }
        }

        internal void Hide()
        {
            foreach(var line in strokes) line.enabled=false;
            if(flash) flash.enabled=false;
        }

        static Vector3 Ring(float a) => new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        static Vector3 Bolt(int i,float seed)
        {
            float h=i*.75f;
            return Vector3.up*h+Ring(i*7.31f+seed)*Mathf.Min(h*.55f,1.4f)
                +Vector3.right*(h*.11f*Mathf.Sin(seed+i*.14f));
        }

        internal void Draw(float t,bool reverse)
        {
            float duration=reverse ? 1.25f : skill==8 ? .62f : skill==4 ? 1.65f : skill==6 ? 1.45f : 4.6f;
            if(t>=duration) { Hide(); return; }
            float fade=Mathf.Clamp01((duration-t)*4);
            float strike=Mathf.Exp(-t*8)+.55f*Mathf.Exp(-Mathf.Abs(t-.28f)*23);
            if(flash)
            {
                flash.intensity=skill==6 ? 9*strike : 5*Mathf.Exp(-t*10);
                flash.enabled=!reverse && flash.intensity>.08f;
            }
            Vector3 right=view ? view.right : Vector3.right;
            right.y=0;
            right=right.sqrMagnitude>.001f ? right.normalized : Vector3.right;
            Vector3 up=Vector3.up;
            Vector3 forward=Vector3.Cross(right,up);
            Vector3 center=up*4;
            for(int j=0;j<strokes.Length;j++)
            {
                var line=strokes[j];
                bool halo=j==1;
                Color c=reverse ? PowerField.Tints[7] : tint;
                float width=halo ? .65f : .105f;
                float alpha=halo ? .22f : .94f;
                if(reverse)
                {
                    width=j==1?.32f:j>=3?.12f:.07f;
                    if(j==2) alpha=.65f;
                }
                else if(skill==2)
                {
                    width=j==0?.16f:.32f+j*.14f;
                    alpha=j==0?.72f:.18f;
                }
                else if(skill==6)
                {
                    width=j==0?.18f:halo?.95f:.065f;
                    alpha*=Mathf.Clamp01(strike*2+.17f);
                    if(j==0) c=Color.white;
                }
                else if(skill==5 && j>=2) { width=.09f; alpha=.68f; }
                else if(skill==8 && j==0) c=Color.white;
                c.a=alpha*fade;
                line.enabled=true;
                line.startColor=c;
                if(!reverse && (skill==2 || (skill==6 && j>=2))) c.a=0;
                line.endColor=c;
                line.startWidth=width;
                line.endWidth=skill==6 && !reverse ? width*.22f : width;
                int steps=reverse && j>=3 ? 1 : Steps;
                if(line.positionCount!=steps+1) line.positionCount=steps+1;
                float seed=Mathf.Floor(t*12);
                for(int i=0;i<=steps;i++)
                {
                    float u=i/(float)steps, a=Tau*u;
                    Vector3 p;
                    if(reverse)
                    {
                        float angle=j<3 ? a : (j==3 ? 1.57f+Tau*t : 2.2f+t*.7f);
                        float radius=j>=3 ? u*(j==3?5.4f:3.6f) : j==2 ? 5.7f : 6.1f;
                        p=center+(right*Mathf.Cos(angle)+up*Mathf.Sin(angle))*radius;
                    }
                    else if(skill==2)
                    {
                        float theta=4*a+t*9+j*2.4f;
                        p=Ring(theta)*(1+u*7+.36f*Mathf.Sin(2*theta))+up*(22*u)+right*(u*u*3);
                    }
                    else if(skill==5)
                    {
                        float theta=a+t*2+j*.58f;
                        float r=j<2 ? 2.23f : 2.55f+3.4f*u;
                        var vertical=j<2 ? up : (forward*.95f+up*.31f);
                        p=up*10+(right*Mathf.Cos(theta)+vertical*Mathf.Sin(theta))*r;
                    }
                    else if(skill==6)
                    {
                        int branch=6+j*3;
                        p=j<2 ? Bolt(i,seed) : Bolt(branch,seed)+up*(u*7)
                            +Ring(j*2.4f)*u*8+Ring(i*2.3f+seed)*Mathf.Min(.44f,u*3);
                    }
                    else if(skill==8)
                    {
                        float reach=Mathf.SmoothStep(0,1,t/.23f);
                        p=j==2 ? Ring(a)*reach*17 : right*((u-.5f)*34*reach)-forward*.25f;
                    }
                    else
                    {
                        float radius=Mathf.Min(23,.5f+Mathf.Max(0,t-(j<2?0:j*.063f))*20);
                        p=Ring(a)*radius+up*(.35f+.14f*j);
                    }
                    line.SetPosition(i,p);
                }
            }
        }
    }
}
