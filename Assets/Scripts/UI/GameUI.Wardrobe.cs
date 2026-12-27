using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        static readonly int[] OutfitIds = { 0,5,6,7,8,9,10,11,12,13,14 };
        static readonly string[] OutfitTitles = {
            "الجندي", "مومياء النار", "فتاة الجليد", "المومياء الذهبية",
            "مومياء الجحيم", "أميرة الجليد", "الكيمونو الملكي", "ذو القرون",
            "المومياء البيضاء", "ملكة الفراعنة", "المحاربة القرمزية"
        };
        GameObject wardrobe;
        readonly RenderTexture[] portraits = new RenderTexture[OutfitIds.Length];
        readonly RawImage[] cards = new RawImage[OutfitIds.Length];
        bool takingPortraits;
        GameObject photoStage;
        Text wardrobeTitle, wardrobeConnection;
        readonly GameObject[] selectedCards=new GameObject[OutfitIds.Length];
        static readonly Color GoldEdge=new Color(1f,.78f,.36f);
        static readonly Color BlueEdge=new Color(.35f,.86f,1f);

        // Both supplied atlases use top-left pixel coordinates, independent of device DPI.
        static Vector2 MenuPos(float x,float y) => new Vector2(x-768f,354.5f-y);

        RawImage AtlasPart(Transform parent,Texture2D atlas,float x,float y,float width,float height)
        {
            var rt=Rt("Artwork",parent,MapCenter,MapCenter,MenuPos(x+width*.5f,y+height*.5f),new Vector2(width,height));
            var art=rt.gameObject.AddComponent<RawImage>();
            art.texture=atlas;
            art.uvRect=new Rect(x/1536f,1-(y+height)/709f,width/1536f,height/709f);
            art.raycastTarget=false;
            return art;
        }

        Image MenuHit(Transform parent,string title,float x,float y,float width,float height,System.Action click)
        {
            var rt=Rt(title,parent,MapCenter,MapCenter,MenuPos(x,y),new Vector2(width,height));
            var image=Img(rt,Color.clear,null,true);
            var button=rt.gameObject.AddComponent<Button>();
            button.targetGraphic=image;
            button.transition=Selectable.Transition.None;
            button.onClick.AddListener(()=>click());
            return image;
        }

        void ShowWardrobe()
        {
            if(!wardrobe)
            {
                var panel=Stretch("Wardrobe",settingsPage);
                wardrobe=panel.gameObject;
                PanelReveal.Attach(wardrobe,true);
                Img(panel,new Color(.025f,.06f,.095f),null,true);
                var art=Resources.Load<Texture2D>("MenuArt/Locker");
                if(art)
                {
                    AtlasPart(panel,art,0,0,1536,709);
                    // Mask the old atlas grid, including its baked labels.
                    Img(Rt("Grid",panel,MapCenter,MapCenter,MenuPos(768,362),new Vector2(910,540)),
                        new Color(.025f,.065f,.10f,1f));
                }
                var title=Rt("SelectedName",panel,MapCenter,MapCenter,MenuPos(767,57),new Vector2(326,38));
                Img(title,new Color(.038f,.16f,.20f));
                wardrobeTitle=Txt(Stretch("Name",title),"",23,GoldEdge);
                wardrobeTitle.resizeTextForBestFit=true;
                wardrobeTitle.resizeTextMinSize=13;
                wardrobeTitle.resizeTextMaxSize=23;
                wardrobeTitle.horizontalOverflow=HorizontalWrapMode.Wrap;
                var status=Rt("RoomState",panel,MapCenter,MapCenter,MenuPos(309,57),new Vector2(127,30));
                Img(status,new Color(.04f,.12f,.16f));
                wardrobeConnection=Txt(Stretch("Mode",status),"",18,new Color(.52f,1,.85f));
                outfitImgs=new Image[OutfitIds.Length];
                for(int i=0;i<OutfitIds.Length;i++)
                {
                    int id=OutfitIds[i];
                    var button=outfitImgs[i]=MenuHit(panel,OutfitTitles[i],(i<8?1092:984)-216*(i%4),186+177*(i/4),204,165,
                        ()=>SetOutfitSelection(id));
                    button.color = new Color(.08f,.18f,.24f);
                    var frame=Rt("Portrait",button.transform,MapCenter,MapCenter,new Vector2(0,15),new Vector2(76,123));
                    var image=cards[i]=frame.gameObject.AddComponent<RawImage>();
                    image.raycastTarget=false;
                    image.enabled=image.texture!=null;
                    var dot=Rt("Equipped",button.transform,MapCenter,MapCenter,new Vector2(60,62),Vector2.one*14);
                    selectedCards[i]=dot.gameObject;
                    Img(dot,GoldEdge,circle);
                    Txt(Rt("Name",button.transform,MapCenter,MapCenter,new Vector2(0,-64),new Vector2(198,27)),OutfitTitles[i],16,Color.white);
                }
                var back=MenuHit(panel,"Back",768,666,240,57,()=>wardrobe.SetActive(false));
                if(!art) Txt(Stretch("BackText",back.transform),"رجوع",22,GoldEdge);
            }
            SetT(wardrobeConnection,Net.NetLobby.InRoom ? "أونلاين" : "لعب فردي");
            wardrobe.SetActive(true);
            RefreshOutfitButtons();
            if(!takingPortraits) StartCoroutine(LoadOriginalPortraits());
        }

        // Render the actual installed characters once per wardrobe session.
        IEnumerator LoadOriginalPortraits()
        {
            takingPortraits = true;
            for (int i = 0; i < portraits.Length; i++)
            {
                if (portraits[i] && portraits[i].IsCreated()) continue;
                cards[i].enabled = false;
                if (portraits[i]) Destroy(portraits[i]);
                photoStage = new GameObject("OutfitStudio");
                var stage = photoStage.transform;
                stage.position = new Vector3(0f, 6000f, 0f);
                var model = Phase1CharacterFactory.Attach(SoldierModel.OutfitName(OutfitIds[i]), stage, Phase1CharacterFactory.StandingHeight, out var actor);
                if (model)
                {
                    if (actor) { actor.Update(0f); actor.enabled = false; }
                    var snap = model.GetComponent<CharGroundSnap>();
                    if (snap) snap.enabled = false;
                    var parts = model.GetComponentsInChildren<Renderer>(true);
                    Bounds frame = default;
                    bool framed = false;
                    foreach (var part in parts)
                    {
                        part.gameObject.layer = 30;
                        part.enabled = !part.forceRenderingOff && !part.name.StartsWith("FirstPersonArmsMesh_");
                        part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        if (!part.enabled || !part.gameObject.activeInHierarchy) continue;
                        if (!framed) frame = part.bounds;
                        else frame.Encapsulate(part.bounds);
                        framed = true;
                    }
                    var camera = new GameObject("PortraitCamera").AddComponent<Camera>();
                    camera.transform.SetParent(stage, false);
                    camera.transform.localPosition = new Vector3(0,.9f,3f);
                    camera.transform.localRotation = Quaternion.Euler(0,180,0);
                    camera.cullingMask = 1 << 30;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.15f,.22f,.27f);
                    camera.orthographic = true;
                    const float aspect = 155f / 250f;
                    camera.orthographicSize = 1.06f;
                    // Fit tall crowns and wide wings without changing the actor's actual scale.
                    if (framed && frame.size.y > .2f && frame.size.y < 4f && frame.size.x < 4f)
                    {
                        camera.transform.position = frame.center + Vector3.forward*3f;
                        camera.orthographicSize = Mathf.Max(.93f,1.08f*Mathf.Max(frame.extents.y,frame.extents.x/aspect));
                    }
                    camera.farClipPlane = 6f;
                    camera.allowHDR = false;
                    camera.allowMSAA = false;
                    portraits[i] = new RenderTexture(155,250,16,RenderTextureFormat.ARGB32);
                    camera.targetTexture = portraits[i];
                    camera.aspect = aspect;
                    yield return new WaitForEndOfFrame();
                    if (portraits[i].IsCreated())
                    {
                        cards[i].texture = portraits[i];
                        cards[i].enabled = true;
                    }
                    camera.enabled = false;
                    camera.targetTexture = null;
                    foreach (var part in parts)
                        foreach (var mat in part.sharedMaterials)
                            if (!part.forceRenderingOff && mat && mat.hideFlags == HideFlags.DontSave) Destroy(mat);
                }
                Destroy(photoStage);
                photoStage = null;
            }
            takingPortraits = false;
        }

        void ReleaseWardrobe()
        {
            if (photoStage) Destroy(photoStage);
            foreach (var portrait in portraits)
                if (portrait) { portrait.Release(); Destroy(portrait); }
        }
    }
}
