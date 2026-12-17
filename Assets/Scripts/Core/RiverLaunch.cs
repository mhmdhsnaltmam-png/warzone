using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Hard-chine launch with gunwales, deck, cockpit, windshield and transom.
    public sealed class RiverLaunch : MonoBehaviour
    {
        static Mesh shared;
        static Material[] coatings;
        internal byte Slot { get; private set; }

        internal static void Spawn(Transform parent, byte slot, float x, float z, float yaw)
        {
            var go = new GameObject("RiverLaunch_" + slot);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(new Vector3(x, River.Level, z), Quaternion.Euler(0,yaw,0));
            if (shared == null) shared = Hull();
            if (coatings == null || coatings[0] == null)
                coatings = new[] { Gfx.NewMat(new Color(.075f,.14f,.16f)), Gfx.NewMat(new Color(.66f,.72f,.68f)),
                    Gfx.NewMat(new Color(.9f,.35f,.07f)), Gfx.NewMat(new Color(.07f,.21f,.27f),.85f,.5f) };
            go.AddComponent<MeshFilter>().sharedMesh = shared;
            go.AddComponent<MeshRenderer>().sharedMaterials = coatings;
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1.94f,.85f,4.65f);
            col.center = new Vector3(0,.24f,0);
            go.AddComponent<RiverLaunch>().Slot = slot;
            go.AddComponent<TrainingCar>();
        }

        internal static bool Afloat(Vector3 pos)
        {
            return Mathf.Abs(pos.y - River.Level) < .12f &&
                pos.x*pos.x + pos.z*pos.z < 1810f*1810f && River.Distance(pos.x,pos.z) < 7.8f &&
                IslandTerrainStreamer.MeshHeight(pos.x,pos.z) < River.Level - .22f;
        }

        static Mesh Hull()
        {
            var vertices = new List<Vector3>();
            var groups = new List<int>[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
            void Surface(int group, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var tris = groups[group];
                for (int side=0;side<2;side++)
                {
                    int n = vertices.Count;
                    vertices.Add(a); vertices.Add(side==0 ? b:d); vertices.Add(c); vertices.Add(side==0 ? d:b);
                    tris.Add(n); tris.Add(n+1); tris.Add(n+2); tris.Add(n); tris.Add(n+2); tris.Add(n+3);
                }
            }
            float[] z = { -2.28f,-1.95f,-1.3f,.35f,1.18f,1.8f,2.18f,2.44f };
            float[] width = { .79f,.91f,.98f,1f,.92f,.71f,.43f,.055f };
            Vector3 Point(int section, float x, float y)
            {
                float bow = Mathf.Max(0, z[section]-.7f);
                return new Vector3(width[section]*x, y + .105f*bow*bow, z[section]);
            }
            for (int side=-1;side<=1;side+=2)
            {
                for (int i=0;i<z.Length-1;i++)
                {
                    void Strip(int g,float x,float y,float u,float v) =>
                        Surface(g,Point(i,x*side,y),Point(i,u*side,v),Point(i+1,u*side,v),Point(i+1,x*side,y));
                    Strip(0,0,-.32f,.78f,-.13f);
                    Strip(0,.78f,-.13f,1f,.24f);
                    Strip(2,1f,.24f,1f,.32f);
                    Strip(0,1f,.32f,1f,.43f);
                    Strip(1,1f,.43f,.86f,.43f);
                    Strip(0,.86f,.43f,.78f,.14f);
                    Strip(1,.78f,.14f,0,.14f);
                    if (i>=4) Strip(0,.86f,.43f,0,.43f);
                }
                Surface(0, Point(0,0,-.32f),Point(0,.78f*side,-.13f),Point(0,side,.43f),Point(0,0,.43f));
                Surface(3,new Vector3(.79f*side,.43f,1.19f),new Vector3(.6f*side,.98f,.79f),
                    new Vector3(0,1.02f,.79f),new Vector3(0,.43f,1.19f));
                Surface(3,new Vector3(.79f*side,.43f,1.19f),new Vector3(.6f*side,.98f,.79f),
                    new Vector3(.79f*side,.53f,.16f),new Vector3(.85f*side,.43f,.16f));
            }
            for (int row=0;row<2;row++)
            {
                float f=-.08f-row*1.15f;
                Surface(0,new Vector3(-.76f,.39f,f),new Vector3(.76f,.39f,f),new Vector3(.76f,.39f,f-.42f),new Vector3(-.76f,.39f,f-.42f));
                Surface(0,new Vector3(-.76f,.39f,f-.42f),new Vector3(.76f,.39f,f-.42f),new Vector3(.69f,.74f,f-.5f),new Vector3(-.69f,.74f,f-.5f));
            }
            var mesh = new Mesh { name="River launch" };
            mesh.SetVertices(vertices); mesh.subMeshCount=groups.Length;
            for (int i=0;i<groups.Length;i++) mesh.SetTriangles(groups[i], i);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
