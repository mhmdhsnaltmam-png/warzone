using UnityEngine;

namespace WarZone
{
    /// تخفيض تلقائي تدريجي للجودة عند هبوط الأداء، مع استعادة الجودة بعد استقرار الإطارات.
    /// لا يغيّر اختيار الجودة المحفوظ في PlayerPrefs ولا معدل الإطارات الذي اختاره اللاعب.
    public sealed class MobileQualityAdaptive : MonoBehaviour
    {
        const float SampleInterval = 1f;
        int preferredQuality;
        int activeQuality;
        float sampleTime;
        float lowTime;
        float highTime;
        float fpsAverage = 60f;
        bool initialized;

        void Awake()
        {
            preferredQuality = Mathf.Clamp(PlayerPrefs.GetInt("q", 2), 0, 3);
            activeQuality = preferredQuality;
            Apply(activeQuality);
            initialized = true;
        }

        void Update()
        {
            if (!initialized || Time.unscaledDeltaTime <= 0f) return;

            float instant = 1f / Mathf.Max(Time.unscaledDeltaTime, .001f);
            fpsAverage = Mathf.Lerp(fpsAverage, instant, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2f));
            sampleTime += Time.unscaledDeltaTime;
            if (sampleTime < SampleInterval) return;
            sampleTime = 0f;

            int targetFps = PlayerPrefs.GetInt("fps", 60);
            float lowLimit = targetFps >= 60 ? 42f : 24f;
            float highLimit = targetFps >= 60 ? 54f : 29f;

            if (fpsAverage < lowLimit)
            {
                lowTime += 1f;
                highTime = 0f;
            }
            else if (fpsAverage > highLimit)
            {
                highTime += 1f;
                lowTime = 0f;
            }
            else
            {
                lowTime = Mathf.Max(0f, lowTime - .5f);
                highTime = 0f;
            }

            if (lowTime >= 4f && activeQuality > 0)
            {
                activeQuality--;
                lowTime = 0f;
                Apply(activeQuality);
            }
            else if (highTime >= 12f && activeQuality < preferredQuality)
            {
                activeQuality++;
                highTime = 0f;
                Apply(activeQuality);
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused) ResetSampling();
        }

        public void SetPreferredQuality(int quality)
        {
            preferredQuality = Mathf.Clamp(quality, 0, 3);
            activeQuality = preferredQuality;
            PlayerPrefs.SetInt("q", preferredQuality);
            PlayerPrefs.Save();
            ResetSampling();
            Apply(activeQuality);
        }

        void ResetSampling()
        {
            fpsAverage = Mathf.Max(1f, Application.targetFrameRate > 0 ? Application.targetFrameRate : 60);
            sampleTime = lowTime = highTime = 0f;
        }

        static void Apply(int quality)
        {
            quality = Mathf.Clamp(quality, 0, 3);
            int count = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            if (count > 0)
                QualitySettings.SetQualityLevel(Mathf.RoundToInt(quality / 3f * (count - 1)), true);

            QualitySettings.shadowDistance = new[] { 25f, 45f, 80f, 120f }[quality];
            QualitySettings.shadows = quality == 0 ? ShadowQuality.Disable :
                quality == 1 ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.pixelLightCount = quality == 0 ? 0 : quality == 1 ? 1 : 2;
            QualitySettings.antiAliasing = quality >= 2 ? 2 : 0;
            if (Application.platform == RuntimePlatform.Android)
                QualitySettings.resolutionScalingFixedDPIFactor = new[] { .65f, .8f, .9f, 1f }[quality];
        }
    }
}
