using System;
namespace WarZone
{
    internal struct TrainSpring
    {
        internal float angle, speed;
        internal void Step(float dt, float target)
        {
            if (dt <= 0) return;
            if (dt > .12f) { this = default; return; }
            int count = (int)Math.Ceiling(dt*120);
            float h = dt/count;
            for (int i=0;i<count;i++)
            {
                speed += ((target-angle)*86f-speed*15f)*h;
                angle += speed*h;
                // Only bend outwards, away from the legs.
                if (angle < 0 || angle > 12) { angle = Math.Clamp(angle,0,12); speed = 0; }
            }
        }
    }
}
