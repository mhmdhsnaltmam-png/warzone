using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Chest-space dorsal surface, calibrated when an outfit is bound.
    internal struct CarryFit
    {
        Transform chest;
        Quaternion basis;
        Vector3 offset;
        internal float StrapSpan {get; private set;}
        internal float Depth {get; private set;}
        internal Pose Pose(Transform frame)
        {
            if(!chest) return new Pose(frame.position+frame.rotation*new Vector3(0,1.28f,-.12f),frame.rotation);
            Quaternion rotation=chest.rotation*basis;
            return new Pose(chest.position+rotation*offset,rotation);
        }

        static readonly List<Vector3> points=new List<Vector3>();
        internal static CarryFit Bind(Transform frame,Transform chest,Transform hips,Transform left,Transform right)
        {
            if(!chest || !left || !right || !hips) return default;
            var fit=new CarryFit { chest=chest,basis=SoldierModel.BindBack(frame,chest,hips,left,right) };
            Quaternion inv=Quaternion.Inverse(chest.rotation*fit.basis);
            Vector3 shoulders=(left.position+right.position)*.5f;
            float width=Vector3.Distance(left.position,right.position);
            float height=Vector3.Distance(hips.position,shoulders);
            var center=inv*(shoulders-chest.position)-Vector3.up*Mathf.Clamp(height*.33f,.12f,.19f);
            // Sample the centre strip only. Arms, loose sleeves and first-person
            // meshes must not push the rack away from the back.
            var baked=new Mesh();
            int[] histogram=new int[64];
            int count=0;
            float front=0;
            try
            {
                foreach(var skin in frame.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if(!skin.sharedMesh || skin.name.StartsWith("FirstPersonArmsMesh_")) continue;
                    skin.BakeMesh(baked);
                    baked.GetVertices(points);
                    Matrix4x4 local=Matrix4x4.Rotate(inv)*Matrix4x4.Translate(-chest.position)*skin.localToWorldMatrix;
                    foreach(var v in points)
                    {
                        var p=local.MultiplyPoint3x4(v)-center;
                        if(Mathf.Abs(p.x)<width*.32f && Mathf.Abs(p.y)<height*.12f && p.z<width*.6f)
                            front=Mathf.Max(front,p.z);
                        if(Mathf.Abs(p.x)>width*.19f || Mathf.Abs(p.y)>height*.19f || p.z>=0 || -p.z>width*.65f) continue;
                        histogram[Mathf.Min(63,(int)(-p.z*250f))]++;
                        count++;
                    }
                }
            }
            finally
            {
                points.Clear();
                if(Application.isPlaying) Object.Destroy(baked); else Object.DestroyImmediate(baked);
            }
            float depth=width*.31f;
            int remaining=Mathf.CeilToInt(.92f*count);
            for(int i=0;count>=12 && i<histogram.Length;i++)
                if((remaining-=histogram[i])<=0){depth=(i+.5f)*.004f;break;}
            fit.Depth=Mathf.Clamp(depth,.065f,.21f);
            fit.StrapSpan=Mathf.Clamp(fit.Depth+front+.009f,.16f,.34f);
            fit.offset=center-Vector3.forward*fit.Depth;
            return fit;
        }
    }

    // Project the broad side of a weapon and the outside of each pack onto
    // the same two-centimetre lattice. Store metres, not model pivot offsets.
    internal sealed class RackSurface
    {
        const int W=19,H=23;
        internal const float BagScale=.95f, GunScale=.72f;
        internal static readonly Quaternion Rotation=Quaternion.LookRotation(
            new Vector3(-.62f,1,0),new Vector3(-1,-.62f,0));
        // The magazine faces outwards. Turn the opposite rail around the chest normal.
        static readonly Quaternion Right=Quaternion.LookRotation(Vector3.up,Vector3.left);
        static readonly Quaternion Left=Quaternion.LookRotation(Vector3.down,Vector3.right);
        readonly float[,] sides=new float[2,H];
        internal float RailDepth {get;private set;}
        static readonly RackSurface[] bags=new RackSurface[BackPack.Models.Length];
        static readonly List<Vector3> vertices=new List<Vector3>();
        readonly float[] outer=new float[W*H];
        internal Vector3 Center {get;private set;}
        internal float Peak {get;private set;}
        internal int Samples {get;private set;}
        static Matrix4x4 Local(Transform node,Transform root)
        {
            var m=Matrix4x4.identity;
            while(node && node!=root)
            {
                m=Matrix4x4.TRS(node.localPosition,node.localRotation,node.localScale)*m;
                node=node.parent;
            }
            return m;
        }
        static readonly Dictionary<(string,int),RackSurface> guns=new Dictionary<(string,int),RackSurface>();
        internal static RackSurface Gun(Transform root)
        {
            var flip=root.GetComponent<GunFlip>();
            if(!flip || string.IsNullOrEmpty(flip.key)) return new RackSurface(root);
            var key=(flip.key,flip.bits);
            if(!guns.TryGetValue(key,out var surface)) guns[key]=surface=new RackSurface(root);
            return surface;
        }
        internal static RackSurface Pack(Transform model,int index)
        {
            if(bags[index]==null) bags[index]=new RackSurface(model,true);
            return bags[index];
        }
        internal RackSurface(Transform root,bool pack=false)
        {
            var filters=root.GetComponentsInChildren<MeshFilter>(true);
            var bounds=new Bounds();
            bool first=true;
            foreach(var f in filters)
            {
                if(!f.sharedMesh) continue;
                var m=Local(f.transform,root);
                var box=f.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    Vector3 p=m.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,
                        new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                    if(first){bounds=new Bounds(p,Vector3.zero);first=false;} else bounds.Encapsulate(p);
                }
            }
            Center=pack ? Vector3.zero : bounds.center;
            foreach(var f in filters)
            {
                var mesh=f.sharedMesh;
                if(!mesh || !mesh.isReadable) continue;
                var m=Local(f.transform,root);
                mesh.GetVertices(vertices);
                foreach(var v in vertices)
                {
                    Vector3 p=m.MultiplyPoint3x4(v)-Center;
                    p=pack ? new Vector3(-p.x,p.y,p.z)*BagScale : Rotation*p*GunScale;
                    // In chest space the inside face of the weapon points +Z.
                    var rail=pack ? p : Right*((m.MultiplyPoint3x4(v)-Center)*GunScale);
                    int row=Mathf.RoundToInt(rail.y*50f)+H/2;
                    if(row>=0 && row<H && (!pack || rail.z>.015f))
                    {
                        sides[0,row]=Mathf.Max(sides[0,row],rail.x);
                        sides[1,row]=Mathf.Max(sides[1,row],-rail.x);
                    }
                    int x=Mathf.RoundToInt(p.x*50f)+W/2, y=Mathf.RoundToInt(p.y*50f)+H/2;
                    if(x<0 || x>=W || y<0 || y>=H || p.z<=0) continue;
                    int cell=y*W+x;
                    outer[cell]=Mathf.Max(outer[cell],p.z);
                    Peak=Mathf.Max(Peak,p.z);
                    Samples++;
                }
            }
            if(pack) RailDepth=Peak*.52f;
            vertices.Clear();
            if(!pack && Samples==0) Peak=bounds.extents.x*GunScale;
        }
        readonly float[] cached=new float[BackPack.Models.Length];
        internal float Contact(int bag)
        {
            if(bag<0 || bag>=bags.Length || bags[bag]==null) return Peak;
            if(cached[bag]>0) return cached[bag];
            var pack=bags[bag];
            float depth=pack.Peak;
            for(int i=0;i<outer.Length;i++)
            {
                if(outer[i]<=0f) continue;
                for(int y=Mathf.Max(0,i/W-1);y<=Mathf.Min(H-1,i/W+1);y++)
                for(int x=Mathf.Max(0,i%W-1);x<=Mathf.Min(W-1,i%W+1);x++)
                    depth=Mathf.Max(depth,outer[i]+pack.outer[y*W+x]);
            }
            if(Samples==0) depth+=Peak;
            return cached[bag]=depth;
        }
        readonly float[,] distances=new float[2,BackPack.Models.Length];
        internal Vector3 Offset(int bag,bool left)
        {
            if(bag<0 || bag>=bags.Length || bags[bag]==null) return Vector3.back*Contact(bag);
            var pack=bags[bag];
            int side=left ? 1 : 0;
            if(distances[side,bag]==0)
            {
                float x=0;
                for(int i=0;i<H;i++)
                {
                    float inner=sides[1,left ? H-1-i : i];
                    for(int j=Mathf.Max(0,i-1);j<=Mathf.Min(H-1,i+1);j++)
                        x=Mathf.Max(x,pack.sides[side,j]+inner);
                }
                distances[side,bag]=x;
            }
            return new Vector3((left ? -1 : 1)*distances[side,bag],0,-pack.RailDepth);
        }
        internal void Place(Transform mount,Pose pose,int bag,bool left=false)
        {
            bool packed=bag>=0 && bag<bags.Length && bags[bag]!=null;
            Quaternion q=pose.rotation*(packed ? (left ? Left : Right) : Rotation);
            mount.SetPositionAndRotation(pose.position+pose.rotation*Offset(bag,left)-q*(Center*GunScale),q);
        }
    }
}
