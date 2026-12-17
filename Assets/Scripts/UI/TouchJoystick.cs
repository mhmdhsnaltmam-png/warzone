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
        public const float MinDeadZone = .02f, MaxDeadZone = .15f;
        float deadZone = .04f;

        public float DeadZone
        {
            get => deadZone;
            set
            {
                deadZone = Mathf.Clamp(value, MinDeadZone, MaxDeadZone);
                PlayerPrefs.SetFloat("stick_dead_zone", deadZone);
            }
        }

        void Awake()
        {
            deadZone = Mathf.Clamp(PlayerPrefs.GetFloat("stick_dead_zone", .04f), MinDeadZone, MaxDeadZone);
        }

        public Vector2 Value { get; private set; }

        public bool GroundControls { get; private set; } = true;
        public int Gesture { get; private set; }
        public bool Held => pointerId != int.MinValue;

        public void SetGroundControls(bool ground)
        {
            if (GroundControls == ground) return;
            ResetInput();
            GroundControls = ground;
        }

        Vector2 center;
        Vector2 idle;
        int pointerId = int.MinValue;

        void Start()
        {
            if (baseRt != null) idle = baseRt.anchoredPosition;
        }

        void ResetInput()
        {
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

            Gesture++;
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
            pointerId = int.MinValue;
            Value = Vector2.zero;
            handle.anchoredPosition = Vector2.zero;
            baseRt.anchoredPosition = idle;
        }

        void UpdateValue(PointerEventData eventData)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    zone, eventData.position, eventData.pressEventCamera, out Vector2 point)) return;
            float r = Mathf.Max(1f, radius);
            Vector2 offset = point - center;
            Vector2 delta = Vector2.ClampMagnitude(offset, r);
            handle.anchoredPosition = delta;
            if (!GroundControls)
            {
                Value = delta / r;
                return;
            }
            if (offset.sqrMagnitude > r * r)
            {
                center = point - delta;
                baseRt.anchoredPosition = center;
            }
            float length = delta.magnitude;
            if (length <= r * deadZone)
            {
                Value = Vector2.zero;
                return;
            }
            float t = Mathf.InverseLerp(deadZone, 1f, length / r);
            // Map onto the controller's usable range so the two dead zones do not stack.
            float response = Mathf.Lerp(.04f, 1f, t * (.85f + .15f * t));
            Value = delta * (response / length);
        }
    }
}
