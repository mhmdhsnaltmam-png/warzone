using UnityEngine;

namespace WarZone
{
    // Keep original materials on low tiers and when the URP pass is unavailable.
    internal sealed class WaterSurface : MonoBehaviour
    {
        MeshRenderer surface;
        Material original,reflection;
        bool rich;

        internal void Bind(MeshRenderer target,Material source,Color tint)
        {
            surface=target;
            original=source;
            var shader=Resources.Load<Shader>("Shaders/IslandWater");
            if (!shader || !shader.isSupported || !source || !target ||
                !(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset))
            {
                enabled=false;
                return;
            }
            reflection=new Material(shader);
            reflection.color=tint;
            reflection.SetColor("_Horizon",SkyDome.Horizon);
            if (source.mainTexture) reflection.mainTexture=source.mainTexture;
        }

        void LateUpdate()
        {
            bool desired=AdaptiveGraphics.ActiveQuality>=2 && !Gfx.Unlit;
            if (desired!=rich)
            {
                rich=desired;
                surface.sharedMaterial=rich ? reflection : original;
            }
            if (rich && original.mainTexture) reflection.mainTextureOffset=original.mainTextureOffset;
        }
        void OnDisable()
        {
            if (rich && surface) surface.sharedMaterial=original;
            rich=false;
        }
        void OnDestroy() { if (reflection) Destroy(reflection); }
    }
}
