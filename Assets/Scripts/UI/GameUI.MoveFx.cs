using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject moveFxPanel;
        Text stepFxLabel, trailFxLabel;

        void BuildMoveFx(RectTransform parent)
        {
            var overlay = Stretch("MoveFxPicker", parent);
            moveFxPanel = overlay.gameObject;
            Img(overlay, new Color(.01f, .02f, .04f, .94f), null, true);
            var panel = Rt("MoveFx", overlay, MapCenter, MapCenter, new Vector2(0, 40), new Vector2(840, 560));
            Img(panel, new Color(.045f, .085f, .135f, 1f), icePanel);
            Txt(Rt("Title", panel, MapCenter, MapCenter, new Vector2(0, 215), new Vector2(790, 70)), "مؤثرات الحركة", 34, accent);
            var step = PBtn(panel, "خطوات", new Vector2(0, 95), new Vector2(700, 100), () =>
            {
                int n = MoveFx.StepChoice + 1;
                MoveFx.StepChoice = n >= MoveFx.StepCount ? -1 : n;
                RefreshMoveFx();
            }, out _);
            stepFxLabel = step.GetComponentInChildren<Text>(true);
            var trail = PBtn(panel, "مسار", new Vector2(0, -25), new Vector2(700, 100), () =>
            {
                int n = MoveFx.TrailChoice + 1;
                MoveFx.TrailChoice = n >= MoveFx.TrailCount ? -1 : n;
                RefreshMoveFx();
            }, out _);
            trailFxLabel = trail.GetComponentInChildren<Text>(true);
            Txt(Rt("Hint", panel, MapCenter, MapCenter, new Vector2(0, -115), new Vector2(790, 60)),
                "اضغط الزر لتبديل المؤثر. المسار يظهر أثناء الجري والقفز.", 24, Color.white);
            PBtn(panel, "رجوع", new Vector2(0, -215), new Vector2(320, 75), () => moveFxPanel.SetActive(false), out _);
            RefreshMoveFx();
            moveFxPanel.SetActive(false);
        }

        void RefreshMoveFx()
        {
            if (stepFxLabel != null) SetT(stepFxLabel, "أثر الخطوات:  " + MoveFx.StepName(MoveFx.StepChoice));
            if (trailFxLabel != null) SetT(trailFxLabel, "مسار الجري:  " + MoveFx.TrailName(MoveFx.TrailChoice));
        }

        void OpenMoveFx()
        {
            if (moveFxPanel == null) return;
            RefreshMoveFx();
            moveFxPanel.transform.SetAsLastSibling();
            moveFxPanel.SetActive(true);
        }
    }
}
