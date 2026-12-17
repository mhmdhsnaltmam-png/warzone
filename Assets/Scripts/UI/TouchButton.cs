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

        public event Action<TouchButton> Selected;
        RectTransform rect, parent;
        string layoutKey;
        float size = 1f;
        int editPointer = int.MinValue;
        Vector2 grabOffset;
        bool editing;

        public bool EditMode
        {
            get => editing;
            set
            {
                if (editing == value) return;
                ReleaseAllPointers();
                editing = value;
            }
        }

        public float Size => size;

        void Awake()
        {
            rect = transform as RectTransform;
            parent = transform.parent as RectTransform;
        }

        public void BindLayout(string id)
        {
            if (rect == null || parent == null || string.IsNullOrEmpty(id)) return;
            layoutKey = "hud.button." + id;
        }

        void Start()
        {
            if (layoutKey == null || !PlayerPrefs.HasKey(layoutKey + ".size")) return;
            Vector2 relative = new Vector2(PlayerPrefs.GetFloat(layoutKey + ".x"),
                PlayerPrefs.GetFloat(layoutKey + ".y"));
            rect.localPosition = Rect.NormalizedToPoint(parent.rect, relative);
            Resize(PlayerPrefs.GetFloat(layoutKey + ".size"));
        }

        public void Resize(float factor)
        {
            if (layoutKey == null) return;
            size = Mathf.Clamp(factor, .5f, 2f);
            rect.localScale = Vector3.one * size;
            ClampInsideParent();
        }

        void ClampInsideParent()
        {
            Rect bounds = parent.rect;
            Vector2 half = Vector2.Min(rect.rect.size * size, bounds.size) * .5f;
            Vector3 point = rect.localPosition;
            point.x = Mathf.Clamp(point.x, bounds.xMin + half.x, bounds.xMax - half.x);
            point.y = Mathf.Clamp(point.y, bounds.yMin + half.y, bounds.yMax - half.y);
            rect.localPosition = point;
        }

        public void SaveLayout()
        {
            if (layoutKey == null || parent == null) return;
            Vector2 point = Rect.PointToNormalized(parent.rect, rect.localPosition);
            PlayerPrefs.SetFloat(layoutKey + ".x", point.x);
            PlayerPrefs.SetFloat(layoutKey + ".y", point.y);
            PlayerPrefs.SetFloat(layoutKey + ".size", size);
            PlayerPrefs.Save();
        }

        readonly HashSet<int> activePointers = new HashSet<int>();
        public void OnPointerDown(PointerEventData eventData)
        {
            if (editing)
            {
                if (layoutKey == null || editPointer != int.MinValue || parent == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position,
                    eventData.pressEventCamera, out Vector2 point)) return;
                editPointer = eventData.pointerId;
                grabOffset = (Vector2)rect.localPosition - point;
                Selected?.Invoke(this);
                return;
            }
            if (!activePointers.Add(eventData.pointerId)) return;
            if (activePointers.Count == 1)
            {
                transform.localScale = Vector3.one * (size * .92f);
                onDown?.Invoke();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (editing)
            {
                if (editPointer == eventData.pointerId) editPointer = int.MinValue;
                return;
            }
            if (!activePointers.Remove(eventData.pointerId)) return;
            if (activePointers.Count == 0)
            {
                transform.localScale = Vector3.one * size;
                onUp?.Invoke();
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (editing)
            {
                if (editPointer == eventData.pointerId && parent != null &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position,
                        eventData.pressEventCamera, out Vector2 point))
                {
                    rect.localPosition = point + grabOffset;
                    ClampInsideParent();
                }
                return;
            }
            if (activePointers.Contains(eventData.pointerId)) onDrag?.Invoke(eventData.delta);
        }

        void ReleaseAllPointers()
        {
            editPointer = int.MinValue;
            bool wasPressed = activePointers.Count > 0;
            activePointers.Clear();
            transform.localScale = Vector3.one * size;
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
