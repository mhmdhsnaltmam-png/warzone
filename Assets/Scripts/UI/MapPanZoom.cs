using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// <summary>
    /// Touch pan and pinch zoom for the field map. The map is a single UI surface;
    /// moving/scaling its RectTransform keeps roads, labels and markers aligned.
    /// </summary>
    public sealed class MapPanZoom : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        internal System.Action<Vector2> BuildingTap;
        internal System.Func<Vector2,bool> NoteTap;
        public void OnPointerClick(PointerEventData e)
        {
            if(!pinching && !e.dragging && Input.touchCount<2 &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,e.pressEventCamera,out var point))
            {
                // Ordinary map notes consume their own gesture. They never
                // forward it to another map mode.
                if(NoteTap!=null && NoteTap(point)) return;
                BuildingTap?.Invoke(point);
            }
        }
        RectTransform rect;
        Canvas rootCanvas;
        const float minScale = 1f;
        const float maxScale = 4f;
        float lastPinchDistance;
        bool pinching;

        public void ResetView()
        {
            rect = transform as RectTransform;
            rect.localScale = Vector3.one;
            rect.anchoredPosition = Vector2.zero;
            pinching = false;
        }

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
            if (rect == null || Input.touchCount >= 2) return;
            float scale = rootCanvas != null ? Mathf.Max(.01f, rootCanvas.scaleFactor) : 1f;
            rect.anchoredPosition += eventData.delta / scale;
            ClampPan();
        }

        public void OnScroll(PointerEventData eventData)
        {
            Zoom(1f + eventData.scrollDelta.y * .12f, eventData.position);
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
                Zoom(distance / lastPinchDistance, (a.position+b.position)*.5f);
            lastPinchDistance = distance;
        }

        void ClampPan()
        {
            if (rect == null) return;
            float extraX = Mathf.Max(0f, rect.rect.width * (rect.localScale.x - 1f) * .5f);
            float extraY = Mathf.Max(0f, rect.rect.height * (rect.localScale.y - 1f) * .5f);
            Vector2 p = rect.anchoredPosition;
            rect.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -extraX, extraX), Mathf.Clamp(p.y, -extraY, extraY));
        }

        void Zoom(float factor, Vector2 focus)
        {
            if (rect == null || factor <= 0f) return;
            float current = rect.localScale.x;
            float next = Mathf.Clamp(current * factor, minScale, maxScale);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect.parent as RectTransform, focus, null, out var p)) return;
            rect.anchoredPosition = p + (rect.anchoredPosition-p)*(next/current);
            rect.localScale = Vector3.one * next;
            ClampPan();
        }
    }
}