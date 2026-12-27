using UnityEngine;

namespace WarZone
{
    // One scene-owned pool, no physics shapes or separate materials per mark.
    internal sealed class FootprintPool : MonoBehaviour
    {
        const int Limit=32;
        readonly Transform[] marks=new Transform[Limit];
        readonly float[] expiry=new float[Limit];
        static FootprintPool pool;
        static readonly int Tint=Shader.PropertyToID("_Color");
        readonly Renderer[] surfaces=new Renderer[Limit];
        MaterialPropertyBlock fade;
        Material ink;
        Mesh sole;
        int next;

        internal static void Print(Vector3 point,Vector3 normal,Vector3 motion)
        {
            if (Fx.DistanceSquared(point)>18f*18f) return;
            if (!pool) return;
            if (!pool.ink) return;
            int i=pool.next;
            pool.next=(i+1)%Limit;
            var mark=pool.marks[i];
            mark.SetPositionAndRotation(point+normal*.009f,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(motion,normal),normal));
            pool.expiry[i]=Time.time+3.2f;
            pool.surfaces[i].SetPropertyBlock(null);
            mark.gameObject.SetActive(true);
        }

        internal static void Prepare(Transform owner)
        {
            if (pool || AdaptiveGraphics.HardwareCeiling<2) return;
            var root=new GameObject("Trail marks");
            root.transform.SetParent(owner,false);
            pool=root.AddComponent<FootprintPool>();
        }

        void Awake()
        {
            var shader=Shader.Find("Sprites/Default");
            if (!shader) return;
            fade=new MaterialPropertyBlock();
            ink=new Material(shader) { color=new Color(.11f,.073f,.039f,.34f) };
            sole=new Mesh { name="Boot tread" };
            var verts=new Vector3[20];
            var indices=new int[30];
            for (int i=0;i<5;i++)
            {
                float z=i<2 ? -.13f+.038f*i : -.017f+.043f*(i-2);
                float w=i<2 ? .045f : i==4 ? .047f : .057f;
                int k=i*4, t=i*6;
                verts[k]=new Vector3(-w,0,z); verts[k+1]=new Vector3(-w,0,z+.03f);
                verts[k+2]=new Vector3(w,0,z+.03f); verts[k+3]=new Vector3(w,0,z);
                indices[t]=k; indices[t+1]=k+1; indices[t+2]=k+2;
                indices[t+3]=k; indices[t+4]=k+2; indices[t+5]=k+3;
            }
            sole.vertices=verts;
            sole.triangles=indices;
            sole.UploadMeshData(true);
            for (int i=0;i<Limit;i++)
            {
                var go=new GameObject("Tread");
                go.SetActive(false);
                marks[i]=go.transform;
                marks[i].SetParent(transform,false);
                go.AddComponent<MeshFilter>().sharedMesh=sole;
                var r=go.AddComponent<MeshRenderer>();
                surfaces[i]=r;
                r.sharedMaterial=ink;
                r.receiveShadows=false;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void Update()
        {
            for (int i=0;i<Limit;i++)
            {
                if (expiry[i]<=0) continue;
                float left=expiry[i]-Time.time;
                if (left<=0)
                {
                    marks[i].gameObject.SetActive(false);
                    expiry[i]=0;
                }
                else if (left<.65f)
                {
                    var color=ink.color;
                    color.a*=Mathf.SmoothStep(0,1,left/.65f);
                    fade.SetColor(Tint,color);
                    surfaces[i].SetPropertyBlock(fade);
                }
            }
        }

        void OnDestroy()
        {
            if (pool==this) pool=null;
            if (ink) Destroy(ink);
            if (sole) Destroy(sole);
        }
    }
}
