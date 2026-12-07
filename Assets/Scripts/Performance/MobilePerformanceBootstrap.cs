using UnityEngine;

namespace WarZone
{
    /// <summary>
    /// Runtime adaptive quality controller for mobile.
    /// The player's saved quality and FPS preferences remain the targets;
    /// this controller temporarily lowers visual cost when frame pacing drops.
    /// </summary>
    public sealed class MobilePerformanceBootstrap : MonoBehaviour
    {
        static MobilePerformanceBootstrap instance;

        float sampleClock;
        float smoothedDelta;
        float slowClock;
        float recoveryClock;
        int appliedTier = -1;
        bool mobile;

        static readonly float[] ShadowDistances = { 18f, 30f, 48f, 72f };
        static readonly float[] ResolutionScales = { .65f, .75f, .88f, 1f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            if (instance != null) return;
            var host = new GameObject("MobilePerformanceBootstrap");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<MobilePerformanceBootstrap>();
        }

        void Awake()
        {
            mobile = Application.isMobilePlatform;
            QualitySettings.vSyncCount = 0;
            if (!mobile) return;

            // Start the new adaptive system at high quality once; later player choices are respected.
            if (!PlayerPrefs.HasKey("adaptive_quality_initialized"))
            {
                PlayerPrefs.SetInt("q", 2);
                PlayerPrefs.SetInt("adaptive_quality_initialized", 1);
                PlayerPrefs.Save();
            }

            int target = PlayerPrefs.GetInt("fps", 30);
            Application.targetFrameRate = target == 60 ? 60 : 30;
            ApplyTier(BaseTier);
        }

        int BaseTier => Mathf.Clamp(PlayerPrefs.GetInt("q", 2), 0, 3);

        void Update()
        {
            if (!mobile || Time.timeScale <= 0f) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > .5f) return;

            // Immediately respect a lower quality level selected in the settings menu.
            if (appliedTier > BaseTier) ApplyTier(BaseTier);

            smoothedDelta = smoothedDelta <= 0f
                ? dt
                : Mathf.Lerp(smoothedDelta, dt, .08f);

            sampleClock += dt;
            if (sampleClock < 1f) return;
            sampleClock = 0f;

            float fps = 1f / Mathf.Max(.001f, smoothedDelta);
            int targetFps = PlayerPrefs.GetInt("fps", 30) == 60 ? 60 : 30;
            float lowThreshold = targetFps == 60 ? 43f : 24f;
            float recoveryThreshold = targetFps == 60 ? 51f : 28f;

            if (fps < lowThreshold)
            {
                slowClock += 1f;
                recoveryClock = 0f;
                if (slowClock >= 3f && appliedTier > 0)
                {
                    ApplyTier(appliedTier - 1);
                    slowClock = 0f;
                }
            }
            else if (fps > recoveryThreshold)
            {
                recoveryClock += 1f;
                slowClock = 0f;
                if (recoveryClock >= 12f && appliedTier < BaseTier)
                {
                    ApplyTier(appliedTier + 1);
                    recoveryClock = 0f;
                }
            }
            else
            {
                slowClock = 0f;
                recoveryClock = 0f;
            }
        }

        void ApplyTier(int tier)
        {
            tier = Mathf.Clamp(tier, 0, BaseTier);
            if (appliedTier == tier) return;
            appliedTier = tier;

            int qualityCount = QualitySettings.names == null ? 0 : QualitySettings.names.Length;
            if (qualityCount > 0)
            {
                int qualityIndex = Mathf.RoundToInt(tier / 3f * (qualityCount - 1));
                QualitySettings.SetQualityLevel(qualityIndex, true);
            }

            QualitySettings.shadowDistance = ShadowDistances[tier];
            QualitySettings.shadows = tier == 0
                ? ShadowQuality.Disable
                : tier == 1 ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.pixelLightCount = tier == 0 ? 0 : tier == 1 ? 1 : 2;
            QualitySettings.antiAliasing = tier >= 2 ? 2 : 0;

#if UNITY_ANDROID
            QualitySettings.resolutionScalingFixedDPIFactor = ResolutionScales[tier];
#endif
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused)
            {
                smoothedDelta = 0f;
                sampleClock = slowClock = recoveryClock = 0f;
                ApplyTier(BaseTier);
                int target = PlayerPrefs.GetInt("fps", 30);
                Application.targetFrameRate = target == 60 ? 60 : 30;
            }
        }
    }
}