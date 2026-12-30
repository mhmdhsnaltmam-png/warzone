using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// عصا حركة عائمة مع دعم لمس مستقل عن دقة الشاشة.
    public class TouchJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform zone;
        public RectTransform baseRt;
        public RectTransform handle;
        public float radius = 110f;
        public Vector2 Value { get; private set; }
        public bool SprintGesture { get; private set; }
        Vector2 center;
        Vector2 idle;
        int pointerId = int.MinValue;

        void Start()
        {
            if (baseRt != null) idle = baseRt.anchoredPosition;
        }

        void ResetInput()
        {
            SprintGesture = false;
            Value = Vector2.zero;
            pointerId = int.MinValue;
            if (handle != null) handle.anchoredPosition = Vector2.zero;
            if (baseRt != null) baseRt.anchoredPosition = idle;
        }

        void OnDisable() => ResetInput();

        // A focus/pause transition can prevent Unity from delivering PointerUp.
        // Always return the movement stick to neutral to avoid stuck movement.
        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ResetInput();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) ResetInput();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (pointerId != int.MinValue || zone == null || baseRt == null || handle == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    zone, eventData.position, eventData.pressEventCamera, out center)) return;

            eventData.useDragThreshold = false;
            pointerId = eventData.pointerId;
            baseRt.anchoredPosition = center;
            handle.anchoredPosition = Vector2.zero;
            UpdateValue(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == pointerId) UpdateValue(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != pointerId) return;
            SprintGesture = false;
            pointerId = int.MinValue;
            Value = Vector2.zero;
            handle.anchoredPosition = Vector2.zero;
            baseRt.anchoredPosition = idle;
        }

        void UpdateValue(PointerEventData eventData)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    zone, eventData.position, eventData.pressEventCamera, out Vector2 point)) return;
            // Hysteresis avoids repeatedly relatching sprint near the thumb threshold.
            SprintGesture = point.y - center.y > radius * (SprintGesture ? 1.08f : 1.25f);
            Vector2 delta = Vector2.ClampMagnitude(point - center, radius);
            handle.anchoredPosition = delta;
            Value = delta / Mathf.Max(1f, radius);
        }
    }
}
