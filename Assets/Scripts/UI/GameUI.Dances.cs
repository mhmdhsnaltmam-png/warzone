using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        const int DanceColumns = 4, DanceCells = 24, DanceStep = 140;
        readonly Sprite[] danceIcons = new Sprite[DanceMotion.Count];
        readonly Image[] danceTiles = new Image[DanceCells];
        readonly Text[] danceNumbers = new Text[DanceCells];
        readonly int[] danceIds = new int[DanceCells];
        RectTransform dancePanel, danceContent;
        int danceRow = -1;
        Texture2D danceSheet;

        Sprite DanceIcon(int i)
        {
            if (!danceSheet) return null;
            if (!danceIcons[i])
                danceIcons[i] = Sprite.Create(danceSheet, new Rect(i % 12 * 128, (14 - i / 12) * 128, 128, 128),
                    new Vector2(.5f,.5f), 100f, 0, SpriteMeshType.FullRect);
            return danceIcons[i];
        }

        void BuildDanceButton()
        {
            danceSheet = Resources.Load<Texture2D>("Dances/Icons");
            var rt = Rt("Dances", safe, TopRightAnchor, TopRightAnchor, TRp(1310,52), Vector2.one * (68f*K));
            var bg = Img(rt, new Color(.06f,.17f,.28f,.95f), circle, true);
            Img(Rt("Dance",rt,MapCenter,MapCenter,Vector2.zero,Vector2.one*(55f*K)), Color.white, DanceIcon(4));
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(ToggleDances);
            flightHide.Add(rt.gameObject);
        }

        void ToggleDances()
        {
            if (dancePanel && dancePanel.gameObject.activeSelf) { dancePanel.gameObject.SetActive(false); return; }
            if (flight || hp.IsDead || pc.Dropping || !ws.isActiveAndEnabled) return;
            if (!dancePanel) BuildDancePanel();
            dancePanel.SetAsLastSibling();
            dancePanel.gameObject.SetActive(true);
            RefreshDances(Vector2.zero);
        }

        void BuildDancePanel()
        {
            var right = new Vector2(1,.5f);
            dancePanel = Rt("DancePicker", safe, right,right,new Vector2(-345,0),new Vector2(604,760));
            PanelReveal.Attach(dancePanel.gameObject);
            Img(dancePanel, new Color(.025f,.055f,.10f,.96f),null,true);
            Txt(Rt("Title",dancePanel,MapCenter,MapCenter,new Vector2(-30,332),new Vector2(450,64)),
                "الحركات والرقصات",34,Color.white);
            PBtn(dancePanel,"×",new Vector2(252,332),new Vector2(66,60),ToggleDances,out _);
            PBtn(dancePanel,"إيقاف",new Vector2(0,-330),new Vector2(270,64),() =>
            {
                ws.Dance.Stop();
                dancePanel.gameObject.SetActive(false);
            },out _);
            var view = Rt("Scroll",dancePanel,MapCenter,MapCenter,Vector2.zero,new Vector2(560,560));
            Img(view,Color.clear,null,true);
            view.gameObject.AddComponent<RectMask2D>();
            var top = new Vector2(0,1);
            int rows = (DanceMotion.Count + DanceColumns - 1) / DanceColumns;
            danceContent = Rt("Content",view,top,top,Vector2.zero,new Vector2(560,rows*DanceStep));
            danceContent.pivot = top;
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.viewport = view;
            scroll.content = danceContent;
            for (int i=0; i<DanceCells; i++)
            {
                int cell=i;
                var tile = Rt("Move",danceContent,top,top,Vector2.zero,Vector2.one*132);
                var bg = Img(tile,new Color(.10f,.19f,.29f),null,true);
                danceTiles[i] = Img(Rt("Icon",tile,MapCenter,MapCenter,new Vector2(0,10),Vector2.one*105),Color.white);
                danceNumbers[i] = Txt(Rt("Number",tile,MapCenter,MapCenter,new Vector2(0,-50),new Vector2(124,28)),"",20,accent);
                var button = tile.gameObject.AddComponent<Button>();
                button.targetGraphic=bg;
                button.onClick.AddListener(()=>ChooseDance(danceIds[cell]));
            }
            scroll.onValueChanged.AddListener(RefreshDances);
        }

        void RefreshDances(Vector2 unused)
        {
            int row = Mathf.Max(0, Mathf.FloorToInt(danceContent.anchoredPosition.y / DanceStep)-1);
            if (row == danceRow) return;
            danceRow = row;
            for (int i=0; i<DanceCells; i++)
            {
                int n = row*DanceColumns+i;
                var tile = (RectTransform)danceTiles[i].transform.parent;
                tile.gameObject.SetActive(n<DanceMotion.Count);
                if (n>=DanceMotion.Count) continue;
                tile.anchoredPosition = new Vector2(70+(n%4)*DanceStep,-70-(n/4)*DanceStep);
                if (danceIds[i] == n+1) continue;
                danceIds[i]=n+1;
                danceTiles[i].sprite=DanceIcon(n);
                SetT(danceNumbers[i], DanceMotion.Labels[n]);
            }
        }

        void ChooseDance(int id)
        {
            if (hp.IsDead || flight || !ws.isActiveAndEnabled || !ws.BeginDance((byte)id))
            {
                Net.NetLobby.Toast("توقف عن الحركة وتأكد من جاهزية الشخصية");
                return;
            }
            if (rig.firstPerson) rig.ToggleView();
            dancePanel.gameObject.SetActive(false);
        }
    }
}
