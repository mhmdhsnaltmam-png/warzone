using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        static readonly int[] OutfitIds = { 0,2,3,4,5,6,7,8,9,10,11,12,13,14,15 };
        static readonly string[] OutfitTitles = {
            "الجندي", "المومياء البيضاء", "المومياء الصفراء", "التكتيكي", "المحارب",
            "الزي الأبيض", "المقاتل", "الحارسة", "الفارسة", "صياد الصحراء",
            "الدرع الذهبي", "نيزوكو", "القوات الخاصة", "تانجيرو", "الزي اليمني"
        };
        GameObject wardrobe;
        readonly RenderTexture[] portraits = new RenderTexture[OutfitIds.Length];
        readonly RawImage[] cards = new RawImage[OutfitIds.Length];
        bool takingPortraits;
        GameObject photoStage;
        Text wardrobeTitle;

        void ShowWardrobe()
        {
            if (wardrobe == null)
            {
                var panel = Stretch("Wardrobe", settingsPage);
                wardrobe = panel.gameObject;
                Img(panel, new Color(.025f,.06f,.095f,.99f), null, true);
                Vector2 center = new Vector2(.5f,.5f);
                wardrobeTitle = Txt(Rt("Title", panel, center, center, new Vector2(0,409), new Vector2(880,66)),
                    "البدلات", 40, accent);
                outfitImgs = new Image[OutfitIds.Length];
                for (int i = 0; i < OutfitIds.Length; i++)
                {
                    int id = OutfitIds[i];
                    var pos = new Vector2((2-i%5)*242, 231-243*(i/5));
                    var button = PBtn(panel, "", pos, new Vector2(220,232),
                        () => SetOutfitSelection(id), out outfitImgs[i]);
                    button.name = "Outfit" + id;
                    var frame = Rt("Portrait",button.transform,center,center,new Vector2(0,19),new Vector2(109,176));
                    var image = frame.gameObject.AddComponent<RawImage>();
                    image.raycastTarget = false;
                    cards[i] = image;
                    if (id >= 5) image.texture = Resources.Load<Texture2D>("Wardrobe/Card" + id);
                    image.enabled = image.texture != null;
                    Txt(Rt("Caption", button.transform,center,center,new Vector2(0,-87),new Vector2(215,43)),
                        OutfitTitles[i], 24, Color.white);
                }
                PBtn(panel, "رجوع", new Vector2(0,-427), new Vector2(310,72),
                    () => wardrobe.SetActive(false), out _);
            }
            wardrobe.SetActive(true);
            RefreshOutfitButtons();
            if (!takingPortraits) StartCoroutine(LoadOriginalPortraits());
        }

        // Render the installed models once, including the ivory material variant.
        IEnumerator LoadOriginalPortraits()
        {
            takingPortraits = true;
            for (int i = 0; i < portraits.Length; i++)
            {
                if (cards[i].texture is Texture2D) continue;
                if (portraits[i] && portraits[i].IsCreated()) continue;
                cards[i].enabled = false;
                if (portraits[i]) Destroy(portraits[i]);
                photoStage = new GameObject("OutfitStudio");
                var stage = photoStage.transform;
                stage.position = new Vector3(0f, 6000f, 0f);
                var model = Phase1CharacterFactory.Attach(SoldierModel.OutfitName(OutfitIds[i]), stage, 1.8f, out var actor);
                if (model)
                {
                    if (actor) { actor.Update(0f); actor.enabled = false; }
                    var snap = model.GetComponent<CharGroundSnap>();
                    if (snap) snap.enabled = false;
                    foreach (var part in model.GetComponentsInChildren<Renderer>(true))
                    {
                        part.gameObject.layer = 30;
                        part.enabled = !part.forceRenderingOff && !part.name.StartsWith("FirstPersonArmsMesh_");
                        part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    var camera = new GameObject("PortraitCamera").AddComponent<Camera>();
                    camera.transform.SetParent(stage, false);
                    camera.transform.localPosition = new Vector3(0,.9f,3f);
                    camera.transform.localRotation = Quaternion.Euler(0,180,0);
                    camera.cullingMask = 1 << 30;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.15f,.22f,.27f);
                    camera.orthographic = true;
                    camera.orthographicSize = 1.06f;
                    camera.farClipPlane = 6f;
                    camera.allowHDR = false;
                    camera.allowMSAA = false;
                    portraits[i] = new RenderTexture(155,250,16,RenderTextureFormat.ARGB32);
                    camera.targetTexture = portraits[i];
                    camera.aspect = 155f / 250f;
                    yield return new WaitForEndOfFrame();
                    if (portraits[i].IsCreated())
                    {
                        cards[i].texture = portraits[i];
                        cards[i].enabled = true;
                    }
                    camera.enabled = false;
                    camera.targetTexture = null;
                    foreach (var part in model.GetComponentsInChildren<Renderer>(true))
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
