using UnityEngine;

namespace WarZone
{
    // Only opacity changes. Input, layout, and panel ownership stay with GameUI.
    internal sealed class PanelReveal : MonoBehaviour
    {
        CanvasGroup group;
        float progress;
        bool initial;
        internal static void Attach(GameObject panel,bool startup=false)
        {
            if (!panel || panel.TryGetComponent<CanvasGroup>(out _)) return;
            var group=panel.AddComponent<CanvasGroup>();
            var reveal=panel.AddComponent<PanelReveal>();
            reveal.group=group;
            reveal.initial=startup;
            if (panel.activeInHierarchy) reveal.Begin();
        }

        void OnEnable() { if (group) Begin(); }
        void Begin()
        {
            progress=0;
            group.alpha=0;
            if (!initial) Sfx.Play2D("open",.24f);
        }
        void Update()
        {
            if (progress>=1f || !group) return;
            progress=Mathf.Min(1f,progress+Time.unscaledDeltaTime*(initial ? 3f : 7f));
            group.alpha=Mathf.SmoothStep(0,1,progress);
        }
        void OnDisable() { if (group) group.alpha=1f; }
    }
}
