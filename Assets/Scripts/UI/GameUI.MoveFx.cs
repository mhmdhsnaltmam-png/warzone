using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject moveFxPanel;
        Text stepFxLabel, trailFxLabel, moveFxHint;

        void BuildMoveFx(RectTransform parent)
        {
            var overlay = Stretch("MoveFxPicker", parent);
            moveFxPanel = overlay.gameObject;
            Img(overlay, new Color(.01f, .02f, .04f, .94f), null, true);
            var panel = Rt("MoveFx", overlay, MapCenter, MapCenter, new Vector2(0, 40), new Vector2(880, 650));
            Img(panel, new Color(.045f, .085f, .135f, 1f), icePanel);
            Txt(Rt("Title", panel, MapCenter, MapCenter, new Vector2(0, 270), new Vector2(790, 70)), "مؤثرات الحركة", 34, accent);
            var step = PBtn(panel, "خطوات", new Vector2(0, 95), new Vector2(720, 88), () =>
            {
                int n = MoveFx.StepChoice + 1;
                MoveFx.StepChoice = n >= MoveFx.StepCount ? -1 : n;
                RefreshMoveFx();
            }, out _);
            stepFxLabel = step.GetComponentInChildren<Text>(true);
            var trail = PBtn(panel, "مسار", new Vector2(0, -10), new Vector2(720, 88), () =>
            {
                int n = MoveFx.TrailChoice + 1;
                MoveFx.TrailChoice = n >= MoveFx.TrailCount ? -1 : n;
                RefreshMoveFx();
            }, out _);
            trailFxLabel = trail.GetComponentInChildren<Text>(true);
            string[] names = { "نار ذهبية", "جليد سماوي", "برق أحمر", "ظل بنفسجي" };
            for (int i = 0; i < names.Length; i++)
            {
                int preset = i;
                PBtn(panel, names[i], new Vector2(-306 + 204*i, 190), new Vector2(195, 69), () =>
                {
                    MoveFx.SelectPair(preset);
                    RefreshMoveFx();
                }, out _);
            }
            moveFxHint = Txt(Rt("Hint", panel, MapCenter, MapCenter, new Vector2(0, -112), new Vector2(830, 92)),
                "", 23, Color.white);
            PBtn(panel, "إيقاف الكل", new Vector2(-186, -236), new Vector2(330, 78), () =>
            {
                MoveFx.SelectPair(-1);
                RefreshMoveFx();
            }, out _);
            PBtn(panel, "رجوع", new Vector2(186, -236), new Vector2(330, 78), () => moveFxPanel.SetActive(false), out _);
            RefreshMoveFx();
            moveFxPanel.SetActive(false);
        }

        void RefreshMoveFx()
        {
            if (moveFxHint != null) SetT(moveFxHint, AdaptiveGraphics.ActiveQuality < 1
                ? "تظهر مؤثرات الحركة من الجودة المتوسطة فما فوق"
                : "اختر طقمًا من الأعلى أو اضغط على الخطوات والمسار لتبديل كل منهما");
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
