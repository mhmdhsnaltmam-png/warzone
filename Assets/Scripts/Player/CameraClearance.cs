using UnityEngine;

namespace WarZone
{
    // Every placement uses an unobstructed segment from its owner. No overshoot on release.
    internal static class CameraClearance
    {
        internal static float Corner(float near, float aspect, float fov)
        {
            float h = Mathf.Tan(fov * Mathf.Deg2Rad * .5f);
            return near * Mathf.Sqrt(1f + h * h * (1f + aspect * aspect)) + .012f;
        }

        internal static float Reach(Camera lens, Vector3 origin, Vector3 direction,
            float desired, float shell, int mask)
        {
            if (desired < .0001f) return 0f;
            // Some imported window panes have only exterior winding. Scope the
            // Unity 2022 query flag to synchronous camera queries, including the
            // centre ray (a sweep alone can miss the reverse face of a mesh).
            bool previous = Physics.queriesHitBackfaces;
            try
            {
                if (!previous) Physics.queriesHitBackfaces = true;
                return Sweep(lens, origin, direction, desired, shell, mask);
            }
            finally
            {
                if (!previous) Physics.queriesHitBackfaces = false;
            }
        }

        static float Sweep(Camera lens, Vector3 origin, Vector3 direction,
            float desired, float shell, int mask)
        {
            const QueryTriggerInteraction ignore = QueryTriggerInteraction.Ignore;
            float near = Corner(lens.nearClipPlane, lens.aspect, lens.fieldOfView);
            float radius = Mathf.Max(near, shell);
            // SphereCast skips colliders already touching the initial sphere (low lintels,
            // shoulder against a wall). Retry with just the physical near-plane envelope.
            if (Physics.CheckSphere(origin, radius, mask, ignore))
            {
                // Both casts can skip a collider enclosing the starting point.
                // Never release the boom through that surface.
                if (radius <= near || Physics.CheckSphere(origin, near, mask, ignore)) return 0f;
                radius = near;
            }
            if (Physics.Raycast(origin, direction, out var edge, desired + near, mask, ignore))
                desired = Mathf.Min(desired, Mathf.Max(0f, edge.distance - near));
            if (desired <= .0001f) return 0f;
            if (Physics.SphereCast(origin, radius, direction, out var hit, desired, mask, ignore))
                desired = Mathf.Max(0f, hit.distance - .025f);
            return desired;
        }

        internal static Vector3 Offset(Camera lens, Vector3 origin, Vector3 delta, float radius, int mask)
        {
            float length = delta.magnitude;
            if (length < .0001f) return origin;
            Vector3 direction = delta / length;
            return origin + direction * Reach(lens, origin, direction, length, radius, mask);
        }
    }
}
