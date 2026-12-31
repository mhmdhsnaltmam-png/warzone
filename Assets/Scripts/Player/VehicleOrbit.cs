using UnityEngine;

namespace WarZone
{
    // Look-pad input is independent of steering, jet pitch and weapon direction.
    internal struct VehicleOrbit
    {
        float x, y, targetX, targetY, hold;

        internal void Drag(float dx, float dy)
        {
            targetX += dx;
            targetY = Mathf.Clamp(targetY + dy, -13f, 42f);
            hold = 1.3f;
        }

        internal Quaternion Step(float dt, bool recenter = true)
        {
            if (!recenter)
            {
                // Direct displacement from the look surface; without a return timer
                // the presentation does not unexpectedly rotate after touch release.
                x=targetX; y=targetY;
                return Quaternion.Euler(y,x,0f);
            }
            if (hold > 0f)
            {
                hold -= dt;
                if (hold <= 0f)
                {
                    x = -Mathf.DeltaAngle(x, 0f);
                    targetX = targetY = 0f;
                }
            }
            float k = 1f - Mathf.Exp(-(hold > 0f ? 24f : 5f) * dt);
            x = Mathf.Lerp(x, targetX, k);
            y = Mathf.Lerp(y, targetY, k);
            return Quaternion.Euler(y, x, 0f);
        }
    }
}
