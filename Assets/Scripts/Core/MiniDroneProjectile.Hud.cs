using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone
{
    /// أزرار المسيّرة الصغيرة بنظام uGUI (TouchButton) بدل OnGUI،
    /// فيعمل كل زر مع العصا في نفس الوقت (لمس متعدد). الوظائف نفسها لم تتغير.
    public partial class MiniDroneProjectile
    {
        bool hudBuilt;
        bool liftUpHeld;
        RawImage lockButtonImage;
        bool liftDownHeld;

        void BuildHud()
        {
            if (hudBuilt) return;

            // بدون EventSystem لا تعمل أزرار uGUI؛ نترك الأزرار القديمة تعمل كاحتياط.
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                Debug.LogWarning("MiniDroneHud: no EventSystem found, old buttons kept");
                return;
            }

            GameObject root = new GameObject("MiniDroneHud", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500; // فوق واجهة اللعبة العادية
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            root.AddComponent<GraphicRaycaster>();

            Vector2 br = new Vector2(1f, 0f); // أسفل اليمين
            Vector2 tr = new Vector2(1f, 1f); // أعلى اليمين
            Vector2 tl = new Vector2(0f, 1f); // أعلى اليسار

            // أسفل اليمين (مكان الإبهام): الانقضاض كبير في الزاوية، وقفل الهدف بجانبه على نفس الخط.
            TouchButton dive = HudButton(root.transform, "Dive", "mini_dive", "BOOM",
                .6992f, br, new Vector2(-24f, 24f), 300f);
            TouchButton lockBtn = HudButton(root.transform, "TargetLock", "mini_lock", "LOCK",
                .4746f, br, new Vector2(-24f - 300f - 18f, 24f), 300f);
            lockButtonImage = lockBtn.GetComponent<RawImage>();
            RefreshLockButtonVisual();

            // الصف السفلي: كاميرا ثم عودة على يسار زر قفل الهدف، على نفس خط القاعدة.
            float colW = 280f;
            float camX = -24f - 300f - 18f - 300f - 18f;
            TouchButton cam = HudButton(root.transform, "Cam", "mini_camera", "CAM",
                .3398f, br, new Vector2(camX, 24f), colW);
            TouchButton back = HudButton(root.transform, "Return", "mini_return", "EXIT",
                .3418f, br, new Vector2(camX - colW - 14f, 24f), colW);

            // أعلى اليسار: ارتفاع + / -
            TouchButton up = HudButton(root.transform, "LiftUp", "mini_speed_up", "ALT +",
                .4102f, tl, new Vector2(24f, -130f), 300f);
            TouchButton down = HudButton(root.transform, "LiftDown", "mini_speed_down", "ALT -",
                .3965f, tl, new Vector2(24f, -267f), 300f);

            dive.onDown = () => BeginDiveOrDetonate();
            lockBtn.onDown = () => ToggleTargetLock();
            cam.onDown = () => fpv = !fpv;
            back.onDown = () => ExitFlight();
            up.onDown = () => liftUpHeld = true;
            up.onUp = () => liftUpHeld = false;
            down.onDown = () => liftDownHeld = true;
            down.onUp = () => liftDownHeld = false;

            MiniDroneHudWatcher watcher = root.AddComponent<MiniDroneHudWatcher>();
            watcher.drone = this;
            watcher.pump = PumpHudLift;

            hudBuilt = true;
        }

        void RefreshLockButtonVisual()
        {
            if (lockButtonImage == null) return;
            bool isLocked = lockedTarget != null && !lockedTarget.IsDead;
            lockButtonImage.color = isLocked
                ? new Color(.25f, 1f, .42f, 1f)
                : Color.white;
        }

        // يُستدعى كل إطار: نفس منطق الزر القديم (يثبّت الأمر 0.12 ثانية ويتجدد).
        void PumpHudLift()
        {
            float lift = 0f;
            if (liftUpHeld) lift += 1f;
            if (liftDownHeld) lift -= 1f;
            if (lift != 0f)
            {
                liftInput = lift;
                liftInputUntil = Time.unscaledTime + .12f;
            }
        }

        static TouchButton HudButton(Transform parent, string name, string resource,
            string fallbackLabel, float heightOverWidth, Vector2 anchor, Vector2 pos, float width)
        {
            RectTransform rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(width, width * heightOverWidth);

            RawImage raw = rt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = true;

            Texture2D tex = Resources.Load<Texture2D>("HUD_MiniDrone/" + resource);
            if (tex != null)
            {
                raw.texture = tex;
            }
            else
            {
                // الصورة مفقودة: زر نصي بسيط حتى لا يضيع زر الخروج.
                Debug.LogWarning("MiniDroneHud: missing HUD_MiniDrone/" + resource);
                raw.color = new Color(.03f, .1f, .17f, .95f);
                GameObject label = new GameObject("Label", typeof(RectTransform));
                RectTransform lrt = label.GetComponent<RectTransform>();
                lrt.SetParent(rt, false);
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
                Text t = label.AddComponent<Text>();
                t.font = Font.CreateDynamicFontFromOSFont("Arial", 32);
                t.text = fallbackLabel;
                t.fontSize = 36;
                t.alignment = TextAnchor.MiddleCenter;
                t.color = Color.white;
                t.raycastTarget = false;
            }

            return rt.gameObject.AddComponent<TouchButton>();
        }
    }

    /// يزيل أزرار المسيّرة عند انتهاء الرحلة، ويثبّت أمر الارتفاع كل إطار.
    public class MiniDroneHudWatcher : MonoBehaviour
    {
        public MiniDroneProjectile drone;
        public System.Action pump;

        void Update()
        {
            if (drone == null)
            {
                Destroy(gameObject);
                return;
            }
            if (pump != null) pump();
        }
    }
}
