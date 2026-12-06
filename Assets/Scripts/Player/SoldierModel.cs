using UnityEngine;

namespace WarZone
{
    /// نموذج جندي إجرائي مع حركة تدريجية للمشي والجري والانحناء والانبطاح.
    public class SoldierModel : MonoBehaviour
    {
        PlayerController pc;

        Transform root, legL, legR, armL, armR;
        Renderer[] rends;

        Quaternion armLBase, armRBase;
        float phase;
        float movementBlend;
        float crouchBlend;
        float proneBlend;
        float lean;
        float breathPhase;

        public void Build(PlayerController p)
        {
            pc = p;

            root = new GameObject("Rig").transform;
            root.SetParent(transform, false);

            var olive = new Color(.27f, .31f, .2f);
            var dark = new Color(.12f, .13f, .1f);
            var skin = new Color(.82f, .62f, .5f);
            var helm = new Color(.2f, .25f, .17f);
            var boot = new Color(.06f, .06f, .06f);

            Gfx.Prim(PrimitiveType.Cube, root,
                new Vector3(0, 1.2f, 0),
                new Vector3(.46f, .55f, .26f), olive);

            Gfx.Prim(PrimitiveType.Cube, root,
                new Vector3(0, 1.25f, .02f),
                new Vector3(.5f, .38f, .3f), dark);

            Gfx.Prim(PrimitiveType.Sphere, root,
                new Vector3(0, 1.62f, 0),
                new Vector3(.22f, .25f, .23f), skin);

            Gfx.Prim(PrimitiveType.Sphere, root,
                new Vector3(0, 1.7f, 0),
                new Vector3(.29f, .2f, .29f), helm);

            legL = Pivot("LegL", new Vector3(-.12f, .9f, 0));
            legR = Pivot("LegR", new Vector3(.12f, .9f, 0));

            foreach (var leg in new[] { legL, legR })
            {
                Gfx.Prim(PrimitiveType.Cube, leg,
                    new Vector3(0, -.45f, 0),
                    new Vector3(.18f, .9f, .2f), olive);

                Gfx.Prim(PrimitiveType.Cube, leg,
                    new Vector3(0, -.86f, .04f),
                    new Vector3(.2f, .12f, .28f), boot);
            }

            armL = Pivot("ArmL", new Vector3(-.3f, 1.42f, 0));
            armR = Pivot("ArmR", new Vector3(.3f, 1.42f, 0));

            foreach (var arm in new[] { armL, armR })
            {
                Gfx.Prim(PrimitiveType.Cube, arm,
                    new Vector3(0, -.25f, 0),
                    new Vector3(.12f, .5f, .12f), olive);
            }

            armLBase = Quaternion.Euler(-75f, 0f, 20f);
            armRBase = Quaternion.Euler(-80f, 0f, 0f);

            armL.localRotation = armLBase;
            armR.localRotation = armRBase;

            rends = GetComponentsInChildren<Renderer>();
        }

        Transform Pivot(string n, Vector3 lp)
        {
            var t = new GameObject(n).transform;
            t.SetParent(root, false);
            t.localPosition = lp;
            return t;
        }

        public void SetVisible(bool v)
        {
            if (rends == null) return;

            foreach (var r in rends)
            {
                r.shadowCastingMode = v
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        void Update()
        {
            if (pc == null || root == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float input = Mathf.Clamp01(pc.MoveInput.magnitude);
            float targetMove = input;

            movementBlend = Mathf.MoveTowards(
                movementBlend, targetMove, dt * (input > movementBlend ? 5f : 7f)
            );

            float stanceSpeed =
                pc.stance == Stance.Prone ? .22f :
                pc.stance == Stance.Crouch ? .58f : 1f;

            float runMultiplier = pc.sprinting ? 1.35f : 1f;
            float cycleSpeed = Mathf.Lerp(0f, 8.5f, movementBlend)
                               * runMultiplier * stanceSpeed;

            phase += dt * cycleSpeed;

            crouchBlend = Mathf.MoveTowards(
                crouchBlend,
                pc.stance == Stance.Crouch ? 1f : 0f,
                dt * 3.5f
            );

            proneBlend = Mathf.MoveTowards(
                proneBlend,
                pc.stance == Stance.Prone ? 1f : 0f,
                dt * 2.8f
            );

            float stride = Mathf.Sin(phase);
            float oppositeStride = Mathf.Sin(phase + Mathf.PI);

            float legAmplitude =
                pc.stance == Stance.Prone ? 7f :
                pc.stance == Stance.Crouch ? 23f :
                pc.sprinting ? 52f : 38f;

            float legWeight = movementBlend;

            float legAngle = stride * legAmplitude * legWeight;
            float otherLegAngle = oppositeStride * legAmplitude * legWeight;

            Quaternion leftLegTarget = Quaternion.Euler(legAngle, 0f, 0f);
            Quaternion rightLegTarget = Quaternion.Euler(otherLegAngle, 0f, 0f);

            legL.localRotation = Quaternion.Slerp(
                legL.localRotation, leftLegTarget, 1f - Mathf.Exp(-12f * dt)
            );

            legR.localRotation = Quaternion.Slerp(
                legR.localRotation, rightLegTarget, 1f - Mathf.Exp(-12f * dt)
            );

            float armSwing = pc.sprinting ? 24f : 16f;

            Quaternion leftArmTarget =
                armLBase * Quaternion.Euler(-stride * armSwing * legWeight, 0f, 0f);

            Quaternion rightArmTarget =
                armRBase * Quaternion.Euler(-oppositeStride * armSwing * legWeight, 0f, 0f);

            armL.localRotation = Quaternion.Slerp(
                armL.localRotation, leftArmTarget, 1f - Mathf.Exp(-10f * dt)
            );

            armR.localRotation = Quaternion.Slerp(
                armR.localRotation, rightArmTarget, 1f - Mathf.Exp(-10f * dt)
            );

            float sideInput = pc.MoveInput.x;
            float targetLean = -sideInput * movementBlend * 5f;

            lean = Mathf.Lerp(
                lean, targetLean, 1f - Mathf.Exp(-7f * dt)
            );

            float proneAngle = 80f * proneBlend;
            float crouchScale = 1f - .28f * crouchBlend;

            Quaternion targetRootRotation = Quaternion.Euler(
                proneAngle, 0f, -lean * (1f - proneBlend)
            );

            root.localRotation = Quaternion.Slerp(
                root.localRotation,
                targetRootRotation,
                1f - Mathf.Exp(-7f * dt)
            );

            float bob = 0f;

            if (movementBlend > .01f && proneBlend < .8f)
            {
                float bobAmount = pc.sprinting ? .045f : .025f;
                bob = Mathf.Abs(Mathf.Sin(phase * 2f)) * bobAmount
                      * movementBlend * (1f - proneBlend);
            }
            else if (movementBlend <= .01f)
            {
                breathPhase += dt * 1.5f;
                bob = Mathf.Sin(breathPhase) * .008f * (1f - proneBlend);
            }

            root.localPosition = new Vector3(0f, bob, 0f);

            root.localScale = new Vector3(
                1f,
                crouchScale,
                1f
            );
        }
    }
}
