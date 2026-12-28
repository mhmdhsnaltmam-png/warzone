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
        internal float Pace { get; private set; }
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

        internal void Tick(float dt, bool grounded, bool parachute, float speed)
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
            float flight = parachute ? 1f : Mathf.SmoothStep(0f, .44f, Mathf.InverseLerp(.08f, .57f, airTime));
            Flight = Mathf.Lerp(Flight, flight, 1f - Mathf.Exp(-(grounded ? 6f : 4f) * dt));
            Pace = Mathf.Lerp(Pace, grounded ? Mathf.InverseLerp(.8f, 6.6f, speed) : 0f, 1f - Mathf.Exp(-7f * dt));
        }
    }
}
