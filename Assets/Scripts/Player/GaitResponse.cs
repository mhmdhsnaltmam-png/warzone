using UnityEngine;

namespace WarZone
{
    // Presentation only. The controller (or replicated transform) owns all root movement.
    internal struct GaitResponse
    {
        static readonly int Jump = Animator.StringToHash("AirborneJump");
        static readonly int Locomotion = Animator.StringToHash("Base Layer.Locomotion");
        Vector3 previous, heading;
        float speed, turn, tuck, suspension;
        internal float Carry => Mathf.Clamp01(tuck * .48f + suspension * .58f);
        float airborne, impulse, compression, forward, bank;
        bool initialized;
        Contact left, right;
        internal bool InAir => airborne > .06f;

        internal void Sample(Transform actor, Animator anim, bool grounded, bool canopy, float dt)
        {
            if (!actor || dt <= 0) return;
            Vector3 step = actor.position - previous;
            if (!initialized || step.sqrMagnitude > 16 || dt > .25f)
            {
                this = default;
                initialized = true;
                step = Vector3.zero;
                heading = actor.forward;
            }
            previous = actor.position;
            if (!grounded) airborne += dt;
            else
            {
                if (airborne > .14f)
                {
                    impulse = Mathf.Lerp(.035f,.122f,Mathf.InverseLerp(.14f,.84f,airborne));
                    // Never interrupt a weapon, hit, death or emote state.
                    if (anim && anim.isActiveAndEnabled && anim.runtimeAnimatorController &&
                        !anim.IsInTransition(0) && anim.GetCurrentAnimatorStateInfo(0).tagHash == Jump &&
                        anim.HasState(0,Locomotion))
                        anim.CrossFadeInFixedTime(Locomotion,.135f,0);
                }
                airborne = 0;
            }
            // Exact coupled decay keeps the same landing weight at 30, 60 and 120 Hz.
            float unload = Mathf.Exp(-8f*dt);
            float bendDecay = Mathf.Exp(-26f*dt);
            compression = compression*bendDecay + impulse*(26f/18f)*(unload-bendDecay);
            impulse *= unload;
            Vector3 velocity = actor.InverseTransformDirection(step) / dt;
            float follow = 1f-Mathf.Exp(-9f*dt);
            float yawRate = Mathf.Clamp(Vector3.SignedAngle(heading, actor.forward, Vector3.up)/dt,-240f,240f);
            heading = actor.forward;
            turn = Mathf.Lerp(turn,yawRate*.011f,follow);
            // Differentiate the filtered velocity, not the gap between a raw and a
            // smoothed sample. The old expression amplified the same step at high FPS.
            float lastSpeed = speed;
            speed = Mathf.Lerp(speed,Mathf.Clamp(velocity.z,-12f,12f),follow);
            float acceleration = Mathf.Clamp((speed-lastSpeed)/dt,-10f,10f);
            forward = Mathf.Lerp(forward,Mathf.Clamp(speed*.5f+acceleration*.14f,-3.5f,4.8f),follow);
            bank = Mathf.Lerp(bank,Mathf.Clamp(-velocity.x*.72f-turn,-5f,5f),follow);
            // Keep authored takeoff, introduce a bent trailing knee in flight, relax under canopy.
            float air = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.075f,.33f,airborne));
            tuck = Mathf.Lerp(tuck,air,1f-Mathf.Exp(-(grounded ? 23f : 12f)*dt));
            suspension = Mathf.Lerp(suspension,canopy && !grounded ? 1f : 0f,1f-Mathf.Exp(-6f*dt));
        }

        internal void Pose(Transform actor, Transform hips, Transform chest,
            Transform lt, Transform lc, Transform lf, Transform rt, Transform rc, Transform rf,
            float crouch, float prone, float aim)
        {
            if (!actor || !hips || !lt || !lc || !lf || !rt || !rc || !rf || Time.deltaTime <= 0) return;
            float upright = 1f - Mathf.SmoothStep(0,1,Mathf.InverseLerp(.01f,.4f,prone));
            float drop = .42f*crouch + compression*upright;
            if (chest && upright > 0f)
            {
                float weight = upright * (1f - .82f*aim);
                chest.rotation = Quaternion.AngleAxis((forward + compression*53f + tuck*(6f-12f*suspension))*weight,actor.right)
                    * Quaternion.AngleAxis(bank*weight,actor.forward) * chest.rotation;
            }

            if (tuck > .003f && upright > 0f)
            {
                float blend = tuck*upright;
                float bend = blend*(1f-.52f*suspension);
                float cross = blend*Mathf.Clamp(bank*.46f,-2f,2f);
                // Same world-space axes on all outfits. Never write root translation or joint lengths.
                lt.rotation = Quaternion.AngleAxis(-18f*blend+cross,actor.right)*lt.rotation;
                rt.rotation = Quaternion.AngleAxis(-8f*blend-cross,actor.right)*rt.rotation;
                lc.rotation = Quaternion.AngleAxis(26f*bend,actor.right)*lc.rotation;
                rc.rotation = Quaternion.AngleAxis(34f*bend,actor.right)*rc.rotation;
                lf.rotation = Quaternion.AngleAxis(-6f*bend,actor.right)*lf.rotation;
                rf.rotation = Quaternion.AngleAxis(-10f*bend,actor.right)*rf.rotation;
            }
            Vector3 a = lf.position, b = rf.position;
            if (drop > .0001f) hips.position -= Vector3.up * drop;
            bool plant = airborne == 0 && prone < .015f && AdaptiveGraphics.ActiveQuality >= 1 &&
                Fx.DistanceSquared(actor.position) < 28f*28f;
            left.Adjust(actor,lt,lc,lf,a,plant,drop);
            right.Adjust(actor,rt,rc,rf,b,plant,drop);
        }

        struct Contact
        {
            Vector3 anchor;
            float hold, surfaceLift, supportY;
            Quaternion tilt;
            bool locked;

            internal void Adjust(Transform actor, Transform thigh, Transform calf, Transform foot,
                Vector3 ankle, bool plant, float drop)
            {
                Quaternion rotation = foot.rotation;
                Vector3 goal = ankle;
                float lift = ankle.y-actor.position.y;
                float verticalTarget = 0f;
                Quaternion tiltTarget = Quaternion.identity;
                if (plant && lift < .205f && lift > -.12f &&
                    Physics.Raycast(new Vector3(ankle.x,actor.position.y+.29f,ankle.z),Vector3.down,
                        out var hit,.53f,~(1<<2),QueryTriggerInteraction.Ignore) &&
                    hit.normal.y > .67f && !hit.rigidbody && !hit.transform.IsChildOf(actor))
                {
                    float weight = 1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.10f,.205f,lift));
                    SurfaceMarks.Contact(hit.point,hit.normal,actor.forward,weight);
                    verticalTarget = Mathf.Clamp(hit.point.y-actor.position.y,-.115f,.145f)*weight;
                    Vector3 slide = anchor-ankle;
                    slide.y = 0;
                    // A different tread must release the previous horizontal anchor.
                    if (!locked || Mathf.Abs(hit.point.y-supportY)>.075f || slide.sqrMagnitude > .0144f)
                    {
                        anchor = ankle;
                        hold = 0;
                        slide = Vector3.zero;
                    }
                    supportY = hit.point.y;
                    locked = weight > .05f;
                    hold = Mathf.MoveTowards(hold,weight,Time.deltaTime*13f);
                    goal += slide * (hold * .56f * (1f-Mathf.InverseLerp(.0036f,.0144f,slide.sqrMagnitude)));
                    tiltTarget = Quaternion.Slerp(Quaternion.identity,
                        Quaternion.FromToRotation(Vector3.up,hit.normal),weight*.66f);
                }
                else { locked = false; hold = 0; }
                // Ease off ground corrections at toe-off, without carrying IK into flight.
                if (!plant) { surfaceLift = 0f; tilt = Quaternion.identity; }
                else
                {
                    float response = 1f - Mathf.Exp(-32f*Time.deltaTime);
                    surfaceLift = Mathf.Lerp(surfaceLift,verticalTarget,response);
                    if (tilt.w == 0f) tilt = Quaternion.identity;
                    tilt = Quaternion.Slerp(tilt,tiltTarget,response);
                    rotation = tilt * rotation;
                    goal.y += surfaceLift;
                }
                if (drop > .0001f || (goal-ankle).sqrMagnitude > .000001f)
                    SoldierModel.SolveTwoBone(thigh,calf,foot,goal,actor.forward,1f);
                foot.rotation = rotation;
            }
        }
    }
}
