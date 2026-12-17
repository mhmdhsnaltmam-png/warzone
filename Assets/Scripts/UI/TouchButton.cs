using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// زر لمس يضمن تحرير الأمر حتى مع تعدد نقاط اللمس أو تعطيل العنصر.
    public class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public Action onDown;
        public Action onUp;
        public Action<Vector2> onDrag;

        readonly HashSet<int> activePointers = new HashSet<int>();
        public void OnPointerDown(PointerEventData eventData)
        {
            if (!activePointers.Add(eventData.pointerId)) return;
            if (onDrag != null) eventData.useDragThreshold = false;
            if (activePointers.Count == 1)
            {
                transform.localScale = Vector3.one * .92f;
                onDown?.Invoke();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!activePointers.Remove(eventData.pointerId)) return;
            if (activePointers.Count == 0)
            {
                transform.localScale = Vector3.one;
                onUp?.Invoke();
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (activePointers.Contains(eventData.pointerId)) onDrag?.Invoke(eventData.delta);
        }

        void ReleaseAllPointers()
        {
            bool wasPressed = activePointers.Count > 0;
            activePointers.Clear();
            transform.localScale = Vector3.one;
            if (wasPressed) onUp?.Invoke();
        }

        void OnDisable() => ReleaseAllPointers();

        // Android may interrupt touch delivery when the app loses focus or is backgrounded.
        // Release held actions immediately so automatic fire cannot remain stuck.
        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseAllPointers();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) ReleaseAllPointers();
        }
    }
}
