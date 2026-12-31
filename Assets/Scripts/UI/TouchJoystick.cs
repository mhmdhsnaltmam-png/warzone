using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// عصا حركة عائمة مع دعم لمس مستقل عن دقة الشاشة.
    public class TouchJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler,
        IInitializePotentialDragHandler, ICancelHandler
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
        int viewportWidth, viewportHeight;

        // A display mode change may leave the original finger stationary,
        // in which case the EventSystem will not deliver another drag.
        internal void CheckViewport()
        {
            if (pointerId != int.MinValue && (Screen.width != viewportWidth || Screen.height != viewportHeight))
                ResetInput();
        }

        void Start()
        {
            if (baseRt != null) idle = baseRt.anchoredPosition;
        }

        public void OnInitializePotentialDrag(PointerEventData data) => data.useDragThreshold = false;
        public void OnCancel(BaseEventData data) => ResetInput();

        internal void ResetInput()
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
            if (Time.timeScale <= 0f || pointerId != int.MinValue || zone == null || baseRt == null || handle == null) return;
            Vector2 start = eventData.position;
            if (!(start.x >= 0f && start.y >= 0f && start.x < Screen.width && start.y < Screen.height)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    zone, start, eventData.pressEventCamera, out center)) return;

            eventData.useDragThreshold = false;
            pointerId = eventData.pointerId;
            viewportWidth = Screen.width;
            viewportHeight = Screen.height;
            baseRt.anchoredPosition = center;
            handle.anchoredPosition = Vector2.zero;
            UpdateValue(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            CheckViewport();
            if (eventData.pointerId != pointerId) return;
            Vector2 p = eventData.position;
            if (Time.timeScale <= 0f || p.x < 0f || p.y < 0f || p.x >= Screen.width || p.y >= Screen.height)
                ResetInput();
            else UpdateValue(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == pointerId) ResetInput();
        }

        void UpdateValue(PointerEventData eventData)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    zone, eventData.position, eventData.pressEventCamera, out Vector2 point))
            {
                ResetInput();
                return;
            }
            // Hysteresis avoids repeatedly relatching sprint near the thumb threshold.
            SprintGesture = point.y - center.y > radius * (SprintGesture ? 1.08f : 1.25f);
            Vector2 delta = Vector2.ClampMagnitude(point - center, radius);
            handle.anchoredPosition = delta;
            Value = delta / Mathf.Max(1f, radius);
        }
    }
}
