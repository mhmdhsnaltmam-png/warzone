using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    // A decorative, non-interactive screen skin for the fictional game.
    // The rotating sector is a looped animation: it receives no world data,
    // coordinates, bearings, object positions or controller state.
    public sealed class StationDisplayArtwork : MaskableGraphic
    {
        bool sweep;
        static Material referenceMaterial;
        const float RotationDegreesPerSecond=65f;
        static readonly Color Ink=new Color(.03f,.045f,.055f,.88f);
        static readonly Color Rim=new Color(.92f,.95f,.98f,.90f);
        static readonly Color Soft=new Color(.76f,.83f,.87f,.66f);
        static readonly Color Orange=new Color(1f,.55f,.06f,.72f);

        internal static RectTransform Create(Transform parent,Font font)
        {
            var root=new GameObject("StationDecorativeDisplay",typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent,false);
            root.anchorMin=Vector2.zero;root.anchorMax=Vector2.one;
            root.offsetMin=root.offsetMax=Vector2.zero;
            var fit=root.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio=16f/9f;

            var sector=Layer(root,"DecorativeSweep",new Vector2(.32f,.18f),new Vector2(.68f,.82f));
            sector.sweep=true;
            sector.rectTransform.localRotation=Quaternion.Euler(0,0,-40f);
            sector.SetVerticesDirty();
            // Use the customer's exact transparent source as the top artwork.
            var reference=Resources.Load<Texture2D>("StationArt/ReferenceDisplay");
            if(reference)
            {
                var picture=new GameObject("OriginalDecorativeArtwork",typeof(RectTransform)).GetComponent<RectTransform>();
                picture.SetParent(root,false);
                picture.anchorMin=Vector2.zero;picture.anchorMax=Vector2.one;
                picture.offsetMin=picture.offsetMax=Vector2.zero;
                var image=picture.gameObject.AddComponent<RawImage>();
                image.texture=reference;image.color=Color.white;image.raycastTarget=false;
                if(!referenceMaterial)
                {
                    var shader=Resources.Load<Shader>("StationArt/ReferenceDisplayVisual");
                    if(shader && shader.isSupported)referenceMaterial=new Material(shader);
                }
                if(referenceMaterial)image.material=referenceMaterial;
                else sector.gameObject.SetActive(false);
                return root;
            }
            Layer(root,"DecorativeFrame",Vector2.zero,Vector2.one);
            if(font)
            {
                Label(root,font,"WZ DISPLAY",new Vector2(.22f,.92f),new Vector2(.34f,.97f));
                Label(root,font,"SCAN DISPLAY",new Vector2(.42f,.035f),new Vector2(.58f,.085f));
                Label(root,font,"VISUAL MODE",new Vector2(.70f,.92f),new Vector2(.82f,.97f));
            }
            return root;
        }

        static void Label(Transform parent,Font font,string text,Vector2 a,Vector2 b)
        {
            var t=new GameObject("DisplayLabel",typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.anchorMin=a;t.anchorMax=b;t.offsetMin=t.offsetMax=Vector2.zero;
            var label=t.gameObject.AddComponent<Text>();
            label.font=font;label.text=text;label.alignment=TextAnchor.MiddleCenter;
            label.color=Rim;label.raycastTarget=false;
            label.resizeTextForBestFit=true;label.resizeTextMinSize=10;label.resizeTextMaxSize=26;
            label.gameObject.AddComponent<Outline>().effectColor=Ink;
        }

        static StationDisplayArtwork Layer(Transform parent,string name,Vector2 a,Vector2 b)
        {
            var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.anchorMin=a;t.anchorMax=b;t.offsetMin=t.offsetMax=Vector2.zero;
            var art=t.gameObject.AddComponent<StationDisplayArtwork>();
            art.raycastTarget=false;
            return art;
        }

        void Update()
        {
            // Static mesh geometry, rotating only the sector transform.
            if(sweep) rectTransform.Rotate(0f,0f,-RotationDegreesPerSecond*Time.unscaledDeltaTime);
        }

        static Vector2 P(float a,float r)=>new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;

        static void Segment(VertexHelper h,Vector2 a,Vector2 b,float width,Color col)
        {
            Vector2 d=b-a;
            if(d.sqrMagnitude<.000001f)return;
            Vector2 n=Vector2.Perpendicular(d.normalized)*(.5f*width);
            int k=h.currentVertCount;
            h.AddVert(a+n,col,Vector2.zero);h.AddVert(b+n,col,Vector2.zero);
            h.AddVert(b-n,col,Vector2.zero);h.AddVert(a-n,col,Vector2.zero);
            h.AddTriangle(k,k+1,k+2);h.AddTriangle(k,k+2,k+3);
        }
        static void Stroke(VertexHelper h,Vector2 a,Vector2 b,float w,bool accent=false)
        {
            Segment(h,a,b,w+2.6f,Ink);
            Segment(h,a,b,w,accent?Orange:Rim);
        }
        static void Ring(VertexHelper h,float r,float w)
        {
            const int count=96;
            for(int j=0;j<count;j++)
                Stroke(h,P(j*Mathf.PI*2/count,r),P((j+1)*Mathf.PI*2/count,r),w);
        }
        static void Arc(VertexHelper h,float r,float start,float end,float w)
        {
            const int count=28;
            for(int j=0;j<count;j++)
                Stroke(h,P(Mathf.Lerp(start,end,j/(float)count),r),
                    P(Mathf.Lerp(start,end,(j+1)/(float)count),r),w);
        }
        static void Rect(VertexHelper h,Vector2 a,Vector2 b,Color col)
        {
            int k=h.currentVertCount;
            h.AddVert(a,col,Vector2.zero);h.AddVert(new Vector2(b.x,a.y),col,Vector2.zero);
            h.AddVert(b,col,Vector2.zero);h.AddVert(new Vector2(a.x,b.y),col,Vector2.zero);
            h.AddTriangle(k,k+1,k+2);h.AddTriangle(k,k+2,k+3);
        }

        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            var rect=rectTransform.rect;
            float w=rect.width, height=rect.height;
            if(w<1||height<1)return;
            if(sweep)
            {
                float r=Mathf.Min(w,height)*.49f;
                const int parts=48;
                for(int i=0;i<parts;i++)
                {
                    float f0=i/(float)parts, f1=(i+1)/(float)parts;
                    float a0=Mathf.Lerp(-Mathf.PI*.33f,0f,f0),a1=Mathf.Lerp(-Mathf.PI*.33f,0f,f1);
                    int k=h.currentVertCount;
                    Color c0=new Color(1,.44f,.025f,.045f+.68f*f0*f0);
                    Color c1=new Color(1,.64f,.08f,.045f+.68f*f1*f1);
                    h.AddVert(Vector2.zero,new Color(1,.55f,.06f,.16f),Vector2.zero);
                    h.AddVert(P(a0,r),c0,Vector2.zero);h.AddVert(P(a1,r),c1,Vector2.zero);
                    h.AddTriangle(k,k+1,k+2);
                }
                Segment(h,Vector2.zero,new Vector2(r,0),2.2f,Orange);
                return;
            }

            float r0=height*.32f, u=height/756f;
            // Four concentric outlines and mechanical ruler ticks.
            for(int i=1;i<=4;i++)Ring(h,r0*i/4f,(i==4?2.7f:1.65f)*u);
            for(int i=0;i<96;i++)
            {
                float a=i*Mathf.PI*2/96f;
                float length=(i%8==0?20f:i%4==0?13f:7f)*u;
                Stroke(h,P(a,r0-4*u),P(a,r0-4*u-length),1.25f*u);
            }
            for(int i=0;i<4;i++)
            {
                float a=i*Mathf.PI*.5f;
                Stroke(h,P(a,r0*.94f),P(a,26*u),1.8f*u);
                for(int j=1;j<=3;j++)
                {
                    Vector2 c=P(a,r0*j/4f);
                    Vector2 n=P(a+Mathf.PI*.5f,7*u);
                    Stroke(h,c-n,c+n,1.8f*u);
                }
            }
            // Outer brackets remain fixed; the centre pattern is purely decorative.
            Arc(h,r0+36*u,-.63f,.63f,2.4f*u);
            Arc(h,r0+36*u,Mathf.PI-.63f,Mathf.PI+.63f,2.4f*u);
            float x=w*.5f-27*u,y=height*.5f-27*u;
            for(int sx=-1;sx<=1;sx+=2)
                for(int sy=-1;sy<=1;sy+=2)
                {
                    Vector2 a=new Vector2(sx*x,sy*(y-32*u));
                    Vector2 b=new Vector2(sx*(x-32*u),sy*y);
                    Vector2 c=new Vector2(sx*(x-235*u),sy*y);
                    Stroke(h,a,b,4*u);Stroke(h,b,c,4*u);
                    Stroke(h,a,new Vector2(sx*x,sy*(y-120*u)),4*u);
                    Stroke(h,b+new Vector2(-sx*3*u,-sy*8*u),c+new Vector2(0,-sy*8*u),1.1f*u);
                    for(int i=0;i<15;i++)
                    {
                        float px=sx*(x-39*u-i*11*u);
                        Stroke(h,new Vector2(px,sy*(y-9*u)),new Vector2(px,sy*(y-(i%3==0?21:15)*u)),1.25f*u);
                    }
                    for(int i=0;i<20;i++)
                    {
                        float py=sy*(y-128*u-i*10*u);
                        Stroke(h,new Vector2(sx*(x-7*u),py),new Vector2(sx*(x-(i%4==0?19:13)*u),py),1.2f*u);
                    }
                }
            // Decorative bars on the left and right, never resource/target meters.
            for(int i=0;i<11;i++)
            {
                float yy=(-110+i*20)*u;
                float left=-w*.42f,right=w*.42f;
                Rect(h,new Vector2(left,yy),new Vector2(left+20*u,yy+6*u),Soft);
                Rect(h,new Vector2(right-10*u,yy),new Vector2(right+7*u,yy+12*u),
                    new Color(1f,.54f,.055f,i%3==0?.7f:.32f));
            }
        }
    }
}
