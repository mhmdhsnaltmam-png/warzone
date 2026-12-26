using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        readonly Sprite[] collectionIcons = new Sprite[Arsenal.Count];
        readonly Text[] collectionLabels = new Text[Arsenal.Count];
        Texture2D collectionAtlas;
        RectTransform collectionPanel, pinPanel;
        InputField pinInput;
        Text collectionTitle, pinTitle;
        int selectedDrop, pinGeneration, pinFailures;
        float retryPin;
        bool checkingPin;

        Sprite CollectionIcon(int n)
        {
            if (!collectionAtlas) collectionAtlas = Resources.Load<Texture2D>("Arsenal/Icons");
            if (!collectionAtlas) return null;
            if (!collectionIcons[n])
            {
                float w=collectionAtlas.width/8f, h=collectionAtlas.height/4f;
                collectionIcons[n]=Sprite.Create(collectionAtlas,new Rect(n%8*w,(3-n/8)*h,w,h),
                    MapCenter,100f,0,SpriteMeshType.FullRect);
            }
            return collectionIcons[n];
        }

        bool CanPickWeapon() => !flight && hp && !hp.IsDead && ws && ws.isActiveAndEnabled &&
            pc && !pc.Dropping && !pc.OnTransport && Time.timeScale>0;

        void BuildCollectionButton()
        {
            var rt=Rt("Weapons",safe,TopRightAnchor,TopRightAnchor,TRp(1310,133),Vector2.one*(68f*K));
            var bg=Img(rt,new Color(.06f,.17f,.28f,.95f),circle,true);
            Img(Rt("Rifle",rt,MapCenter,MapCenter,Vector2.zero,Vector2.one*(52f*K)),Color.white,Ref("w_rifle")).preserveAspect=true;
            var button=rt.gameObject.AddComponent<Button>();
            button.targetGraphic=bg;
            button.onClick.AddListener(OpenCollection);
            flightHide.Add(rt.gameObject);
        }

        void OpenCollection()
        {
            if (!CanPickWeapon()) return;
            if (collectionPanel && collectionPanel.gameObject.activeSelf) { CloseCollection(); return; }
            if (dancePanel) dancePanel.gameObject.SetActive(false);
            if (!collectionPanel) BuildCollection();
            collectionPanel.SetAsLastSibling();
            collectionPanel.gameObject.SetActive(true);
            pinPanel.gameObject.SetActive(false);
            SetT(collectionTitle,"اختر سلاحك");
            for (int n=0;n<Arsenal.Count;n++) RefreshDrop(n);
        }

        void RefreshDrop(int n) => SetT(collectionLabels[n],(n+1)+"  "+Arsenal.Names[n]+
            (CollectionLocks.IsOpen(n) ? "" : " • مقفل"));

        void CloseCollection()
        {
            pinGeneration++;
            pinInput.text="";
            collectionPanel.gameObject.SetActive(false);
        }

        void BuildCollection()
        {
            var right=new Vector2(1,.5f);
            collectionPanel=Rt("WeaponPicker",safe,right,right,new Vector2(-392,0),new Vector2(754,740));
            PanelReveal.Attach(collectionPanel.gameObject);
            Img(collectionPanel,new Color(.025f,.055f,.10f,.97f),null,true);
            collectionTitle=Txt(Rt("Title",collectionPanel,MapCenter,MapCenter,new Vector2(-30,322),new Vector2(595,64)),"",32,accent);
            PBtn(collectionPanel,"×",new Vector2(327,322),new Vector2(66,60),CloseCollection,out _);
            var view=Rt("Scroll",collectionPanel,MapCenter,MapCenter,new Vector2(0,-38),new Vector2(720,620));
            Img(view,Color.clear,null,true);
            view.gameObject.AddComponent<RectMask2D>();
            var top=new Vector2(0,1);
            var content=Rt("Items",view,top,top,Vector2.zero,new Vector2(720,((Arsenal.Count+2)/3)*165));
            content.pivot=top;
            var scroll=view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal=false;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            scroll.viewport=view;
            scroll.content=content;
            for (int i=0;i<Arsenal.Count;i++)
            {
                int n=i;
                var tile=Rt("Weapon",content,top,top,new Vector2(120+i%3*240,-82-i/3*165),new Vector2(232,157));
                var bg=Img(tile,new Color(.10f,.19f,.29f),null,true);
                var icon=Rt("Model",tile,MapCenter,MapCenter,new Vector2(0,18),Vector2.one*(Arsenal.Blade(i) || i==2 || i==5 ? 180f : 208f));
                Img(icon,Color.white,CollectionIcon(n)).raycastTarget=false;
                collectionLabels[n]=Txt(Rt("Label",tile,MapCenter,MapCenter,new Vector2(0,-56),new Vector2(230,42)),"",19,Color.white);
                var b=tile.gameObject.AddComponent<Button>();
                b.targetGraphic=bg;
                b.onClick.AddListener(()=>PickDrop(n));
            }
            pinPanel=Stretch("Unlock",collectionPanel);
            Img(pinPanel,new Color(.025f,.055f,.10f,.99f),null,true);
            pinTitle=Txt(Rt("Prompt",pinPanel,MapCenter,MapCenter,new Vector2(0,240),new Vector2(700,76)),"",30,accent);
            var box=Rt("PIN",pinPanel,MapCenter,MapCenter,new Vector2(0,140),new Vector2(490,75));
            var field=Img(box,new Color(.1f,.18f,.26f),null,true);
            pinInput=box.gameObject.AddComponent<InputField>();
            pinInput.targetGraphic=field;
            pinInput.textComponent=Txt(Stretch("Digits",box),"",32,Color.white);
            pinInput.contentType=InputField.ContentType.Pin;
            pinInput.characterLimit=10;
            PBtn(pinPanel,"فتح",new Vector2(132,35),new Vector2(226,72),CheckDrop,out _);
            PBtn(pinPanel,"رجوع",new Vector2(-132,35),new Vector2(226,72),()=>{
                pinGeneration++; pinInput.text=""; pinPanel.gameObject.SetActive(false);
            },out _);
        }

        void PickDrop(int n)
        {
            if (!CanPickWeapon()) return;
            if (CollectionLocks.IsOpen(n))
            {
                pinPanel.gameObject.SetActive(false);
                RefreshDrop(n);
                if (ws.EquipSeries(n,-1)) CloseCollection();
                else SetT(collectionTitle,"تعذر التجهيز، حاول مجددا");
                return;
            }
            selectedDrop=n;
            pinInput.text="";
            SetT(pinTitle,"أدخل رمز "+Arsenal.Names[n]);
            pinPanel.gameObject.SetActive(true);
            pinInput.ActivateInputField();
        }

        async void CheckDrop()
        {
            if (checkingPin || !CanPickWeapon()) return;
            if (Time.unscaledTime<retryPin) { SetT(pinTitle,"انتظر قليلا ثم حاول مجددا"); return; }
            string value=pinInput.text;
            if (value.Length!=10) { SetT(pinTitle,"الرمز عشرة أرقام"); return; }
            int n=selectedDrop, token=pinGeneration;
            checkingPin=true;
            pinInput.text="";
            SetT(pinTitle,"جار التحقق");
            bool ok;
            try { ok=await Task.Run(()=>CollectionLocks.Matches(n,value)); }
            catch (System.Security.Cryptography.CryptographicException) { ok=false; }
            finally { checkingPin=false; }
            if (!this || token!=pinGeneration || !pinPanel || !pinPanel.gameObject.activeInHierarchy || !CanPickWeapon()) return;
            if (!ok)
            {
                if (++pinFailures>=4) { pinFailures=0; retryPin=Time.unscaledTime+30; }
                SetT(pinTitle,pinFailures==0 ? "حاول بعد ثلاثين ثانية" : "الرمز غير صحيح");
                return;
            }
            pinFailures=0;
            CollectionLocks.Save(n);
            PickDrop(n);
        }
    }
}
