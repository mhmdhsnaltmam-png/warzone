using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    // Vector icons in a common 64-unit design space.
    public sealed class PowerGlyph : MaskableGraphic
    {
        internal byte index;
        static Vector2 Polar(float a,float r) => new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;
        void Line(VertexHelper h,Vector2 a,Vector2 b,float width=3)
        {
            Vector2 n=Vector2.Perpendicular((b-a).normalized)*(.5f*width);
            int k=h.currentVertCount;
            h.AddVert(a+n,color,Vector2.zero); h.AddVert(b+n,color,Vector2.zero);
            h.AddVert(b-n,color,Vector2.zero); h.AddVert(a-n,color,Vector2.zero);
            h.AddTriangle(k,k+1,k+2); h.AddTriangle(k,k+2,k+3);
        }
        void Path(VertexHelper h,params float[] pts)
        {
            for(int i=2;i<pts.Length;i+=2) Line(h,new Vector2(pts[i-2],pts[i-1]),new Vector2(pts[i],pts[i+1]));
        }
        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            for(int j=0;j<40;j++) Line(h,Polar(j*Mathf.PI/20,31),Polar((j+1)*Mathf.PI/20,31),1.6f);
            switch(index)
            {
                case 0: Path(h,-3,23,12,8,16,0,14,-12,4,-20,-9,-18,-17,-8,-17,4,-10,-1,-3,12,-3,23);
                        Path(h,-7,-15,0,2,7,-15); break;
                case 1: for(int i=0;i<6;i++){float a=i*Mathf.PI/3;
                    Line(h,Vector2.zero,Polar(a,23));for(int d=-1;d<=1;d+=2)Line(h,Polar(a,12),Polar(a+d*.38f,19));} break;
                case 2: for(int i=0;i<5;i++) Line(h,new Vector2(-21+i*5,17-i*8),new Vector2(21-i*4,20-i*8)); break;
                case 3: Path(h,0,-8,0,8,12,20,17,20,14,9,0,4,-15,8,-20,17,-9,16,0,6);
                        for(int i=-1;i<=1;i++) Line(h,new Vector2(0,-5),new Vector2(i*17,-19)); break;
                case 4: for(int i=0;i<16;i++){float a=i*Mathf.PI/8;Line(h,Polar(a,i%2==0?23:9),Polar(a+Mathf.PI/8,i%2==0?9:23));}break;
                case 5: for(int i=0;i<72;i++) Line(h,Polar(i*.18f,3+i*.28f),Polar((i+1)*.18f,3+(i+1)*.28f));break;
                case 6: Path(h,10,23,-16,-3,0,-3,-8,-23,17,5,2,5,10,23);break;
                case 7: for(int i=0;i<30;i++)Line(h,Polar(-2.7f+i*.17f,20),Polar(-2.7f+(i+1)*.17f,20));
                        Path(h,-17,24,-15,13,-4,14);Path(h,0,12,0,0,10,-6);break;
                default: Path(h,-18,-18,8,17,23,22,16,7,-18,-18); Path(h,-19,-3,-3,-19);break;
            }
        }
    }
}
