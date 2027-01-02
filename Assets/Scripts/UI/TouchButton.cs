using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WarZone
{
    /// زر لمس يضمن تحرير الأمر حتى مع تعدد نقاط اللمس أو تعطيل العنصر.
    public class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler,
        IInitializePotentialDragHandler, ICancelHandler
    {
        public Action onDown;
        public Action onUp;
        // A game action that commits only on a genuine pointer release.
        public Action onConfirmedUp;
        public Action onCanceled;
        public Action<Vector2> onDrag;

        LookGesture look;
        float slop;
        internal void BindLook(LookGesture gesture, Action<Vector2> apply, float threshold)
        {
            look = gesture;
            onDrag = apply;
            slop = threshold;
        }

        public void OnInitializePotentialDrag(PointerEventData data)
        {
            if (onDrag != null) data.useDragThreshold = false;
        }

        readonly HashSet<int> activePointers = new HashSet<int>();
        public void OnPointerDown(PointerEventData eventData)
        {
            var start = eventData.position;
            if (look != null && !(start.x >= 0f && start.y >= 0f && start.x < Screen.width && start.y < Screen.height)) return;
            if (!activePointers.Add(eventData.pointerId)) return;
            if (onDrag != null) eventData.useDragThreshold = false;
            if (Time.timeScale > 0f)
                look?.Begin(eventData.pointerId, eventData.position.x, eventData.position.y, slop, Screen.width, Screen.height);
            if (activePointers.Count == 1)
            {
                if (look == null || slop > 0f) transform.localScale = Vector3.one * .92f;
                onDown?.Invoke();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            // StandaloneInputModule sends PointerUp instead of Drag for the
            // last sample. Only integrate a real release, never a canceled touch.
            if (look != null && eventData.delta.sqrMagnitude > 0f)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var sample = Input.GetTouch(i);
                    if (sample.fingerId != eventData.pointerId) continue;
                    if (sample.phase == TouchPhase.Ended) OnDrag(eventData);
                    break;
                }
            }
            if (!activePointers.Remove(eventData.pointerId)) return;
            look?.End(eventData.pointerId);
            if (activePointers.Count == 0)
            {
                transform.localScale = Vector3.one;
                if(onConfirmedUp!=null || onCanceled!=null)
                {
                    bool canceled=false;
                    for(int i=0;i<Input.touchCount;i++)
                    {
                        var touch=Input.GetTouch(i);
                        if(touch.fingerId==eventData.pointerId && touch.phase==TouchPhase.Canceled)
                        { canceled=true; break; }
                    }
                    if(canceled) onCanceled?.Invoke();
                    else onConfirmedUp?.Invoke();
                }
                onUp?.Invoke();
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            int id = eventData.pointerId;
            if (!activePointers.Contains(id) || onDrag == null) return;
            if (look == null) { onDrag(eventData.delta); return; } // HUD layout editor
            if (Time.timeScale <= 0f) { look.End(id); return; }
            if (look.Move(id, eventData.position.x, eventData.position.y, Screen.width, Screen.height,
                    out float x, out float y)) onDrag(new Vector2(x, y));
        }

        // Changing input contexts must not turn a cancelled map tap into a click.
        internal void CancelForMenu() { if (activePointers.Count > 0) ReleaseAllPointers(false); }

        void ReleaseAllPointers(bool deliverUp = true)
        {
            bool wasPressed = activePointers.Count > 0;
            if (look != null) foreach (int id in activePointers) look.End(id);
            activePointers.Clear();
            transform.localScale = Vector3.one;
            if(wasPressed) onCanceled?.Invoke();
            if (wasPressed && deliverUp) onUp?.Invoke();
        }

        public void OnCancel(BaseEventData data) => ReleaseAllPointers();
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
