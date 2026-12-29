using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject powerToggle, powerLogin, powerRow;
        InputField powerPass;
        Text powerStatus;
        RSA unlocked;
        int attempt, failures;
        float waitUntil, nextCast;
        bool verifying;
        static readonly byte[] Powers={2,4,5,6,7,8};
        float castStarted=-1;
        internal byte CastingSkill { get; private set; }
        internal static float CastDuration(byte skill) => skill==8 ? .85f : skill==6 ? .33f : .52f;
        internal float CastProgress => castStarted<0 ? -1 : (Time.time-castStarted)/CastDuration(CastingSkill);
        static readonly string[] Titles={"إعصار","صدمة","جاذبية","برق","إرجاع","قطع"};

        internal PowerSignals Signals {get; private set;}
        void BuildPowers()
        {
            Signals=gameObject.AddComponent<PowerSignals>();
            Signals.Init(rig.cam,safe,mapDisk,mapArrow);
            var top=new Vector2(.5f,1);
            powerToggle=PBtnAt(safe,"القدرات",top,new Vector2(0,-124),new Vector2(162,60),TogglePowers,out _).gameObject;
            powerLogin=Stretch("PowerGate",cv).gameObject;
            Img((RectTransform)powerLogin.transform,new Color(.01f,.02f,.05f,.78f),null,true);
            var panel=Rt("Access",powerLogin.transform,MapCenter,MapCenter,new Vector2(0,75),new Vector2(640,330));
            Img(panel,new Color(.045f,.085f,.135f,.99f),icePanel);
            powerStatus=Txt(Rt("Title",panel,MapCenter,MapCenter,new Vector2(0,100),new Vector2(580,65)),"أدخل كلمة مرور القدرات",30,Color.white);
            var box=Rt("Pass",panel,MapCenter,MapCenter,new Vector2(0,10),new Vector2(520,75));
            var bg=Img(box,new Color(.01f,.025f,.05f,1),null,true);
            var label=Txt(Stretch("Hidden",box),"",32,Color.white);
            powerPass=box.gameObject.AddComponent<InputField>();
            powerPass.targetGraphic=bg; powerPass.textComponent=label;
            powerPass.contentType=InputField.ContentType.Password;
            powerPass.characterLimit=64;
            powerPass.lineType=InputField.LineType.SingleLine;
            PBtnAt(panel,"فتح",MapCenter,new Vector2(137,-92),new Vector2(230,69),UnlockPowers,out _);
            PBtnAt(panel,"إلغاء",MapCenter,new Vector2(-137,-92),new Vector2(230,69),LockPowers,out _);
            powerRow=Rt("PowerStrip",safe,top,top,new Vector2(0,-226),new Vector2(696,124)).gameObject;
            Img((RectTransform)powerRow.transform,new Color(.01f,.025f,.05f,.94f),icePanel,true);
            for(byte i=0;i<Titles.Length;i++)
            {
                byte index=Powers[i];
                var button=Rt("Power"+index,powerRow.transform,MapCenter,MapCenter,new Vector2((i-2.5f)*112,0),new Vector2(104,114));
                var face=Img(button,new Color(.05f,.11f,.17f,1),icePanel,true);
                var b=button.gameObject.AddComponent<Button>(); b.targetGraphic=face;
                b.onClick.AddListener(()=>UsePower(index));
                var glyph=Rt("Icon",button,MapCenter,MapCenter,new Vector2(0,16),Vector2.one*70).gameObject.AddComponent<PowerGlyph>();
                glyph.index=index; glyph.color=PowerField.Tints[index]; glyph.raycastTarget=false;
                Txt(Rt("Name",button,MapCenter,MapCenter,new Vector2(0,-37),new Vector2(104,34)),Titles[i],23,Color.white);
            }
            LockPowers();
        }

        bool CanCast() => pc && pc.isActiveAndEnabled && !pc.Dropping && hp && !hp.IsDead &&
            !flight && Time.timeScale>0 && !IslandMapOpen && !(bag && bag.activeSelf) &&
            !(pausePanel && pausePanel.activeSelf);

        void CheckPowers()
        {
            bool show=CanCast();
            if(castStarted>=0)
            {
                if(!show || unlocked==null || !rig || !rig.cam) CancelGesture();
                else if(CastProgress>=1)
                {
                    CancelGesture();
                    ReleasePower(CastingSkill);
                }
                else if(CastingSkill==8) Signals.Charge(CastProgress);
            }
            if (powerToggle.activeSelf!=show) powerToggle.SetActive(show);
            if (!show && (powerLogin.activeSelf || powerRow.activeSelf)) LockPowers();
        }

        void TogglePowers()
        {
            if (powerRow.activeSelf || powerLogin.activeSelf) { LockPowers(); return; }
            if (!CanCast()) return;
            ws.PressFire(false);
            powerLogin.SetActive(true);
            powerLogin.transform.SetAsLastSibling();
            SetT(powerStatus,"أدخل كلمة مرور القدرات");
            powerPass.ActivateInputField();
        }

        internal void LockPowers()
        {
            CancelGesture();
            attempt++;
            unlocked?.Dispose(); unlocked=null;
            if(powerPass) powerPass.text="";
            if(powerLogin) powerLogin.SetActive(false);
            if(powerRow) powerRow.SetActive(false);
        }

        async void UnlockPowers()
        {
            if (verifying || !powerLogin.activeSelf || !CanCast()) return;
            if (Time.unscaledTime<waitUntil) { SetT(powerStatus,"انتظر قليلاً قبل المحاولة"); return; }
            string value=powerPass.text; powerPass.text="";
            if(string.IsNullOrEmpty(value)) return;
            int token=++attempt;
            verifying=true; SetT(powerStatus,"جار التحقق");
            RSA key=null;
            try { key=await Task.Run(()=>Net.PowerKey.Unlock(value)); }
            catch(System.Exception) { if(this && token==attempt) SetT(powerStatus,"تعذر التحقق على الجهاز"); return; }
            finally { value=null; verifying=false; }
            if (!this || attempt!=token || !CanCast()) { key?.Dispose(); return; }
            if (key==null)
            {
                if(++failures>=4) { waitUntil=Time.unscaledTime+30f; failures=0; }
                SetT(powerStatus,Time.unscaledTime<waitUntil ? "أعد المحاولة بعد ثلاثين ثانية" : "كلمة المرور غير صحيحة");
                return;
            }
            failures=0; unlocked=key;
            powerLogin.SetActive(false); powerRow.SetActive(true);
        }

        void UsePower(byte skill)
        {
            if (unlocked==null || !powerRow.activeSelf || !CanCast() || !rig || !rig.cam || Time.unscaledTime<nextCast) return;
            if(!PowerField.Allowed(skill) || castStarted>=0) return;
            if (rig.OffsetView) rig.CombatView();
            CastingSkill=skill;
            castStarted=Time.time;
            ws.SetAim(false);
            ws.PressFire(false);
        }

        void CancelGesture()
        {
            castStarted=-1;
            if(Signals) Signals.Charge(-1);
        }

        void ReleasePower(byte skill)
        {
            Ray ray=rig.OffsetView ? rig.CombatView() : rig.cam.ViewportPointToRay(new Vector3(.5f,.5f,0));
            Vector3 p=Physics.Raycast(ray,out var hit,150,~(1<<2),QueryTriggerInteraction.Ignore) ?
                hit.point : ray.GetPoint(40);
            if(skill==7) p=pc.transform.position;
            nextCast=Time.unscaledTime+1.4f;
            Net.NetLobby.CastPower(skill,p,unlocked);
        }
    }
}
