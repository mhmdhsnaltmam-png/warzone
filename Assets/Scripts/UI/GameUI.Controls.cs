using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace WarZone
{
    public partial class GameUI
    {
        sealed class ControlLayout
        {
            public Image target, preview;
            public string key;
            public Vector2 origin, size;
            public float scale, alpha;

            public void Apply(Image image, Vector2 position)
            {
                image.rectTransform.sizeDelta = size * scale;
                image.rectTransform.anchoredPosition = position;
                var color = image.color;
                color.a = alpha;
                image.color = color;
            }
        }

        readonly List<ControlLayout> controls = new List<ControlLayout>();
        RectTransform layoutPanel;
        ControlLayout selectedControl;

        void RegisterControl(Image image, string id)
        {
            string key = "hud.v1." + id;
            var item = new ControlLayout { target = image, key = key,
                origin = image.rectTransform.anchoredPosition, size = image.rectTransform.sizeDelta,
                scale = Mathf.Clamp(PlayerPrefs.GetFloat(key + ".size", 1), .7f, 1.5f),
                alpha = Mathf.Clamp(PlayerPrefs.GetFloat(key + ".alpha", 1), .3f, 1f) };
            controls.Add(item);
            item.Apply(image, new Vector2(PlayerPrefs.GetFloat(key + ".x", item.origin.x),
                PlayerPrefs.GetFloat(key + ".y", item.origin.y)));
        }

        void EditControls()
        {
            if (layoutPanel != null || controls.Count == 0) return;
            layoutPanel = Stretch("Layout", pausePanel.transform);
            Img(layoutPanel, new Color(.03f,.05f,.08f,.98f), null, true);
            var area = Rt("SafePreview", layoutPanel, safe.anchorMin, safe.anchorMax, Vector2.zero, Vector2.zero);
            foreach (var item in controls)
            {
                var rt = item.target.rectTransform;
                item.preview = Img(Rt(item.key, area, rt.anchorMin, rt.anchorMax,
                    rt.anchoredPosition, rt.sizeDelta), item.target.color, item.target.sprite, true);
                var drag = item.preview.gameObject.AddComponent<TouchButton>();
                drag.onDown = () => SelectControl(item);
                drag.onDrag = d =>
                {
                    if (selectedControl != item) return;
                    var target = item.preview.rectTransform;
                    target.anchoredPosition += d / Mathf.Max(.01f, area.lossyScale.x);
                    ClampControl(target, area);
                };
            }
            SelectControl(controls[0]);
            Image unused;
            var bar = new Vector2(.5f, 1);
            PBtnAt(layoutPanel, "حفظ", bar, new Vector2(-450,-55), new Vector2(190,75), SaveControls, out unused);
            PBtnAt(layoutPanel, "افتراضي", bar, new Vector2(-215,-55), new Vector2(240,75), () =>
            {
                foreach (var item in controls)
                {
                    item.scale = item.alpha = 1f;
                    item.Apply(item.preview, item.origin);
                }
            }, out unused);
            PBtnAt(layoutPanel, "−", bar, new Vector2(-15,-55), new Vector2(110,75), () => ResizeControl(-.1f), out unused);
            PBtnAt(layoutPanel, "+", bar, new Vector2(115,-55), new Vector2(110,75), () => ResizeControl(.1f), out unused);
            PBtnAt(layoutPanel, "شفافية", bar, new Vector2(320,-55), new Vector2(240,75), () =>
            {
                var item = selectedControl;
                item.alpha = item.alpha <= .41f ? 1f : item.alpha - .2f;
                item.Apply(item.preview, item.preview.rectTransform.anchoredPosition);
            }, out unused);
        }

        void SelectControl(ControlLayout item)
        {
            selectedControl = item;
            foreach (var c in controls)
            {
                var color = c == item ? Color.yellow : Color.white;
                color.a = c.alpha;
                c.preview.color = color;
            }
        }

        static void ClampControl(RectTransform rt, RectTransform area)
        {
            Vector2 half = rt.sizeDelta * .5f;
            Vector2 offset = Vector2.Scale(area.rect.size, rt.anchorMin);
            Vector2 p = rt.anchoredPosition + offset;
            p.x = Mathf.Clamp(p.x, half.x, area.rect.width - half.x);
            p.y = Mathf.Clamp(p.y, half.y, area.rect.height - half.y - 100);
            rt.anchoredPosition = p - offset;
        }

        void ResizeControl(float delta)
        {
            var item = selectedControl;
            item.scale = Mathf.Clamp(item.scale + delta, .7f, 1.5f);
            var rt = item.preview.rectTransform;
            item.Apply(item.preview, rt.anchoredPosition);
            ClampControl(rt, (RectTransform)rt.parent);
        }

        void SaveControls()
        {
            foreach (var item in controls)
            {
                Vector2 p = item.preview.rectTransform.anchoredPosition;
                item.Apply(item.target, p);
                PlayerPrefs.SetFloat(item.key + ".x", p.x);
                PlayerPrefs.SetFloat(item.key + ".y", p.y);
                PlayerPrefs.SetFloat(item.key + ".size", item.scale);
                PlayerPrefs.SetFloat(item.key + ".alpha", item.alpha);
            }
            PlayerPrefs.Save();
            Destroy(layoutPanel.gameObject);
        }
    }
}
