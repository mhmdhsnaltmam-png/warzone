using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// <summary>
    /// Lightweight press feedback for layered beveled HUD buttons.
    /// The face drops slightly into its rim to reinforce the raised-button look.
    /// </summary>
    public sealed class DepthButtonFeedback : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        RectTransform face;
        Vector3 baseScale;
        Vector2 baseFacePosition;
        bool pressed;

        void Awake()
        {
            baseScale = transform.localScale;
            face = transform.Find("Face") as RectTransform;
            if (face != null) baseFacePosition = face.anchoredPosition;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pressed = true;
            transform.localScale = baseScale * .97f;
            if (face != null) face.anchoredPosition = baseFacePosition + Vector2.down * 2f;
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) => Release();

        void OnDisable() => Release();

        void Release()
        {
            if (!pressed) return;
            pressed = false;
            transform.localScale = baseScale;
            if (face != null) face.anchoredPosition = baseFacePosition;
        }
    }
}