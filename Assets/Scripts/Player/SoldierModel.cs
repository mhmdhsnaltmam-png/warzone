using UnityEngine;

namespace WarZone
{
    /// جندي مبني من مجسمات بسيطة مع حركة مشي/جري/انحناء/انبطاح.
    /// عند الجاهزية: استبدله بنموذج جندي حقيقي (Mixamo / Synty / Asset Store) مع Animator.
    public class SoldierModel : MonoBehaviour
    {
        PlayerController pc;
        Transform root, legL, legR, armL, armR;
        Renderer[] rends;
        float phase, crouch, prone;

        public void Build(PlayerController p)
        {
            pc = p;
            root = new GameObject("Rig").transform; root.SetParent(transform, false);
            var olive = new Color(.27f, .31f, .2f); var dark = new Color(.12f, .13f, .1f);
            var skin = new Color(.82f, .62f, .5f); var helm = new Color(.2f, .25f, .17f); var boot = new Color(.06f, .06f, .06f);

            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(0, 1.2f, 0), new Vector3(.46f, .55f, .26f), olive);
            Gfx.Prim(PrimitiveType.Cube, root, new Vector3(0, 1.25f, .02f), new Vector3(.5f, .38f, .3f), dark);
            Gfx.Prim(PrimitiveType.Sphere, root, new Vector3(0, 1.62f, 0), new Vector3(.22f, .25f, .23f), skin);
            Gfx.Prim(PrimitiveType.Sphere, root, new Vector3(0, 1.7f, 0), new Vector3(.29f, .2f, .29f), helm);

            legL = Pivot("LegL", new Vector3(-.12f, .9f, 0)); legR = Pivot("LegR", new Vector3(.12f, .9f, 0));
            foreach (var l in new[] { legL, legR })
            {
                Gfx.Prim(PrimitiveType.Cube, l, new Vector3(0, -.45f, 0), new Vector3(.18f, .9f, .2f), olive);
                Gfx.Prim(PrimitiveType.Cube, l, new Vector3(0, -.86f, .04f), new Vector3(.2f, .12f, .28f), boot);
            }
            armL = Pivot("ArmL", new Vector3(-.3f, 1.42f, 0)); armR = Pivot("ArmR", new Vector3(.3f, 1.42f, 0));
            foreach (var a in new[] { armL, armR })
                Gfx.Prim(PrimitiveType.Cube, a, new Vector3(0, -.25f, 0), new Vector3(.12f, .5f, .12f), olive);
            rends = GetComponentsInChildren<Renderer>();
        }

        Transform Pivot(string n, Vector3 lp)
        {
            var t = new GameObject(n).transform; t.SetParent(root, false); t.localPosition = lp; return t;
        }

        public void SetVisible(bool v)
        {
            if (rends == null) return;
            foreach (var r in rends)
                r.shadowCastingMode = v ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        void Update()
        {
            if (pc == null) return;
            float dt = Time.deltaTime;
            float spd = pc.MoveInput.magnitude * (pc.sprinting ? 1.7f : 1f) * (pc.stance == Stance.Stand ? 1f : .5f);
            phase += dt * spd * 7f;
            float sw = Mathf.Sin(phase) * 45f * Mathf.Clamp01(spd);
            legL.localRotation = Quaternion.Euler(sw, 0, 0);
            legR.localRotation = Quaternion.Euler(-sw, 0, 0);
            armR.localRotation = Quaternion.Euler(-80f, 0, 0);
            armL.localRotation = Quaternion.Euler(-75f, 0, 20f);
            crouch = Mathf.MoveTowards(crouch, pc.stance == Stance.Crouch ? 1f : 0f, dt * 6f);
            prone = Mathf.MoveTowards(prone, pc.stance == Stance.Prone ? 1f : 0f, dt * 5f);
            root.localScale = new Vector3(1, 1f - .28f * crouch, 1);
            root.localRotation = Quaternion.Euler(80f * prone, 0, 0);
        }
    }
}
