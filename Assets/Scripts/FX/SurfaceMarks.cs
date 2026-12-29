using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // One dynamic mesh for footprints' contact shadows and transient expanding rings.
    [DefaultExecutionOrder(750)]
    internal sealed class SurfaceMarks : MonoBehaviour
    {
        const int Feet = 24, Rings = 14, Limit = Feet + Rings;
        struct Pulse { internal Vector3 origin; internal float birth, scale; internal bool flare; }
        readonly Pulse[] pulses = new Pulse[Rings];
        readonly Vector3[] points = new Vector3[Limit*4];
        readonly Color32[] colors = new Color32[Limit*4];
        readonly Vector3[] uv = new Vector3[Limit*4];
        static SurfaceMarks owner;
        int count, next;
        Material paint;
        Mesh batch;

        void Awake()
        {
            if (owner || AdaptiveGraphics.HardwareCeiling < 2) { enabled = false; return; }
            var shader = Resources.Load<Shader>("Shaders/SurfaceMarks");
            if (!shader || !shader.isSupported) { enabled = false; return; }
            owner = this;
            paint = new Material(shader);
            batch = new Mesh { name = "Contact shadows and ripples" };
            batch.MarkDynamic();
            var indices = new int[Limit*6];
            for (int i=0; i<Limit; i++)
            {
                int k=i*4, j=i*6;
                indices[j]=k; indices[j+1]=k+1; indices[j+2]=k+2;
                indices[j+3]=k; indices[j+4]=k+2; indices[j+5]=k+3;
            }
            batch.vertices = points;
            batch.triangles = indices;
        }

        internal static void Contact(Vector3 point, Vector3 normal, Vector3 heading, float strength)
        {
            if (!owner || owner.count >= Feet || strength < .04f || AdaptiveGraphics.ActiveQuality < 2) return;
            Vector3 toe = Vector3.ProjectOnPlane(heading,normal).normalized;
            Vector3 across = Vector3.Cross(normal,toe);
            owner.Quad(point+normal*.012f+toe*.045f,across*.168f,toe*.265f,
                new Color(.033f,.041f,.07f,.34f*strength),0f);
        }

        internal static void Wave(Vector3 at, float scale, bool flare)
        {
            if (!owner || AdaptiveGraphics.ActiveQuality < 2 || Fx.DistanceSquared(at) > 32f*32f) return;
            if (!flare) at.y = River.SurfaceAt(at)+.024f;
            owner.pulses[owner.next] = new Pulse { origin=at, birth=Time.time, scale=Mathf.Clamp(scale,.25f,1.8f), flare=flare };
            owner.next=(owner.next+1)%Rings;
        }

        void Quad(Vector3 p, Vector3 x, Vector3 z, Color32 tint, float kind)
        {
            int k = count++*4;
            points[k] = p-x-z; points[k+1] = p-x+z;
            points[k+2] = p+x+z; points[k+3] = p+x-z;
            colors[k] = colors[k+1] = colors[k+2] = colors[k+3] = tint;
            uv[k] = new Vector3(-1,-1,kind); uv[k+1] = new Vector3(-1,1,kind);
            uv[k+2] = new Vector3(1,1,kind); uv[k+3] = new Vector3(1,-1,kind);
        }

        void LateUpdate()
        {
            if (AdaptiveGraphics.ActiveQuality < 2) { count=0; return; }
            for (int i = 0; i<Rings; i++)
            {
                var wave = pulses[i];
                if (wave.scale<=0f) continue;
                float age = (Time.time-wave.birth)/(wave.flare ? .56f : .91f);
                if (age >= 1f) { pulses[i]=default; continue; }
                float end = (1f-age)*(1f-age);
                float radius = wave.scale*(.16f+1f-end);
                var tint = wave.flare ? new Color(1f,.78f,.34f,.82f*end) : new Color(.68f,.90f,1f,.46f*end);
                Quad(wave.origin,Vector3.right*radius,Vector3.forward*radius,tint,wave.flare ? 2f : 1f);
            }
            if (count==0) return;
            // Degenerate unused quads at a live vertex, keeping the bounds local and buffers fixed.
            for (int i=count*4; i<points.Length; i++) points[i]=points[0];
            batch.vertices=points;
            batch.colors32=colors;
            batch.SetUVs(0,uv);
            batch.RecalculateBounds();
            Graphics.DrawMesh(batch, Matrix4x4.identity, paint, 0, null, 0, null,
                ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
            count=0;
        }

        void OnDestroy()
        {
            if (owner==this) owner=null;
            if (paint) Destroy(paint);
            if (batch) Destroy(batch);
        }
    }
}
