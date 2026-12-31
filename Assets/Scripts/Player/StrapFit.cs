using UnityEngine;

namespace WarZone
{
    // Only change the harness in front of the pack origin. Keep the cargo
    // volume and the shared GLB template intact for other wearers.
    internal sealed class StrapFit : MonoBehaviour
    {
        MeshFilter[] filters;
        Mesh[] originals, copies;
        float span, extent;
        internal void Fit(float target)
        {
            if(Mathf.Abs(target-span)<.001f) return;
            span=target;
            if(filters==null)
            {
                filters=GetComponentsInChildren<MeshFilter>(true);
                originals=new Mesh[filters.Length];
                copies=new Mesh[filters.Length];
                for(int i=0;i<filters.Length;i++)
                {
                    var source=filters[i].sharedMesh;
                    if(!source || !source.isReadable) continue;
                    var local=transform.worldToLocalMatrix*filters[i].transform.localToWorldMatrix;
                    foreach(var v in source.vertices)
                        extent=Mathf.Max(extent,-local.MultiplyPoint3x4(v).z);
                    originals[i]=source;
                }
            }
            if(extent<.01f) return;
            float scale=RackSurface.BagScale;
            for(int i=0;i<filters.Length;i++)
            {
                if(!originals[i]) continue;
                var local=transform.worldToLocalMatrix*filters[i].transform.localToWorldMatrix;
                var inverse=local.inverse;
                var vertices=originals[i].vertices;
                for(int j=0;j<vertices.Length;j++)
                {
                    var p=local.MultiplyPoint3x4(vertices[j]);
                    if(p.z>=0) continue;
                    // The thin shoulder loops are shallower than the chest buckle.
                    // Fit the loops first and keep the buckle slightly proud of them.
                    float t=-p.z/extent;
                    p.y+=Mathf.Clamp01((p.y*scale-.075f)/.09f)*Mathf.Clamp01(t*3f)*.044f/scale;
                    p.z=-(Mathf.Min(1f,t/.72f)*target+Mathf.Max(0,t-.72f)*.105f)/scale;
                    vertices[j]=inverse.MultiplyPoint3x4(p);
                }
                if(!copies[i]) filters[i].sharedMesh=copies[i]=Instantiate(originals[i]);
                copies[i].vertices=vertices;
                copies[i].RecalculateBounds();
                copies[i].RecalculateNormals();
                copies[i].RecalculateTangents();
            }
        }
        void OnDestroy()
        {
            if(copies!=null) foreach(var copy in copies) if(copy)
            {
                if(Application.isPlaying) Destroy(copy);
                else DestroyImmediate(copy);
            }
        }
    }
}
