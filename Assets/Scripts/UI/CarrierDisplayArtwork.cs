using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    // An ornamental UI texture for the fictional carrier's map screen.
    // All lettering and symbols are part of the supplied static picture:
    // no data feeds, world queries, positioning, input, or control bindings.
    public sealed class CarrierDisplayArtwork : MonoBehaviour
    {
        RawImage picture;
        float elapsed;
        internal static GameObject Create(Transform parent)
        {
            if(!parent)return null;
            var art=Resources.Load<Texture2D>("StationArt/CarrierReference");
            if(!art)return null;
            var rt=new GameObject("CarrierDecorativeArtwork",typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent,false);
            rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;
            rt.offsetMin=rt.offsetMax=Vector2.zero;
            var aspect=rt.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio=(float)art.width/art.height;
            var raw=rt.gameObject.AddComponent<RawImage>();
            raw.texture=art;raw.color=Color.white;raw.raycastTarget=false;
            var pulse=rt.gameObject.AddComponent<CarrierDisplayArtwork>();
            pulse.picture=raw;
            rt.gameObject.SetActive(false);
            return rt.gameObject;
        }
        void OnEnable()
        {
            elapsed=0f;
            if(picture)picture.canvasRenderer.SetAlpha(.96f);
        }
        void Update()
        {
            // Slow ambient glow, independent of every gameplay state.
            if(!picture)return;
            elapsed=Mathf.Repeat(elapsed+Time.unscaledDeltaTime,3f);
            picture.canvasRenderer.SetAlpha(.92f+.08f*Mathf.Cos(elapsed*Mathf.PI*2f/3f));
        }
    }

    public partial class GameUI
    {
        GameObject carrierArtwork;
        void BuildCarrierArtwork()
        {
            if(islandMapPanel)carrierArtwork=CarrierDisplayArtwork.Create(islandMapPanel.transform);
        }
        void SetCarrierArtworkVisible(bool visible)
        {
            if(carrierArtwork && carrierArtwork.activeSelf!=visible) carrierArtwork.SetActive(visible);
        }
    }
}
