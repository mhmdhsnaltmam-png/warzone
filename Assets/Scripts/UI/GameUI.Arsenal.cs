using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject arsenalPanel;
        readonly RawImage[] kitIcons = new RawImage[9];
        readonly Text[] kitLabels = new Text[9];
        readonly Image[] kitTiles = new Image[9];
        Text kitTitle;
        int kitPage, kitModel, kitSight;
        bool kitOptics;

        void ShowArsenal()
        {
            if (!arsenalPanel)
            {
                var area = Stretch("Arsenal", riflePanel.transform);
                arsenalPanel = area.gameObject;
                Img(area, new Color(.015f,.035f,.06f,1f), null, true);
                kitTitle = Txt(Rt("Selected",area,MapCenter,MapCenter,new Vector2(0,303),
                    new Vector2(1100,55)), "", 26, GoldEdge);
                var atlas = Resources.Load<Texture2D>("Arsenal/Icons");
                for (int i = 0; i < 9; i++)
                {
                    int cell = i;
                    var tile = Rt("Item",area,MapCenter,MapCenter,new Vector2(350-350*(i%3),190-153*(i/3)),new Vector2(330,142));
                    kitTiles[i] = Img(tile,Color.white,null,true);
                    var button = tile.gameObject.AddComponent<Button>();
                    button.targetGraphic = kitTiles[i];
                    button.onClick.AddListener(() => ChooseKit(cell));
                    var picture = Rt("Model",tile,MapCenter,MapCenter,new Vector2(0,16),new Vector2(212,106));
                    var icon = kitIcons[i] = picture.gameObject.AddComponent<RawImage>();
                    icon.texture = atlas;
                    icon.raycastTarget = false;
                    kitLabels[i] = Txt(Rt("Name",tile,MapCenter,MapCenter,new Vector2(0,-51),new Vector2(324,37)),"",22,Color.white);
                    kitLabels[i].raycastTarget = false;
                }
                PBtn(area,"السابق",new Vector2(-423,-232),new Vector2(205,64),()=>TurnKit(-1),out _);
                PBtn(area,"التالي",new Vector2(423,-232),new Vector2(205,64),()=>TurnKit(1),out _);
                PBtn(area,"الأسلحة",new Vector2(142,-232),new Vector2(260,64),()=>KitTab(false),out _);
                PBtn(area,"السكوبات",new Vector2(-142,-232),new Vector2(260,64),()=>KitTab(true),out _);
                PBtn(area,"تجهيز",new Vector2(220,-310),new Vector2(340,64),EquipKit,out _);
                PBtn(area,"رجوع",new Vector2(-220,-310),new Vector2(340,64),CloseRifles,out _);
            }
            var current = ws.Current?.s;
            kitModel = current != null && current.series >= 0 ? current.series : 1;
            kitSight = current != null && current.series >= 0 ? current.sight : -1;
            arsenalPanel.SetActive(true);
            KitTab(false);
        }

        void KitTab(bool optics)
        {
            if (optics && !Arsenal.Mountable(kitModel))
            {
                SetT(kitTitle,"اختر سلاحًا ناريًا لتركيب السكوب");
                return;
            }
            kitOptics = optics;
            kitPage = (optics ? kitSight+1 : kitModel)/9;
            TurnKit(0);
        }

        void TurnKit(int step)
        {
            int pages = kitOptics ? 2 : 3;
            kitPage = (kitPage + pages + step) % pages;
            string scope = kitSight < 0 ? "بدون سكوب" : Arsenal.Labels[Arsenal.Count+kitSight] + "  ×" + Arsenal.Zoom(kitSight);
            SetT(kitTitle, Arsenal.Labels[kitModel]+"   •   "+scope+"     "+(kitPage+1)+" / "+pages);
            for (int i=0;i<9;i++)
            {
                int item = kitPage*9 + i - (kitOptics ? 1 : 0);
                bool show = item < (kitOptics ? Arsenal.Sights : Arsenal.Count);
                kitTiles[i].gameObject.SetActive(show);
                if (!show) continue;
                int atlasId = (kitOptics ? Arsenal.Count : 0) + item;
                kitTiles[i].color = item == (kitOptics ? kitSight : kitModel)
                    ? new Color(.1f,.38f,.46f) : new Color(.055f,.12f,.18f);
                kitIcons[i].enabled = item >= 0;
                kitIcons[i].uvRect = new Rect((atlasId%8)/8f, (4-atlasId/8)/5f, .125f, .2f);
                SetT(kitLabels[i],item < 0 ? "بدون سكوب" : Arsenal.Labels[atlasId] +
                    (kitOptics ? "  ×"+Arsenal.Zoom(item) : ""));
            }
        }

        void ChooseKit(int i)
        {
            if (kitOptics) kitSight = kitPage*9+i-1;
            else
            {
                kitModel = kitPage*9+i;
                if (!Arsenal.Mountable(kitModel)) kitSight = -1;
            }
            TurnKit(0);
        }

        void EquipKit()
        {
            if (!CanChooseRifle() || !arsenalPanel.activeInHierarchy) return;
            if (!ws.EquipSeries(kitModel,kitSight))
            {
                SetT(kitTitle,"تعذّر التجهيز، تحقق من انتهاء التلقيم");
                return;
            }
            CloseRifles();
            bag.SetActive(false);
        }
    }
}
