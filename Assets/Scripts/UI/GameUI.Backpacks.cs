using System;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject bagSkinPanel;
        Text[] bagSkinLabels;

        void BuildBackpacks(RectTransform parent)
        {
            var overlay = Stretch("BackpackPicker", parent);
            bagSkinPanel = overlay.gameObject;
            Img(overlay, new Color(.01f, .02f, .04f, .94f), null, true);
            var panel = Rt("Backpacks", overlay, MapCenter, MapCenter, new Vector2(0, 40), new Vector2(840, 620));
            Img(panel, new Color(.045f, .085f, .135f, 1f), icePanel);
            Txt(Rt("Title", panel, MapCenter, MapCenter, new Vector2(0, 245), new Vector2(790, 70)), "اختر الحقيبة", 34, accent);
            bagSkinLabels = new Text[BackPack.Names.Length + 1];
            for (int i = -1; i < BackPack.Names.Length; i++)
            {
                int id = i;
                var b = PBtn(panel, "حقيبة", new Vector2(0, 140 - 100 * (i + 1)), new Vector2(680, 86), () =>
                {
                    BackPack.Selected = id;
                    RefreshBackpacks();
                }, out _);
                bagSkinLabels[i + 1] = b.GetComponentInChildren<Text>(true);
            }
            PBtn(panel, "رجوع", new Vector2(-200, -255), new Vector2(320, 75), () => bagSkinPanel.SetActive(false), out _);
            PBtn(panel, "مؤثرات الحركة", new Vector2(200, -255), new Vector2(320, 75), OpenMoveFx, out _);
            BuildMoveFx(parent);
            RefreshBackpacks();
            bagSkinPanel.SetActive(false);
        }

        void RefreshBackpacks()
        {
            if (bagSkinLabels == null) return;
            int sel = BackPack.Selected;
            for (int i = -1; i < BackPack.Names.Length; i++)
            {
                if (bagSkinLabels[i + 1] == null) continue;
                string n = i < 0 ? "بدون حقيبة" : BackPack.Names[i];
                SetT(bagSkinLabels[i + 1], (i == sel ? "✓  " : "") + n);
            }
        }

        void OpenBackpacks()
        {
            if (bagSkinPanel == null) return;
            RefreshBackpacks();
            bagSkinPanel.transform.SetAsLastSibling();
            bagSkinPanel.SetActive(true);
        }
    }
}
