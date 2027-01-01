using UnityEngine;

namespace WarZone
{
    // Road surfaces are graded into the survey. Only elevated structures need separate collision.
    public sealed class IslandDistrictBuilder : MonoBehaviour
    {
        PlayerController controller;
        IslandNature nature;
        internal void BindPlayer(PlayerController owner) => controller=owner;

        void Start()
        {
            nature=new IslandNature(transform);
            gameObject.AddComponent<ForestField>().BindPlayer(controller);
            gameObject.AddComponent<GrassField>().BindPlayer(controller);
            River.BuildBridges(transform,HeadlandRoutes.Roads);
            Waterfront();
            Runway();
        }

        void LateUpdate()
        {
            if(controller) nature?.Draw(PlayerController.StreamAt(controller.transform));
        }

        void OnDestroy() { nature?.Release(); if(paint) Destroy(paint); }

        void Waterfront()
        {
            var slab=WorldSurface.Load("Concrete_Floor_Worn_001");
            var steel=WorldSurface.Load("Green_Metal_Rust");
            // Quay meets the last paved link at 2 m. Two finger piers and driven piles.
            River.Box(transform,"Quay",new Vector3(1640,1.68f,-880),Quaternion.identity,new Vector3(54,.7f,68),slab);
            for(int i=-1;i<=1;i+=2)
            {
                float z=-880+23*i;
                River.Box(transform,"Pier",new Vector3(1711,1.68f,z),Quaternion.identity,new Vector3(88,.7f,11),slab);
                for(int j=0;j<6;j++)
                    for(int s=-1;s<=1;s+=2)
                    {
                        var p=new Vector3(1669+16*j,-7,z+s*4.85f);
                        River.Box(transform,"Pile",p,Quaternion.identity,new Vector3(.74f,18.7f,.74f),steel);
                    }
            }
        }

        void Runway()
        {
            // One mesh for threshold bars, edge paint and dashed guidance. No collider lips.
            var v=new System.Collections.Generic.List<Vector3>();
            var tri=new System.Collections.Generic.List<int>();
            void Paint(float x,float z,float w,float h)
            {
                int i=v.Count;
                v.Add(new Vector3(x-w,0,z-h)); v.Add(new Vector3(x-w,0,z+h));
                v.Add(new Vector3(x+w,0,z+h)); v.Add(new Vector3(x+w,0,z-h));
                tri.Add(i);tri.Add(i+1);tri.Add(i+2);tri.Add(i);tri.Add(i+2);tri.Add(i+3);
            }
            for(int i=-10;i<=10;i++) Paint(i*28,0,7,.29f);
            for(int i=-1;i<=1;i+=2)
            {
                Paint(0,i*14,344,.19f);
                for(int j=1;j<=5;j++)
                    for(int k=-1;k<=1;k+=2) Paint(i*322,j*2*k,10,.65f);
            }
            var go=new GameObject("Runway 09-27");
            go.transform.SetParent(transform,false);
            go.transform.position=new Vector3(-1140,20.038f,1025);
            paint=new Mesh { name="Threshold stripes" };
            paint.SetVertices(v); paint.SetTriangles(tri,0); paint.RecalculateNormals();
            go.AddComponent<MeshFilter>().sharedMesh=paint;
            var mr=go.AddComponent<MeshRenderer>();
            mr.sharedMaterial=Gfx.Mat(new Color(.81f,.8f,.71f),.09f);
            mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Mesh paint;
    }
}
