using System;

namespace WarZone
{
    // A late callback followed by a short callback should not strand a device
    // at the lowest tier. Lost throughput still cancels a recovery immediately.
    internal static class FrameBudget
    {
        internal static bool Pressure(int thermal,float memorySeconds) =>
            thermal >= 3 || memorySeconds > 0f;

        internal static bool Slow(float rate, int target, int late, int total) =>
            rate < target - 8f || (late * 8 >= total && rate < target * .95f);

        internal static float Recovery(float credit, float seconds, float rate,
            int target, int late, int total)
        {
            if (rate < target * .95f || late * 8 >= total) return 0f;
            if (late * 25 <= total && rate > target - 3f) return credit + seconds;
            return Math.Max(0f, credit - seconds * .5f);
        }

        internal static int Resolve(int hz, int selection, int ceiling)
        {
            int limit = selection == 30 || selection == 60 ? selection :
                ceiling >= 3 ? 60 : ceiling == 2 ? 45 : 30;
            if (hz <= 0) return limit == 45 ? 30 : limit;
            return Math.Max(1, hz / Math.Max(1, (hz + limit - 1) / limit));
        }
    }
}
