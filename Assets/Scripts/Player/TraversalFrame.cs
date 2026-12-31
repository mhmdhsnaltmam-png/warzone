using UnityEngine;

namespace WarZone
{
    // View offsets only. Actor yaw, ADS and the firing ray remain owned by CameraRig.
    internal struct TraversalFrame
    {
        internal enum Mode { Follow, Front, Panorama }
        Mode mode;
        float orbit, targetOrbit, elevation, targetElevation, airTime;
        internal float Wide { get; private set; }
        internal float Orbit => orbit;
        internal float Elevation => elevation;
        internal float Flight { get; private set; }
        internal float Focus { get; private set; }
        internal bool Viewing => mode != Mode.Follow || Focus > .001f;

        internal void Select(Mode requested, float pitch)
        {
            mode = requested == mode ? Mode.Follow : requested;
            float heading = mode == Mode.Front ? 180f : 0f;
            targetOrbit = orbit + Mathf.DeltaAngle(orbit, heading);
            targetElevation = mode == Mode.Follow ? 0f : (mode == Mode.Front ? 3f : 12f) - pitch;
        }

        internal bool Drag(float x, float y, float pitch)
        {
            if (mode == Mode.Follow) return false;
            targetOrbit += x;
            targetElevation = Mathf.Clamp(targetElevation + y, -60f - pitch, 68f - pitch);
            return true;
        }

        internal void Tick(float dt, bool grounded, bool parachute, float altitude)
        {
            bool free = mode != Mode.Follow;
            float blend = 1f - Mathf.Exp(-dt * (free ? 8f : 11f));
            Focus = Mathf.Lerp(Focus, free ? 1f : 0f, blend);
            Wide = Mathf.Lerp(Wide, mode == Mode.Panorama ? 1f : 0f, blend);
            // Continuous turns, including a swipe of more than 180 degrees between updates.
            orbit = Mathf.Lerp(orbit, targetOrbit, blend);
            elevation = Mathf.Lerp(elevation, targetElevation, blend);
            if (!free && Focus < .001f)
                orbit = elevation = targetOrbit = targetElevation = Focus = Wide = 0f;
            airTime = grounded ? 0f : airTime + dt;
            // Retain shoulder framing for steps and normal jumps. Reveal the horizon on long falls.
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.64f, 1.75f, airTime));
            float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 15f, altitude));
            float flight = parachute ? approach : fall;
            Flight = Mathf.Lerp(Flight, flight, 1f - Mathf.Exp(-(grounded ? 6f : 4f) * dt));
        }
    }
}
