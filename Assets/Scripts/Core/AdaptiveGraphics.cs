using UnityEngine;

namespace WarZone
{
    /// Adaptive mobile graphics: selects a safe starting profile and scales quality
    /// when sustained frame-time drops are detected.
    public class AdaptiveGraphics : MonoBehaviour
    {
        static AdaptiveGraphics instance;

        Light sun;
        static readonly int DetailId = Shader.PropertyToID("_WZDetail");
        int profileCount;
        int hardwareCeiling = 2;
        int requestedQuality = 3;
        int activeQuality = 2;
        int targetFps = 30;
        float fpsAverage;
        float sampleClock;
        int frames, lateFrames;
        float recoveryClock;
        int slowSamples;
        int refreshHz;
        float refreshClock;
        bool constrained;
        // Shed the expensive shore copies before changing resolution, shadows and forest together.
        internal static bool ShoreBudget => instance != null && !instance.constrained;

        public static int ActiveQuality => instance != null ? instance.activeQuality : 1;
        public static int TargetFps => instance != null ? instance.targetFps : Application.targetFrameRate;
        public static int HardwareCeiling => instance != null ? instance.hardwareCeiling : 1;
        public static int RequestedQuality => instance != null ? instance.requestedQuality : 1;
        // Keep a short near field when the adaptive controller sheds distant detail.
        // A manual Low/Medium request still uses the original profile.
        internal static bool KeepNearDetail => RequestedQuality >= 2 && HardwareCeiling >= 2;
        internal static bool CastNearTreeShadows => ActiveQuality >= 2 || KeepNearDetail;
        public static int AverageFps => instance != null ? Mathf.RoundToInt(instance.fpsAverage) : 0;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            profileCount = QualitySettings.names?.Length ?? 0;

            // One-time migration: honour the newly approved high-quality adaptive default.
            if (PlayerPrefs.GetInt("adaptive_graphics_v1", 0) == 0)
            {
                PlayerPrefs.SetInt("q", 3);
                PlayerPrefs.SetInt("fps", 0);
                PlayerPrefs.SetInt("adaptive_graphics_v1", 1);
                PlayerPrefs.Save();
            }

            requestedQuality = Mathf.Clamp(PlayerPrefs.GetInt("q", 3), 0, 3);
            hardwareCeiling = DetectHardwareCeiling();
            activeQuality = Mathf.Min(requestedQuality, hardwareCeiling);

            int savedFps = PlayerPrefs.GetInt("fps", 0);
            refreshHz = RefreshHz;
            targetFps = ResolveTarget(savedFps, hardwareCeiling);

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFps;
            ApplyProfile(activeQuality);
            fpsAverage = targetFps;
        }

        static int DetectHardwareCeiling()
        {
            int ram = SystemInfo.systemMemorySize;
            int cpu = SystemInfo.processorCount;
            int gpu = SystemInfo.graphicsMemorySize;

            // Android can report zero dedicated VRAM on shared-memory GPUs.
            // Only recognize a known chipset; keep unknown devices balanced.
            bool shared740 = gpu == 0 && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 &&
                IsAdreno740(SystemInfo.graphicsDeviceName);
            bool strong = ram >= 6000 && cpu >= 8 && (gpu >= 1024 || shared740);
            if (strong) return 3;

            bool balanced = ram >= 4000 && cpu >= 6 && (gpu >= 512 || gpu == 0);
            if (balanced) return 2;

            return 1;
        }

        static bool IsAdreno740(string gpu)
        {
            return !string.IsNullOrEmpty(gpu) &&
                gpu.IndexOf("Adreno", System.StringComparison.OrdinalIgnoreCase) >= 0 && gpu.Contains("740");
        }

        static int RecommendedFps(int ceiling)
        {
            if (ceiling >= 3) return 60;
            if (ceiling == 2) return 45;
            return 30;
        }

        internal static int RefreshHz => Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);

        internal static bool Supports(int hz, int fps)
        {
            return fps > 0 && (hz <= 0 || hz % fps == 0);
        }

        static int ResolveTarget(int selection, int ceiling)
        {
            int hz = RefreshHz;
            if ((selection == 30 || selection == 60) && Supports(hz, selection)) return selection;
            // Android rounds unsupported rates down. Use the same budget for adaptive quality.
            int limit = RecommendedFps(ceiling);
            if (hz <= 0) return limit == 45 ? 30 : limit;
            int divisor = Mathf.Max(1, Mathf.CeilToInt(hz / (float)limit));
            return Mathf.Max(1, hz / divisor);
        }

        public static void SetUserQuality(int quality)
        {
            if (instance == null) return;
            instance.requestedQuality = Mathf.Clamp(quality, 0, 3);
            instance.downgrades = 0;
            instance.constrained = false;
            instance.activeQuality = Mathf.Min(instance.requestedQuality, instance.hardwareCeiling);
            instance.slowSamples = instance.frames = instance.lateFrames = 0;
            instance.sampleClock = 0f;
            instance.recoveryClock = 0f;
            instance.ApplyProfile(instance.activeQuality);
        }

        public static void SetTargetFps(int fps)
        {
            if (instance == null)
            {
                Application.targetFrameRate = ResolveTarget(fps, 3);
                return;
            }

            instance.refreshHz = RefreshHz;
            instance.targetFps = ResolveTarget(fps, instance.hardwareCeiling);
            Application.targetFrameRate = instance.targetFps;
            instance.fpsAverage = instance.targetFps;
            instance.slowSamples = instance.frames = instance.lateFrames = 0;
            instance.sampleClock = 0f;
            instance.recoveryClock = 0f;
        }

        internal void BindSun(Light directional)
        {
            sun = directional;
            ApplySun(activeQuality);
        }

        void ApplySun(int tier)
        {
            if (!sun) return;
            sun.shadows = tier == 0 && !KeepNearDetail ? LightShadows.None : tier <= 1 ? LightShadows.Hard : LightShadows.Soft;
        }

        void ApplyProfile(int tier)
        {
            tier = Mathf.Clamp(tier, 0, 3);
            ApplySun(tier);
            Shader.SetGlobalFloat(DetailId, tier);
            Shader.SetGlobalFloat("_WZNearDetail", KeepNearDetail ? 1f : 0f);
            int levels = profileCount;
            if (levels > 0)
                QualitySettings.SetQualityLevel(Mathf.RoundToInt(tier / 3f * (levels - 1)), true);

            QualitySettings.shadows = tier == 0 && !KeepNearDetail ? ShadowQuality.Disable :
                tier <= 1 ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.shadowResolution = tier >= 3 ? ShadowResolution.VeryHigh :
                tier == 2 ? ShadowResolution.Medium : ShadowResolution.Low;
            QualitySettings.shadowDistance = tier == 3 ? 100f : tier == 2 ? 65f : tier == 1 ? 35f : 18f;
            QualitySettings.pixelLightCount = tier == 3 ? 4 : tier == 2 ? 2 : tier == 1 ? 1 : 0;
            QualitySettings.antiAliasing = tier >= 3 ? 4 : tier == 2 ? 2 : 0;
            QualitySettings.lodBias = tier == 3 ? 2f : tier == 2 ? 1.35f : tier == 1 ? .9f : .65f;
            QualitySettings.maximumLODLevel = 0; // Keep close geometry at every tier, scale distance via lodBias.

            QualitySettings.anisotropicFiltering = tier >= 2 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
            // Keep texture residency tied to the user/device cap, not transient FPS fluctuations.
            int textureTier = Mathf.Min(requestedQuality,hardwareCeiling);
            int skip = textureTier==0 ? 2 : textureTier==1 ? 1 : 0;
            if (QualitySettings.globalTextureMipmapLimit!=skip) QualitySettings.globalTextureMipmapLimit=skip;

            // URP ignores QualitySettings.antiAliasing; resolution and MSAA live on the pipeline asset.
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.shadowDistance = tier == 0 && !KeepNearDetail ? 0f : QualitySettings.shadowDistance;
                urp.shadowCascadeCount = tier >= 2 ? 2 : 1;
                // Keep Ultra at native resolution. Avoid stacking supersampling on top of 4x MSAA.
                urp.renderScale = tier >= 3 ? 1f : tier == 2 ? .95f : tier == 1 ? .90f : .8f;
                urp.useSRPBatcher = true;
                urp.msaaSampleCount = tier >= 3 ? 4 : tier == 2 ? 2 : 1;
            }

            if (Application.platform == RuntimePlatform.Android)
                QualitySettings.resolutionScalingFixedDPIFactor =
                    urp != null ? 1f : tier >= 2 ? 1f : tier == 1 ? .85f : .75f;
        }

        int downgrades;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Ignore pause/resume and loading hitches; they are not representative gameplay samples.
            if (dt <= .0001f) return;
            if (dt > .5f || Time.timeScale <= 0f || !Application.isFocused)
            {
                // Require consecutive gameplay windows on both sides of a pause.
                sampleClock = recoveryClock = 0f;
                frames = lateFrames = slowSamples = 0;
                return;
            }

            // Re-evaluate the saved choice when Android switches display modes.
            refreshClock += dt;
            if (refreshClock >= 2f)
            {
                refreshClock = 0f;
                if (RefreshHz != refreshHz) SetTargetFps(PlayerPrefs.GetInt("fps", 0));
            }
            frames++;
            // Tolerate timer jitter. A missed refresh on a 60/120 Hz screen exceeds this margin.
            if (dt * targetFps > 1.25f) lateFrames++;
            sampleClock += dt;
            if (sampleClock < 4f) return;
            // Frames per elapsed second avoids bias toward short frames during stutter.
            fpsAverage = frames / sampleClock;
            // A late callback followed by a compensating short frame is different from
            // sustained lost throughput. Avoid collapsing the world LOD on jitter alone.
            bool uneven = lateFrames * 8 >= frames && fpsAverage < targetFps * .95f;
            bool paced = lateFrames * 25 <= frames;
            frames = lateFrames = 0;
            sampleClock = 0f;

            if (fpsAverage < targetFps - 8f || uneven)
            {
                if (!constrained && activeQuality == 3 && ShoreView.Sampling)
                {
                    constrained = true;
                    recoveryClock = 0f;
                    slowSamples = 0;
                    return;
                }
                slowSamples++;
                recoveryClock = 0f;
                if (slowSamples >= 2 && activeQuality > 0)
                {
                    activeQuality--;
                    ApplyProfile(activeQuality);
                    slowSamples = 0;
                    downgrades = Mathf.Min(3, downgrades + 1);
                }
            }
            else
            {
                slowSamples = 0;
                if (paced && fpsAverage > targetFps - 3f)
                {
                    recoveryClock += 4f;
                    if (recoveryClock >= 16f + 8f * downgrades)
                    {
                        if (activeQuality < Mathf.Min(requestedQuality, hardwareCeiling))
                            ApplyProfile(++activeQuality);
                        else constrained = false;
                        downgrades = Mathf.Max(0, downgrades - 1);
                        recoveryClock = 0f;
                    }
                }
                else recoveryClock = 0f;
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused && instance == this) SetTargetFps(PlayerPrefs.GetInt("fps", 0));
        }

        void OnDestroy()
        {
            if (instance != this) return;
            Shader.SetGlobalFloat(DetailId, 0f);
            instance = null;
        }
    }
}
