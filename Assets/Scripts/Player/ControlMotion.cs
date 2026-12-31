using System;

namespace WarZone
{
    // One owner for the look area, ADS button and right trigger on this HUD.
    // A resting fire thumb reserves no drag once a dedicated look touch begins.
    internal sealed class LookGesture
    {
        const int None = int.MinValue;
        int owner = None;
        float lastX, lastY, threshold;
        int startWidth, startHeight;
        // Same fraction of the viewport produces the same angle. Preserve the
        // old 200 degrees per height at the 2200 x 1000 reference viewport.
        internal const float ReferenceWidth = 2200f, ReferenceHeight = 1000f;

        internal void Begin(int id, float x, float y, float slop, int width, int height)
        {
            if (owner != None && !(threshold > 0f && slop == 0f)) return;
            owner = id;
            lastX = x;
            lastY = y;
            threshold = slop;
            startWidth = width;
            startHeight = height;
        }

        internal bool Move(int id, float x, float y, int width, int height, out float dx, out float dy)
        {
            dx = dy = 0f;
            if (owner != id || id == None) return false;
            if (width != startWidth || height != startHeight || !(x >= 0f && y >= 0f && x < width && y < height))
            {
                Cancel();
                return false;
            }
            float a = x - lastX, b = y - lastY;
            if (threshold > 0f)
            {
                // Accumulate displacement from press, never subtract a threshold per event.
                float u = a * ReferenceWidth / width, v = b * ReferenceHeight / height;
                float length = (float)Math.Sqrt(u * u + v * v);
                if (length <= threshold) return false;
                float gain = 1f - threshold / length;
                a *= gain;
                b *= gain;
                threshold = 0f;
            }
            lastX = x;
            lastY = y;
            dx = a;
            dy = b;
            return a != 0f || b != 0f;
        }

        internal void End(int id) { if (owner == id) Cancel(); }
        internal void Cancel() { owner = None; threshold = 0f; }
    }

    internal static class GaitBlend
    {
        // Fade the locomotion tree promptly when travel actually stops.
        // Apply the same continuous decay on both local and network actors.
        internal static float Release(float previous,float target,float dt)
        {
            float rate = target == 0f ? 38f : 23f;
            float residual = (previous-target)*(float)Math.Exp(-rate*dt);
            return target == 0f && residual < .01f ? 0f : target + residual;
        }
    }

    // Only the obstruction limit is damped. Lens, shoulder and posture transitions
    // already have their own time functions and should not get a second filter.
    internal struct CameraBoom
    {
        float limit, hold;
        bool constrained;

        internal float Resolve(float requested, float clear, float dt)
        {
            clear = Math.Max(0f, Math.Min(clear, requested));
            bool obstructed = clear + .001f < requested;
            if (!constrained && !obstructed) return clear;
            if (obstructed && (!constrained || clear < limit))
            {
                constrained = true;
                limit = clear;
                hold = .065f;
            }
            else
            {
                float elapsed = Math.Max(0f, dt - hold);
                hold = Math.Max(0f, hold - dt);
                if (clear > limit)
                    limit += Math.Min(6f * elapsed, (clear - limit) * (1f - (float)Math.Exp(-8f * elapsed)));
                if (!obstructed && hold == 0f && limit >= requested - .001f)
                {
                    constrained = false;
                    return clear;
                }
            }
            return Math.Min(clear, limit);
        }
    }
}
