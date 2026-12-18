using UnityEngine;

namespace WarZone
{
    // One transparent mesh per nearby cast. Reuse its buffers and topology for rewind.
    internal sealed class PowerVolume
    {
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly Vector3[] vertices;
        readonly Color32[] colors;
        readonly Vector2[] circle;
        readonly int sides;
        const int Bands = 9;
        const float Tau = Mathf.PI * 2f;

        internal PowerVolume(Transform parent, Material material, bool rich)
        {
            sides = rich ? 32 : 16;
            vertices = new Vector3[sides*(Bands+1)];
            colors = new Color32[vertices.Length];
            circle = new Vector2[sides];
            int[] triangles = new int[sides*Bands*6];
            int k=0;
            for (int j=0;j<sides;j++)
            {
                float a = Tau*j/sides;
                circle[j] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                for (int i=0;i<Bands;i++)
                {
                    int p=i*sides+j, q=i*sides+(j+1)%sides;
                    triangles[k++]=p; triangles[k++]=p+sides; triangles[k++]=q;
                    triangles[k++]=q; triangles[k++]=p+sides; triangles[k++]=q+sides;
                }
            }
            mesh = new Mesh { name="Power envelope" };
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            mesh.triangles=triangles;
            mesh.bounds=new Bounds(new Vector3(0,20,0),new Vector3(60,70,60));
            var obj = new GameObject("Energy");
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.receiveShadows=false;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.enabled=false;
        }

        internal void Hide() { if (renderer) renderer.enabled=false; }
        internal void Dispose() { if (mesh) Object.Destroy(mesh); }

        internal void Draw(byte skill,float t,float fade)
        {
            Color tint = PowerField.Tints[skill];
            for (int i=0;i<=Bands;i++)
            {
                float u=i/(float)Bands;
                float wave=Mathf.Sin(Mathf.PI*u);
                float radius, y, tilt=0f;
                Vector3 center=Vector3.zero;
                switch (skill)
                {
                    case 2: // funnel
                        radius=.75f+7f*u*u;
                        y=u*22;
                        center.x=u*u*2.4f;
                        break;
                    case 4: // expanding pressure front
                        radius=Mathf.Max(.01f,Mathf.Min(23f,.5f+20*t)-(1-u)*3f);
                        y=.08f+wave*wave*1.4f;
                        break;
                    case 5: // tilted accretion disk
                        radius=2f+5f*u;
                        y=10f+.5f*wave;
                        tilt=.34f;
                        break;
                    case 6: // plasma column, branches use the same pulse
                        radius=(.16f+1.2f*Mathf.Exp(-u*12))*(1f+.28f*Mathf.Sin(t*63));
                        y=48*u;
                        center.x=u*3f*Mathf.Sin(u*7+t*5);
                        break;
                    case 7: // contracting shell
                        float r=9f*(1f-Mathf.SmoothStep(0,1,t/1.25f));
                        radius=r*wave;
                        y=4f+r*Mathf.Cos(u*Mathf.PI);
                        break;
                    default: // cutting plane
                        radius=(12+5*u)*Mathf.SmoothStep(0,1,t/.23f);
                        y=.25f*(u-.5f);
                        break;
                }
                for (int j=0;j<sides;j++)
                {
                    int index=i*sides+j;
                    float ripple=Mathf.Sin(Tau*3f*j/sides+u*11f-t*9f);
                    Vector2 d=circle[j]*(radius*(skill==2 ? 1f+.09f*ripple : 1f));
                    vertices[index]=center+new Vector3(d.x,y+d.y*tilt,d.y);
                    Color c=Color.Lerp(tint,Color.white,.21f+.18f*ripple);
                    c.a=fade*wave*(.24f+.13f*ripple);
                    colors[index]=c;
                }
            }
            mesh.vertices=vertices;
            mesh.colors32=colors;
            renderer.enabled=true;
        }
    }
}
