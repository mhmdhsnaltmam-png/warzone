using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    // The authoritative cast already carries the point and element. No audio packets.
    [DefaultExecutionOrder(800)]
    public sealed class PowerSignals : MonoBehaviour
    {
        static readonly string[] Names={"Flame","Ice","Cyclone","Roots","Shock","Gravity","Thunder","Reverse","Slash"};
        readonly AudioClip[] clips=new AudioClip[9];
        sealed class Signal
        {
            internal AudioSource source;
            internal LineRenderer ribbon;
            internal RectTransform badge,arrow;
            internal PowerGlyph icon;
            internal Vector3 target;
            internal float start;
            internal byte skill;
            internal bool live,detailed;
        }
        // Four players, at most four concurrent sounds apiece.
        readonly Signal[] slots=new Signal[16];
        Camera view;
        RectTransform area;
        Material material;
        int cursor;
        readonly LineRenderer[] seal=new LineRenderer[3];

        internal void Charge(float t)
        {
            if(!view) return;
            for(int i=0;i<seal.Length;i++)
            {
                var line=seal[i];
                if(!line) continue;
                line.enabled=t>=0;
                if(t<0) continue;
                float depth=Mathf.Max(view.nearClipPlane+.15f,.6f);
                float span=depth*Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f);
                float sweep=Mathf.SmoothStep(0,1,(t-.55f)/.45f);
                line.transform.localPosition=new Vector3((.63f-.97f*sweep)*span,-.12f*span,depth);
                line.transform.localRotation=Quaternion.Euler(0,0,t*(i==1?-140:95));
                line.transform.localScale=Vector3.one*span*Mathf.Lerp(.04f,.46f,t);
                line.widthMultiplier=span*(i==0?.014f:.008f);
            }
        }

        void BuildSeal()
        {
            if(!material || !view) return;
            for(int i=0;i<seal.Length;i++)
            {
                var go=new GameObject("CutSeal");
                go.transform.SetParent(view.transform,false);
                var line=seal[i]=go.AddComponent<LineRenderer>();
                line.useWorldSpace=false; line.loop=true; line.enabled=false;
                line.sharedMaterial=material;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                line.startColor=line.endColor=i==1?Color.white:PowerField.Tints[8];
                line.positionCount=i==2?16:64;
                for(int j=0;j<line.positionCount;j++)
                {
                    float a=j*2*Mathf.PI/line.positionCount;
                    float r=i==0?1f:i==1?.88f:j%2==0?.83f:.42f;
                    line.SetPosition(j,new Vector3(r*Mathf.Cos(a),r*Mathf.Sin(a),0));
                }
            }
        }

        internal void Init(Camera camera,RectTransform safe,Sprite disk,Sprite pointer)
        {
            view=camera; area=safe;
            for(int i=0;i<clips.Length;i++) if(PowerField.Allowed((byte)i)) clips[i]=Resources.Load<AudioClip>("Audio/Powers/"+Names[i]);
            var shader=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if(shader) material=new Material(shader);
            BuildSeal();
            for(int i=0;i<slots.Length;i++)
            {
                var s=slots[i]=new Signal();
                var go=new GameObject("Ability cue");
                go.transform.SetParent(transform,false);
                s.source=go.AddComponent<AudioSource>();
                s.source.playOnAwake=false;
                s.source.spatialBlend=0f; // Explicit distance gain and stereo pan, including beyond the far plane.
                s.source.priority=95;
                s.ribbon=go.AddComponent<LineRenderer>();
                s.ribbon.enabled=false;
                s.ribbon.sharedMaterial=material;
                s.ribbon.useWorldSpace=true;
                s.ribbon.positionCount=49;
                s.ribbon.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                s.ribbon.receiveShadows=false;
                s.badge=Rect("Signal",area,52);
                var backing=s.badge.gameObject.AddComponent<Image>();
                backing.sprite=disk; backing.color=new Color(.02f,.03f,.07f,.86f); backing.raycastTarget=false;
                s.icon=Rect("Element",s.badge,64).gameObject.AddComponent<PowerGlyph>();
                s.icon.rectTransform.localScale=Vector3.one*.71f;
                s.icon.raycastTarget=false;
                s.arrow=Rect("Direction",s.badge,21);
                var arrow=s.arrow.gameObject.AddComponent<Image>();
                arrow.sprite=pointer; arrow.raycastTarget=false;
                s.badge.gameObject.SetActive(false);
            }
        }

        static RectTransform Rect(string label,Transform parent,float size)
        {
            var r=new GameObject(label,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=Vector2.one*.5f;
            r.sizeDelta=Vector2.one*size;
            return r;
        }

        internal void Play(byte type,Vector3 point,float age,bool detailed)
        {
            if(!view || !PowerField.Allowed(type) || type>=clips.Length || age>=3.8f) return;
            if(type==7) Clear();
            var s=slots[cursor++];
            if(cursor>=slots.Length) cursor=0;
            Stop(s);
            s.detailed=detailed; s.target=point; s.skill=type; s.start=Time.time-age;
            s.live=true;
            s.icon.index=type; s.icon.color=PowerField.Tints[type];
            s.icon.SetVerticesDirty();
            s.source.clip=clips[type];
            Position(s,age);
            if(s.source.clip && age<s.source.clip.length)
            {
                s.source.time=age;
                s.source.Play();
            }
        }

        static void Stop(Signal s)
        {
            s.source.Stop(); s.live=false;
            s.ribbon.enabled=false;
            s.badge.gameObject.SetActive(false);
        }
        internal void Clear()
        {
            foreach(var s in slots) if(s!=null && s.live) Stop(s);
        }

        void LateUpdate()
        {
            if(!view || !area) return;
            foreach(var s in slots)
            {
                if(s==null || !s.live) continue;
                float t=Time.time-s.start;
                if(t>=3.8f) Stop(s);
                else Position(s,t);
            }
        }

        void Position(Signal s,float age)
        {
            Vector3 eye=view.transform.position;
            Vector3 delta=s.target-eye;
            float distance=delta.magnitude;
            // Preserve a distant floor and the player's master volume/mute.
            s.source.volume=.28f+.58f/(1f+distance/110f);
            s.source.panStereo=.72f*Vector3.Dot(view.transform.right,delta.normalized);
            var vp=view.WorldToViewportPoint(s.target);
            bool edge=vp.z<=0 || vp.x<.055f || vp.x>.945f || vp.y<.09f || vp.y>.91f;
            bool far=!s.detailed || distance>=240f;
            bool indicate=edge || far;
            if(s.badge.gameObject.activeSelf!=indicate) s.badge.gameObject.SetActive(indicate);
            if(indicate)
            {
                Vector2 half=area.rect.size*.5f;
                Vector2 d=new Vector2((vp.x*2-1)*half.x,(vp.y*2-1)*half.y);
                if(vp.z<=0) d=-d;
                Vector2 margin=half-new Vector2(58,62);
                if(edge)
                {
                    if(d.sqrMagnitude<.01f) d=Vector2.down;
                    d/=Mathf.Max(Mathf.Abs(d.x)/Mathf.Max(1,margin.x),Mathf.Abs(d.y)/Mathf.Max(1,margin.y));
                    s.arrow.anchoredPosition=d.normalized*35f;
                    s.arrow.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg-90);
                }
                else d.y=Mathf.Min(margin.y,d.y+65);
                if(s.arrow.gameObject.activeSelf!=edge) s.arrow.gameObject.SetActive(edge);
                s.badge.anchoredPosition=d;
                s.badge.localScale=Vector3.one*Mathf.Min(1,(3.8f-age)*3)*(.96f+.07f*Mathf.Sin(age*9));
            }
            // Project an animated miniature on the same bearing as a distant effect.
            bool show=far && !edge && material!=null;
            if(s.ribbon.enabled!=show) s.ribbon.enabled=show;
            if(!show) return;
            float k=Mathf.Min(1,155f/distance);
            Vector3 origin=eye+delta*k;
            float fade=Mathf.Clamp01((3.8f-age)*2);
            Color c=PowerField.Tints[s.skill]; c.a=fade;
            s.ribbon.startColor=c;
            s.ribbon.endColor=new Color(1,1,1,.7f*fade);
            s.ribbon.startWidth=.54f; s.ribbon.endWidth=.28f;
            PowerDebris.DrawShape(s.ribbon,s.skill,origin,age,Mathf.Max(.38f,k));
        }
        void OnDestroy(){ foreach(var line in seal) if(line) Destroy(line.gameObject);
            if(material) Destroy(material); }
    }
}
