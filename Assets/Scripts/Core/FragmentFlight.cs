using UnityEngine;

namespace WarZone
{
    // Visual fragments only. Sample the same trajectory backwards for restoration.
    internal sealed class FragmentFlight
    {
        const float Step = 1f / 24f;
        const int Last = 84;
        readonly Vector3[] positions = new Vector3[Last + 1];
        readonly float[] spins = new float[Last + 1];
        readonly float radius;
        readonly Vector3 axis;
        readonly float delay;
        Vector3 velocity;
        float angularSpeed, floor;
        int built, impacts;
        bool asleep;

        internal FragmentFlight(Vector3 position, Vector3 impulse, float size, int seed, float wait)
        {
            positions[0] = position;
            velocity = impulse;
            floor = IslandTerrainStreamer.MeshHeight(position.x,position.z);
            radius = Mathf.Clamp(size, .09f, .65f);
            delay = wait;
            axis = new Vector3(Mathf.Sin(seed*1.7f),.37f,Mathf.Cos(seed*1.7f)).normalized;
            angularSpeed = (165f + 17f*(seed%9)) / (1f+radius*2f);
        }

        internal float Sample(float age, bool allowDust, out Vector3 point, out Quaternion turn)
        {
            float frame = Mathf.Clamp((age-delay)/Step,0,Last);
            int next = Mathf.CeilToInt(frame);
            float energy = 0f;
            while (built < next && !asleep)
            {
                float hit = Advance();
                if (allowDust && built == next) energy = hit;
            }
            next = Mathf.Min(next,built);
            int prev = Mathf.Max(next-1,0);
            float blend = Mathf.Clamp01(frame-prev);
            point = Vector3.Lerp(positions[prev],positions[next],blend);
            turn = Quaternion.AngleAxis(Mathf.Lerp(spins[prev],spins[next],blend),axis);
            return energy;
        }

        float Advance()
        {
            Vector3 p = positions[built];
            Vector3 delta = velocity * Step + Physics.gravity * (.5f*Step*Step);
            velocity += Physics.gravity * Step;
            Vector3 next = p+delta;
            float energy = 0f;
            float length = delta.magnitude;
            if (length > .0001f && Physics.SphereCast(p,radius,delta/length,out var hit,length,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                next = p + delta/length * Mathf.Max(0f,hit.distance-.01f);
                energy = Bounce(hit.normal);
            }
            else if (velocity.y < 0f)
            {
                // Also cover streamed terrain without a loaded collider.
                if (next.y < floor+radius+.45f || (built & 7)==0)
                    floor = IslandTerrainStreamer.MeshHeight(next.x,next.z);
                if (next.y <= floor+radius)
                {
                    next.y = floor+radius;
                    energy = Bounce(Vector3.up);
                }
            }
            positions[built+1] = next;
            spins[built+1] = spins[built] + angularSpeed * Step;
            built++;
            return energy;
        }

        float Bounce(Vector3 normal)
        {
            float speed = Mathf.Max(0f,-Vector3.Dot(velocity,normal));
            velocity = Vector3.ProjectOnPlane(velocity,normal)*.58f + normal*(speed*.29f);
            angularSpeed *= .53f;
            if (normal.y > .48f && (++impacts >= 4 || velocity.sqrMagnitude < .8f)) asleep = true;
            return speed;
        }
    }
}
