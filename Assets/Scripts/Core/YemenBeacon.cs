using UnityEngine;

namespace WarZone
{
    public sealed class YemenBeacon : MonoBehaviour
    {
        const int N = 24;
        readonly Vector3[] vertices = new Vector3[(N+1)*4];
        Mesh cloth;
        MeshRenderer view;
        float next;

        internal static void Build(Transform parent)
        {
            Vector3 site = new Vector3(-18, IslandTerrainStreamer.MeshHeight(-18,7), 7);
            var tower = GlbLoader.Spawn("Bld_Tower", 42, parent, site, 0, true, true, true, true);
            if (!tower) return;
            tower.transform.localScale = BuildingEntrances.ModelScale("Bld_Tower");
            Gfx.Prim(PrimitiveType.Cylinder, tower.transform, Vector3.up*48,
                new Vector3(.24f,6.2f,.24f),Color.gray,false);
            var flag = new GameObject("Yemen");
            flag.transform.SetParent(tower.transform,false);
            flag.transform.localPosition = Vector3.up*54;
            flag.AddComponent<YemenBeacon>().Init();
        }

        void Init()
        {
            cloth = new Mesh {name="Yemen flag"};
            cloth.MarkDynamic();
            Wave();
            cloth.subMeshCount = 3;
            for (int row=0;row<3;row++)
            {
                var indices = new int[12*N];
                for (int x=0;x<N;x++)
                {
                    int a=row*(N+1)+x,b=a+1,c=a+N+1,d=c+1,k=x*12;
                    indices[k]=a; indices[k+1]=b; indices[k+2]=c;
                    indices[k+3]=b; indices[k+4]=d; indices[k+5]=c;
                    for(int j=0;j<6;j++) indices[k+6+j]=indices[k+5-j];
                }
                cloth.SetTriangles(indices,row);
            }
            cloth.bounds = new Bounds(new Vector3(9,-5,0),new Vector3(20,13,6));
            var normals = new Vector3[vertices.Length];
            for(int i=0;i<normals.Length;i++) normals[i]=Vector3.back;
            cloth.normals=normals;
            gameObject.AddComponent<MeshFilter>().sharedMesh=cloth;
            view=gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterials=new[]{Gfx.Mat(new Color(.82f,.015f,.08f)),Gfx.Mat(Color.white),Gfx.Mat(Color.black)};
        }

        void Update()
        {
            if(!view || !view.isVisible || Time.time<next) return;
            next=Time.time+.033f;
            Wave();
        }

        void Wave()
        {
            for(int i=0;i<=N;i++)
            {
                float u=i/(float)N, phase=10*u-4*Time.time;
                for(int row=0;row<4;row++)
                    vertices[row*(N+1)+i]=new Vector3(18*u,-3*row-u+.38f*u*Mathf.Sin(phase),
                        u*(1.65f*Mathf.Sin(phase+row*.19f)+.36f*Mathf.Sin(phase*2)));
            }
            cloth.vertices=vertices;
        }

        void OnDestroy() { if(cloth) Destroy(cloth); }
    }
}
