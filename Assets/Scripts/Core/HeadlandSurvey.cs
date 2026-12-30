using UnityEngine;

namespace WarZone
{
    // Grid is row-major, south to north. Every client reads the same quantized survey.
    internal static class HeadlandSurvey
    {
        const int Side=641;
        static short[] heights;
        static byte[] cover, paving;
        internal static bool Paved(float x,float z)
        {
            if (paving==null) paving=Resources.Load<TextAsset>("Headlands/Paving").bytes;
            int i=Mathf.Clamp(Mathf.RoundToInt((x+2000f)*.16f),0,640);
            int j=Mathf.Clamp(Mathf.RoundToInt((z+2000f)*.16f),0,640);
            int p=Side*j+i;
            return (paving[p>>3] & (1<<(p&7))) != 0;
        }
        internal static void Load()
        {
            var relief=Resources.Load<TextAsset>("Headlands/Relief");
            var planting=Resources.Load<TextAsset>("Headlands/Cover");
            var map=Resources.Load<Texture2D>("Headlands/Survey");
            if (!relief || !planting || !map) throw new System.IO.InvalidDataException("Headlands assets missing");
            byte[] data=relief.bytes;
            cover=planting.bytes;
            if (!System.BitConverter.IsLittleEndian || data.Length!=Side*Side*2 || cover.Length!=Side*Side)
                throw new System.IO.InvalidDataException("Headlands survey format mismatch");
            heights=new short[Side*Side];
            System.Buffer.BlockCopy(data,0,heights,0,data.Length);
            Shader.SetGlobalTexture("_WZSurvey",map);
            Resources.UnloadAsset(relief);
            Resources.UnloadAsset(planting);
        }

        internal static byte Cover(float x,float z)
        {
            if (cover==null) Load();
            int i=Mathf.RoundToInt((x+2000f)*.16f), j=Mathf.RoundToInt((z+2000f)*.16f);
            return (uint)i<Side && (uint)j<Side ? cover[j*Side+i] : (byte)0;
        }

        // Identical diagonal to IslandGrid. Never bilinearly average across a cliff or pad.
        internal static float Height(float x,float z)
        {
            if (heights==null) Load();
            float u=Mathf.Clamp((x+2000f)/6.25f,0f,640f), v=Mathf.Clamp((z+2000f)/6.25f,0f,640f);
            int i=Mathf.Min(639,(int)u), j=Mathf.Min(639,(int)v), p=j*Side+i;
            u-=i; v-=j;
            float a=heights[p], b=heights[p+1], c=heights[p+Side], d=heights[p+Side+1];
            return .01f*(u+v<=1f ? a+(b-a)*u+(c-a)*v : d+(c-d)*(1f-u)+(b-d)*(1f-v));
        }
    }
}
