using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarZone
{
    // Rent the scene copies only for nearby Ultra water. Restore camera overrides on exit.
    [DefaultExecutionOrder(550)]
    internal sealed class ShoreView : MonoBehaviour
    {
        static readonly int BlendId = Shader.PropertyToID("_WZShoreBlend");
        Camera lens;
        UniversalAdditionalCameraData data;
        CameraOverrideOption color, depth;
        bool previousMSAA, needsSingleSample, near, active, borrowedAA, previousPost;
        AntialiasingMode previousAA;
        float nextCheck, blend;

        internal static bool Sampling { get; private set; }

        internal void Bind(Camera view)
        {
            if (!view || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset) ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth) || AdaptiveGraphics.HardwareCeiling < 3)
            { enabled = false; return; }
            lens = view;
            data = view.GetUniversalAdditionalCameraData();
            needsSingleSample = SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLES3;
        }

        internal static bool InRange(float altitude, float radiusSq, float bankDistance, bool wasNear)
        {
            float reach = wasNear ? 76f : 54f;
            float coast = 1880f - reach;
            return altitude > River.Ocean && altitude < (wasNear ? 42f : 32f) &&
                (radiusSq > coast * coast || bankDistance <= reach);
        }

        void LateUpdate()
        {
            if (!lens || !data || AdaptiveGraphics.ActiveQuality < 3 || Gfx.Unlit)
            {
                if (active) Release();
                return;
            }
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + .2f;
                Vector3 p = lens.transform.position;
                // Retain a small angular margin so a level camera does not toggle the pass.
                float slope = Mathf.Sin(.5f * lens.fieldOfView * Mathf.Deg2Rad);
                bool visible = lens.transform.forward.y < slope + (near ? .08f : 0f);
                near = AdaptiveGraphics.ShoreBudget && visible &&
                    InRange(p.y, p.x*p.x + p.z*p.z, River.Distance(p.x,p.z), near);
            }
            if (near && !active)
            {
                color = data.requiresColorOption;
                depth = data.requiresDepthOption;
                previousMSAA = lens.allowMSAA;
                // URP 14 cannot resolve multisampled GLES depth. Avoid a second draw of every opaque.
                if (needsSingleSample)
                {
                    lens.allowMSAA = false;
                    // Preserve edge filtering during the GLES depth-copy pass.
                    borrowedAA = previousMSAA && data.antialiasing == AntialiasingMode.None;
                    if (borrowedAA)
                    {
                        previousPost = data.renderPostProcessing;
                        previousAA = data.antialiasing;
                        data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        data.renderPostProcessing = true;
                    }
                }
                data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.On;
                active = Sampling = true;
            }
            if (!active) return;
            float next = Mathf.MoveTowards(blend, near ? 1f : 0f, 3f * Time.unscaledDeltaTime);
            if (next != blend) Shader.SetGlobalFloat(BlendId, blend = next);
            if (!near && blend <= 0f) Release();
        }

        void OnDisable() { if (active) Release(); }

        void Release()
        {
            if (data) { data.requiresColorOption = color; data.requiresDepthOption = depth; }
            if (lens && needsSingleSample) lens.allowMSAA = previousMSAA;
            if (borrowedAA && data)
            {
                data.renderPostProcessing = previousPost;
                data.antialiasing = previousAA;
            }
            borrowedAA = false;
            active = Sampling = near = false;
            blend = nextCheck = 0f;
            Shader.SetGlobalFloat(BlendId, 0f);
        }
    }
}
