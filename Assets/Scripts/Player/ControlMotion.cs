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

    // A generic repeat-button contact for the mobile game HUD. Each control
    // owns the finger that began inside it; other touches never steal ownership.
    internal struct HudHoldContact
    {
        int owner, width, height;
        bool held, seen;
        internal bool Active => held;

        internal void BeginFrame(int w, int h)
        {
            if (held && (width!=w || height!=h)) Reset();
            width=w; height=h; seen=false;
        }

        internal void Sample(int id,bool began,bool active,bool inside)
        {
            if (!held && began && active && inside) { held=true; owner=id; }
            if (!held || owner!=id) return;
            if (!active || !inside) { Reset(); return; }
            seen=true;
        }

        internal bool EndFrame()
        {
            if (!seen) Reset();
            return held;
        }

        internal void Reset() { held=false; seen=false; }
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

    // Presentation clock for the fictional passenger cabin. No network or gameplay
    // timing changes: display advances continuously while the authoritative clock
    // can be corrected by the transport. Freeze during the waiting-room phase.
    internal static class CabinViewClock
    {
        internal static float Advance(float current, float authoritative, float dt, bool waiting)
        {
            if (waiting || dt <= 0f) return current;
            float predicted = current + dt;
            float error = authoritative - predicted;
            // A resumed client may have missed several seconds; do not spend the
            // remainder of the route far behind its authoritative location.
            if (error > .65f) return authoritative;
            float adjustment = error * (1f - (float)Math.Exp(-4f * dt));
            return predicted + Math.Max(-.35f * dt, Math.Min(.35f * dt, adjustment));
        }
    }

    // Centered decorative texture box, independent of touch input and gameplay.
    internal static class CameraArtLayout
    {
        internal const float Fraction = .84f;
        internal static void Size(float width, float height, float aspect, out float w, out float h)
        {
            if (width <= 0f || height <= 0f || aspect <= 0f)
            { w=h=0f; return; }
            w = Math.Min(width * Fraction, height * Fraction * aspect);
            h = w / aspect;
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
