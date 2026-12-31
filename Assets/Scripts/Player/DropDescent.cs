using UnityEngine;

namespace WarZone
{
    // Integrate gravity until the terminal rate is reached, then advance at
    // that rate for the rest of the frame. No extra gravity after the cap.
    internal static class DropDescent
    {
        internal static float Step(ref float velocity, float acceleration, float cap, float dt)
        {
            if(dt<=0f) return 0f;
            velocity=Mathf.Max(velocity,cap);
            if(acceleration>=0f) { float d=velocity*dt+.5f*acceleration*dt*dt; velocity+=acceleration*dt; return d; }
            float ramp=Mathf.Clamp((cap-velocity)/acceleration,0f,dt);
            float displacement=velocity*ramp+.5f*acceleration*ramp*ramp;
            velocity=Mathf.Max(cap,velocity+acceleration*ramp);
            return displacement+velocity*(dt-ramp);
        }
        internal static float Cap(float deploy,float clearance)
        {
            float descent=Mathf.Lerp(3.8f,12.5f,Mathf.InverseLerp(12f,75f,clearance));
            return Mathf.SmoothStep(-34f,-descent,Mathf.Clamp01(deploy));
        }
    }
}
