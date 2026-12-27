using UnityEngine;

namespace WarZone
{
    // One short local light shared by both material shaders. Keep the brighter nearby pulse
    // when several weapons fire at once. No point-light objects, cookies or shadow maps.
    internal static class FlashLighting
    {
        static readonly int Area = Shader.PropertyToID("_WZFlashArea");
        static readonly int Tint = Shader.PropertyToID("_WZFlashTint");
        static float until, duration, priority;
        static Vector4 color;

        internal static void Pulse(Vector3 point, Color tint, float radius, float energy, float seconds)
        {
            if (AdaptiveGraphics.ActiveQuality < 2) return;
            float d2 = Fx.DistanceSquared(point);
            if (d2 > 36f*36f) return;
            float now = Time.time;
            float score = energy * radius / (1f + d2);
            if (now < until && priority*(until-now)/duration > score) return;
            priority = score;
            duration = seconds;
            until = now + seconds;
            color = new Vector4(tint.r*energy,tint.g*energy,tint.b*energy,1);
            Shader.SetGlobalVector(Area,new Vector4(point.x,point.y,point.z,1f/(radius*radius)));
            Shader.SetGlobalVector(Tint,color);
        }

        internal static void Tick()
        {
            if (duration <= 0) return;
            float remaining = (until - Time.time)/duration;
            if (remaining <= 0) { Clear(); return; }
            Shader.SetGlobalVector(Tint,color*(remaining*remaining));
        }

        internal static void Clear()
        {
            until = duration = priority = 0;
            Shader.SetGlobalVector(Tint,Vector4.zero);
        }
    }
}
