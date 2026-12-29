using UnityEngine;

namespace WarZone
{
    // Keep original materials on low tiers and when the URP pass is unavailable.
    [DefaultExecutionOrder(560)]
    internal sealed class WaterSurface : MonoBehaviour
    {
        MeshRenderer surface;
        Material original,reflection;
        bool rich, samples;

        internal void Bind(MeshRenderer target,Material source,Color tint, bool channel = false)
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
            reflection.SetFloat("_Channel",channel ? 1f : 0f);
            if (source.mainTexture) reflection.mainTexture=source.mainTexture;
        }

        void LateUpdate()
        {
            if (!surface || !original || !reflection) return;
            bool desired=AdaptiveGraphics.ActiveQuality>=1 && !Gfx.Unlit;
            bool scene = desired && ShoreView.Sampling;
            if (scene != samples)
            {
                samples = scene;
                reflection.renderQueue = scene ? 2501 : 2000;
                if (scene) reflection.EnableKeyword("WZ_WATER_SCENE");
                else reflection.DisableKeyword("WZ_WATER_SCENE");
            }
            if (desired!=rich)
            {
                rich=desired;
                surface.sharedMaterial=rich ? reflection : original;
            }
        }
        void OnDisable()
        {
            if (rich && surface) surface.sharedMaterial=original;
            rich=false;
        }
        void OnDestroy() { if (reflection) Destroy(reflection); }
    }
}
