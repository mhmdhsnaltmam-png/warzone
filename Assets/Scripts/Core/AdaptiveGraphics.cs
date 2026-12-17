using UnityEngine;
using UnityEngine.Rendering;
using UniversalRenderPipelineAsset = UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;

namespace WarZone
{
    /// Adaptive mobile graphics: selects a safe starting profile and scales quality
    /// when sustained frame-time drops are detected.
    public class AdaptiveGraphics : MonoBehaviour
    {
        static AdaptiveGraphics instance;

        int hardwareCeiling = 2;
        int requestedQuality = 3;
        int activeQuality = 2;
        int targetFps = 30;
        int requestedFps;
        int qualityLevels;
        UniversalRenderPipelineAsset currentAsset;
        int originalSamples;
        float originalDistance;
        float fpsAverage;
        float sampleClock;
        float recoveryClock;
        int slowSamples;

        public static int ActiveQuality => instance != null ? instance.activeQuality : 1;
        public static int TargetFps => instance != null ? instance.targetFps : Application.targetFrameRate;
        public static int HardwareCeiling => instance != null ? instance.hardwareCeiling : 1;
        public static int RequestedQuality => instance != null ? instance.requestedQuality : 1;
        public static int AverageFps => instance != null ? Mathf.RoundToInt(instance.fpsAverage) : 0;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;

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

            qualityLevels = QualitySettings.names.Length;
            SetTargetFps(PlayerPrefs.GetInt("fps", 0));
            ApplyProfile(activeQuality);
            fpsAverage = targetFps;
        }

        static int DetectHardwareCeiling()
        {
            int ram = SystemInfo.systemMemorySize;
            int cpu = SystemInfo.processorCount;
            int gpu = SystemInfo.graphicsMemorySize;

            // Do not treat an unknown GPU-memory report (0 MB) as proof
            // of a flagship GPU. Unknown devices stay in the balanced tier.
            bool strong = ram >= 6000 && cpu >= 8 && gpu >= 1024;
            if (strong) return 3;

            bool balanced = ram >= 4000 && cpu >= 6 && (gpu >= 512 || gpu == 0);
            if (balanced) return 2;

            return 1;
        }

        static int RecommendedFps(int ceiling)
        {
            if (ceiling >= 3) return 60;
            if (ceiling == 2) return 45;
            return 30;
        }

        public static void SetUserQuality(int quality)
        {
            if (instance == null) return;
            instance.requestedQuality = Mathf.Clamp(quality, 0, 3);
            instance.activeQuality = Mathf.Min(instance.requestedQuality, instance.hardwareCeiling);
            instance.slowSamples = 0;
            instance.recoveryClock = 0f;
            instance.ApplyProfile(instance.activeQuality);
        }

        public static void SetTargetFps(int fps)
        {
            int ceiling = instance != null ? instance.hardwareCeiling : 3;
            int target = ResolveFps(fps, ceiling);
            Application.targetFrameRate = target;
            if (instance == null) return;
            instance.requestedFps = fps;
            instance.targetFps = target;
            instance.fpsAverage = instance.targetFps;
            instance.slowSamples = 0;
            instance.recoveryClock = 0f;
        }

        static int ResolveFps(int request, int ceiling)
        {
            double hz = Screen.currentResolution.refreshRateRatio.value;
            int limit = hz >= 29 && hz < 1000 ? Mathf.RoundToInt((float)hz) : 60;
            int fps = request == 30 || request == 45 || request == 60 || request == 90 || request == 120
                ? request : RecommendedFps(ceiling);
            // Android rounds non-divisor targets down. Match the adaptive budget to the actual cadence.
            if (Application.platform == RuntimePlatform.Android)
            {
                int divisor = Mathf.CeilToInt((float)limit / fps);
                return limit / divisor;
            }
            return Mathf.Min(limit, fps);
        }

        void RestorePipeline()
        {
            if (currentAsset == null) return;
            currentAsset.msaaSampleCount = originalSamples;
            currentAsset.shadowDistance = originalDistance;
            currentAsset = null;
        }

        void ApplyProfile(int tier)
        {
            tier = Mathf.Clamp(tier, 0, 3);
            if (qualityLevels > 0)
                QualitySettings.SetQualityLevel(Mathf.RoundToInt(tier / 3f * (qualityLevels - 1)), true);
            QualitySettings.vSyncCount = 0;
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != currentAsset)
            {
                RestorePipeline();
                currentAsset = asset;
                if (asset != null)
                {
                    originalSamples = asset.msaaSampleCount;
                    originalDistance = asset.shadowDistance;
                }
            }
            float distance = tier == 3 ? 70f : tier == 2 ? 65f : tier == 1 ? 35f : 0f;
            if (asset != null)
            {
                asset.msaaSampleCount = tier >= 2 ? 2 : 1;
                asset.shadowDistance = distance;
            }

            QualitySettings.shadows = tier == 0 ? ShadowQuality.Disable :
                tier == 1 ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.shadowResolution = tier >= 3 ? ShadowResolution.High :
                tier == 2 ? ShadowResolution.Medium : ShadowResolution.Low;
            QualitySettings.shadowDistance = distance;
            QualitySettings.pixelLightCount = tier == 3 ? 4 : tier == 2 ? 2 : tier == 1 ? 1 : 0;
            QualitySettings.antiAliasing = tier >= 2 ? 2 : 0;
            QualitySettings.lodBias = tier == 3 ? 2f : tier == 2 ? 1.35f : tier == 1 ? .9f : .65f;
            QualitySettings.maximumLODLevel = tier == 3 ? 0 : tier == 2 ? 1 : 2;

            if (Application.platform == RuntimePlatform.Android)
                QualitySettings.resolutionScalingFixedDPIFactor =
                    tier == 3 ? 1f : tier == 2 ? .9f : tier == 1 ? .8f : .7f;
        }

        int downgrades;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Ignore pause/resume and loading hitches; they are not representative gameplay samples.
            if (dt <= 0.0001f || dt > .5f) return;

            float currentFps = 1f / dt;
            // Use the same time constant at every supported refresh rate.
            float smoothing = 1f - Mathf.Exp(-5f * dt);
            fpsAverage = Mathf.Lerp(fpsAverage, currentFps, smoothing);
            sampleClock += dt;
            if (sampleClock < 4f) return;
            sampleClock = 0f;

            if (ResolveFps(requestedFps, hardwareCeiling) != targetFps)
            {
                SetTargetFps(requestedFps);
                return;
            }

            if (fpsAverage < targetFps - 8f)
            {
                slowSamples++;
                recoveryClock = 0f;
                if (slowSamples >= 2 && activeQuality > 0)
                {
                    activeQuality--;
                    ApplyProfile(activeQuality);
                    slowSamples = 0;
                    downgrades++;   // كل خفض يطيل مهلة الرفع التالي: يمنع تذبذب الجودة (وتقطّع تبديلها)
                }
            }
            else
            {
                slowSamples = 0;
                if (fpsAverage > targetFps - 3f)
                {
                    recoveryClock += 4f;
                    if (recoveryClock >= 24f + 60f * downgrades && activeQuality < requestedQuality &&
                        activeQuality < hardwareCeiling)
                    {
                        activeQuality++;
                        ApplyProfile(activeQuality);
                        recoveryClock = 0f;
                    }
                }
                else recoveryClock = 0f;
            }
        }

        void OnDestroy()
        {
            if (instance != this) return;
            RestorePipeline();
            instance = null;
        }
    }
}
