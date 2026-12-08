using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// <summary>
    /// Touch pan and pinch zoom for the field map. The map is a single UI surface;
    /// moving/scaling its RectTransform keeps roads, labels and markers aligned.
    /// </summary>
    public sealed class MapPanZoom : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        RectTransform rect;
        Canvas rootCanvas;
        float minScale = 0.85f;
        float maxScale = 2.5f;
        float lastPinchDistance;
        bool pinching;

        void Awake()
        {
            rect = transform as RectTransform;
            rootCanvas = GetComponentInParent<Canvas>();
            if (rect == null) enabled = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            pinching = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (rect == null) return;
            float scale = rootCanvas != null ? Mathf.Max(.01f, rootCanvas.scaleFactor) : 1f;
            rect.anchoredPosition += eventData.delta / scale;
            ClampPan();
        }

        public void OnScroll(PointerEventData eventData)
        {
            Zoom(1f + eventData.scrollDelta.y * .12f);
        }

        void Update()
        {
            if (Input.touchCount != 2)
            {
                pinching = false;
                return;
            }

            Touch a = Input.GetTouch(0);
            Touch b = Input.GetTouch(1);
            float distance = Vector2.Distance(a.position, b.position);
            if (!pinching)
            {
                lastPinchDistance = distance;
                pinching = true;
                return;
            }

            if (lastPinchDistance > 1f)
                Zoom(distance / lastPinchDistance);
            lastPinchDistance = distance;
        }

        void ClampPan()
        {
            if (rect == null) return;
            float extraX = Mathf.Max(0f, rect.rect.width * (rect.localScale.x - 1f) * .5f) + 90f;
            float extraY = Mathf.Max(0f, rect.rect.height * (rect.localScale.y - 1f) * .5f) + 90f;
            Vector2 p = rect.anchoredPosition;
            rect.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -extraX, extraX), Mathf.Clamp(p.y, -extraY, extraY));
        }

        void Zoom(float factor)
        {
            if (rect == null || factor <= 0f) return;
            float current = rect.localScale.x;
            float next = Mathf.Clamp(current * factor, minScale, maxScale);
            rect.localScale = Vector3.one * next;
            ClampPan();
        }
    }
}