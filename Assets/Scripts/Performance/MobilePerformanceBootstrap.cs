using UnityEngine;

namespace WarZone
{
    /// <summary>
    /// Applies a conservative mobile frame-rate policy before the first scene loads.
    /// It does not change visual quality, gameplay logic, or existing scene objects.
    /// </summary>
    public sealed class MobilePerformanceBootstrap : MonoBehaviour
    {
        const int StandardFrameRate = 60;
        const int LowEndFrameRate = 30;
        static MobilePerformanceBootstrap instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize()
        {
            if (instance != null) return;

            var host = new GameObject("MobilePerformanceBootstrap");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<MobilePerformanceBootstrap>();
            instance.ApplyFrameRatePolicy();
        }

        void ApplyFrameRatePolicy()
        {
#if UNITY_ANDROID || UNITY_IOS
            // Mobile devices control refresh pacing through targetFrameRate.
            QualitySettings.vSyncCount = 0;

            int memoryMb = SystemInfo.systemMemorySize;
            int cpuCount = SystemInfo.processorCount;

            bool lowEndDevice =
                (memoryMb > 0 && memoryMb <= 3072) ||
                (cpuCount > 0 && cpuCount <= 4);

            Application.targetFrameRate =
                lowEndDevice ? LowEndFrameRate : StandardFrameRate;
#else
            // Keep editor/desktop behavior unchanged.
            Application.targetFrameRate = -1;
#endif
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused)
                ApplyFrameRatePolicy();
        }
    }
}
