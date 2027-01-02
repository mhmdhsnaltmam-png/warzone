using UnityEngine;

namespace WarZone
{
    // One quiet looping game ambience. No audio source per wave or shoreline prop.
    internal sealed class OceanAmbience : MonoBehaviour
    {
        AudioSource source;
        Camera lens;
        float nextProbe,targetGain;
        static readonly float[] ProbeRadii={25f,55f,95f,125f};

        void Awake()
        {
            var clip=Resources.Load<AudioClip>("Audio/sea_ambience");
            if(!clip) { enabled=false; return; }
            source=gameObject.AddComponent<AudioSource>();
            source.clip=clip;
            source.playOnAwake=false;
            source.loop=true;
            source.spatialBlend=0f;
            source.priority=192;
            source.volume=0f;
            source.dopplerLevel=0f;
        }

        static bool OverSea(float x,float z) =>
            IslandTerrainStreamer.SampleHeight(x,z)<=River.Ocean+.18f;

        // A handful of infrequent probes use the same shoreline as the level.
        // The ambient sound eases in instead of jumping with a camera transition.
        static float ShoreGain(Vector3 p)
        {
            float distance=OverSea(p.x,p.z)?0f:float.PositiveInfinity;
            if(distance>0f)
            {
                foreach(float radius in ProbeRadii)
                {
                    bool found=false;
                    for(int i=0;i<8;i++)
                    {
                        float angle=i*Mathf.PI*.25f;
                        if(OverSea(p.x+Mathf.Cos(angle)*radius,p.z+Mathf.Sin(angle)*radius))
                        { found=true; break; }
                    }
                    if(found){ distance=radius; break; }
                }
            }
            if(float.IsInfinity(distance)) return 0f;
            float coast=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(12f,135f,distance));
            float altitude=Mathf.Max(0f,p.y-River.Ocean);
            float height=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(12f,110f,altitude));
            return .34f*coast*height;
        }

        void LateUpdate()
        {
            if(!source) return;
            if(!lens) lens=Camera.main;
            if(Time.unscaledTime>=nextProbe)
            {
                nextProbe=Time.unscaledTime+.45f;
                targetGain=lens ? ShoreGain(lens.transform.position) : 0f;
            }
            if(targetGain>.002f && !source.isPlaying) source.Play();
            float blend=1f-Mathf.Exp(-2.4f*Mathf.Min(Time.unscaledDeltaTime,.10f));
            source.volume=Mathf.Lerp(source.volume,targetGain,blend);
            if(targetGain<=.002f && source.volume<=.002f && source.isPlaying)
            {
                source.volume=0f;
                source.Stop();
            }
        }

        void OnDisable() { if(source) { source.Stop(); source.volume=0f; } }
    }
}
