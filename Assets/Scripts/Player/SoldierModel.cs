using UnityEngine;

namespace WarZone
{
    /// نموذج جندي إجرائي مع حركة تدريجية للمشي والجري والانحناء والانبطاح.
    public class SoldierModel : MonoBehaviour
    {
        PlayerController pc;

        Transform root, legL, legR, armL, armR;
        Renderer[] rends;
        Renderer[] realModelRenderers;
        Transform realModelRoot;
        Animator realAnimator;
        bool hasFireTrigger;
        Quaternion realModelBaseRotation;
        Vector3 realModelBasePosition;
        bool usingRealModel;
        string realModelName = "PlayerSoldier";
        bool visible = true;
        readonly System.Collections.Generic.List<GameObject> outfitParts =
            new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<GameObject> tacticalParts =
            new System.Collections.Generic.List<GameObject>();
        int currentOutfit;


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

            // ابنِ البديل أولاً ليبقى جاهزاً إذا تعذر تحميل النموذج الحقيقي.
            BuildTacticalGear();
            Renderer[] fallbackRenderers = root.GetComponentsInChildren<Renderer>();
            GameObject realSoldier = Phase1CharacterFactory.Attach(
                "PlayerSoldier", root, 1.8f, out realAnimator
            );
            if (realSoldier == null)
                realSoldier = GlbLoader.Spawn(
                    "Enemy_Soldier", 1.8f, root, transform.position,
                    transform.eulerAngles.y, false, true
                );
            if (realSoldier != null)
            {
                usingRealModel = true;
                CacheRealAnimatorTriggers();
                realModelRoot = realSoldier.transform;
                realModelBaseRotation = realModelRoot.localRotation;
                realModelBasePosition = realModelRoot.localPosition;
                realModelRenderers = realSoldier.GetComponentsInChildren<Renderer>();
                for (int i = 0; i < fallbackRenderers.Length; i++)
                    if (fallbackRenderers[i] != null)
                        fallbackRenderers[i].enabled = false;
            }
            SetOutfit(PlayerPrefs.GetInt("soldier_outfit", 0));
        }

        void TacticalPart(PrimitiveType type, Transform parent, Vector3 pos,
            Vector3 scale, Color color, Vector3 rotation = default)
        {
            var part = Gfx.Prim(type, parent, pos, scale, color, false, .55f, .25f);
            part.transform.localRotation = Quaternion.Euler(rotation);
            tacticalParts.Add(part);
        }

        // تفاصيل معدات خفيفة للمظهر العسكري؛ تُفعّل فقط مع الزي الأصلي.
        void BuildTacticalGear()
        {
            Color armor = new Color(.075f, .105f, .085f);
            Color edge = new Color(.24f, .29f, .21f);
            Color pouch = new Color(.19f, .22f, .15f);
            Color black = new Color(.025f, .032f, .03f);
            Color glass = new Color(.12f, .34f, .42f);

            // سترة واقية ولوح صدر أمامي
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.27f, .166f),
                new Vector3(.355f, .34f, .055f), armor);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.43f, .145f),
                new Vector3(.37f, .075f, .07f), edge);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.08f, .035f),
                new Vector3(.43f, .085f, .29f), black);

            // ثلاث حقائب ذخيرة صغيرة على الصدر
            for (int i = -1; i <= 1; i++)
                TacticalPart(PrimitiveType.Cube, root,
                    new Vector3(i * .115f, 1.12f, .205f),
                    new Vector3(.09f, .12f, .065f), pouch);

            // حقيبة ظهر مدمجة
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.27f, -.19f),
                new Vector3(.31f, .39f, .14f), armor);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.08f, -.19f),
                new Vector3(.25f, .12f, .15f), edge);

            // واقيات الكتفين والركبتين
            TacticalPart(PrimitiveType.Sphere, root, new Vector3(-.29f, 1.42f, 0),
                new Vector3(.19f, .14f, .2f), edge);
            TacticalPart(PrimitiveType.Sphere, root, new Vector3(.29f, 1.42f, 0),
                new Vector3(.19f, .14f, .2f), edge);
            TacticalPart(PrimitiveType.Cube, legL, new Vector3(0, -.52f, .115f),
                new Vector3(.205f, .16f, .065f), armor);
            TacticalPart(PrimitiveType.Cube, legR, new Vector3(0, -.52f, .115f),
                new Vector3(.205f, .16f, .065f), armor);

            // خوذة مع نظارات حماية وحزام جانبي
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.655f, .145f),
                new Vector3(.29f, .045f, .23f), edge);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(0, 1.665f, .228f),
                new Vector3(.22f, .065f, .035f), black);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(-.052f, 1.665f, .25f),
                new Vector3(.075f, .043f, .012f), glass);
            TacticalPart(PrimitiveType.Cube, root, new Vector3(.052f, 1.665f, .25f),
                new Vector3(.075f, .043f, .012f), glass);
        }

        public int CurrentOutfit => currentOutfit;

        public void SetOutfit(int outfit)
        {
            currentOutfit = Mathf.Clamp(outfit, 0, 4);
            for (int i = 0; i < tacticalParts.Count; i++)
                if (tacticalParts[i] != null)
                    tacticalParts[i].SetActive(currentOutfit == 0);
            PlayerPrefs.SetInt("soldier_outfit", currentOutfit);
            PlayerPrefs.Save();

            foreach (var part in outfitParts)
                if (part != null) Destroy(part);
            outfitParts.Clear();

            if (root == null) return;

            // عند استخدام نموذج GLB لا نضيف أشكالاً بدائية فوقه؛ نغيّر لونه
            // عبر MaterialPropertyBlock مع إبقاء خاماته وملمسها الأصلي.
            if (usingRealModel && realModelRenderers != null)
            {
                for (int i = 0; i < tacticalParts.Count; i++)
                    if (tacticalParts[i] != null) tacticalParts[i].SetActive(false);
                string requestedModel = currentOutfit == 1 ? "PharaohOutfit" :
                                        currentOutfit == 2 ? "WhiteMummyOutfit" :
                                        currentOutfit == 3 ? "YellowMummyOutfit" :
                                        currentOutfit == 4 ? "TacticalOutfit" : "PlayerSoldier";
                // إذا لم يتوفر ملف الزي الحقيقي، ارجع إلى جندي اللاعب بدلاً من إبقاء زي سابق.
                if (!SwapRealModel(requestedModel))
                    SwapRealModel("PlayerSoldier");
                if (realModelName == "PlayerSoldier") ApplyRealOutfitTint();
                rends = realModelRenderers;
                SetVisible(visible);
                return;
            }

            if (currentOutfit == 1) BuildPharaoh();
            else if (currentOutfit == 2)
                BuildMummy(new Color(.88f, .86f, .76f), new Color(.99f, .96f, .87f));
            else if (currentOutfit == 3)
                BuildMummy(new Color(.72f, .48f, .18f), new Color(.96f, .73f, .36f));

            rends = GetComponentsInChildren<Renderer>();
        }

        // يبدّل الجسم كاملاً بزي له عظام؛ إذا لم يوجد يبقى النموذج الحالي.
        bool SwapRealModel(string name)
        {
            if (name == realModelName) return true;
            Animator animator;
            GameObject next = Phase1CharacterFactory.Attach(name, root, 1.8f, out animator);
            if (next == null) return false;
            if (realModelRoot != null)
            {
                realModelRoot.gameObject.SetActive(false);
                Destroy(realModelRoot.gameObject);
            }
            realModelName = name;
            realAnimator = animator;
            CacheRealAnimatorTriggers();
            realModelRoot = next.transform;
            realModelBaseRotation = realModelRoot.localRotation;
            realModelBasePosition = realModelRoot.localPosition;
            realModelRenderers = next.GetComponentsInChildren<Renderer>();
            return true;
        }

        void ApplyRealOutfitTint()
        {
            Color tint = currentOutfit == 1 ? new Color(1f, .82f, .58f, 1f) :
                         currentOutfit == 2 ? new Color(1f, .98f, .9f, 1f) :
                         currentOutfit == 3 ? new Color(1f, .78f, .42f, 1f) :
                         Color.white;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < realModelRenderers.Length; i++)
            {
                var renderer = realModelRenderers[i];
                if (renderer == null) continue;
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                block.SetColor("_Color", tint);
                renderer.SetPropertyBlock(block);
            }
        }

        void OutfitPart(PrimitiveType type, Transform parent, Vector3 pos,
            Vector3 scale, Color color, Vector3 rotation = default)
        {
            var part = Gfx.Prim(type, parent, pos, scale, color, false, .55f, .2f);
            part.transform.localRotation = Quaternion.Euler(rotation);
            outfitParts.Add(part);
        }

        void BuildPharaoh()
        {
            Color gold = new Color(.88f, .58f, .12f);
            Color bright = new Color(1f, .78f, .3f);
            Color blue = new Color(.035f, .2f, .42f);

            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.72f, 0),
                new Vector3(.31f, .22f, .31f), gold);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.57f, -.19f),
                new Vector3(.3f, .32f, .07f), blue, new Vector3(-8f, 0, 0));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(-.2f, 1.48f, -.015f),
                new Vector3(.12f, .4f, .18f), blue, new Vector3(0, 0, -8f));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(.2f, 1.48f, -.015f),
                new Vector3(.12f, .4f, .18f), blue, new Vector3(0, 0, 8f));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.63f, .24f),
                new Vector3(.19f, .035f, .025f), bright);

            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.43f, .17f),
                new Vector3(.48f, .13f, .055f), gold);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.25f, .18f),
                new Vector3(.43f, .28f, .05f), bright);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.04f, .15f),
                new Vector3(.48f, .075f, .06f), gold);
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.25f, .215f),
                new Vector3(.12f, .14f, .035f), blue);

            foreach (var arm in new[] { armL, armR })
            {
                OutfitPart(PrimitiveType.Cube, arm, new Vector3(0, -.08f, 0),
                    new Vector3(.155f, .11f, .15f), gold);
                OutfitPart(PrimitiveType.Cube, arm, new Vector3(0, -.38f, 0),
                    new Vector3(.145f, .07f, .14f), bright);
            }

            foreach (var leg in new[] { legL, legR })
                OutfitPart(PrimitiveType.Cube, leg, new Vector3(0, -.12f, 0),
                    new Vector3(.2f, .09f, .21f), gold);
        }

        void BuildMummy(Color bandage, Color highlight)
        {
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.7f, 0),
                new Vector3(.305f, .215f, .305f), bandage);

            for (int i = 0; i < 5; i++)
            {
                float y = 1.12f + i * .075f;
                OutfitPart(PrimitiveType.Cube, root, new Vector3(0, y, .178f),
                    new Vector3(.44f, .045f, .04f),
                    i % 2 == 0 ? highlight : bandage,
                    new Vector3(0, 0, i % 2 == 0 ? 7f : -7f));
            }

            for (int i = 0; i < 3; i++)
                OutfitPart(PrimitiveType.Cube, root,
                    new Vector3(0, 1.55f + i * .055f, .2f),
                    new Vector3(.27f - i * .025f, .035f, .035f),
                    i % 2 == 0 ? highlight : bandage);

            foreach (var arm in new[] { armL, armR })
                for (int i = 0; i < 5; i++)
                    OutfitPart(PrimitiveType.Cube, arm,
                        new Vector3(0, -.08f - i * .075f, .015f),
                        new Vector3(.145f, .045f, .145f),
                        i % 2 == 0 ? highlight : bandage,
                        new Vector3(0, 0, i % 2 == 0 ? 8f : -8f));

            foreach (var leg in new[] { legL, legR })
                for (int i = 0; i < 7; i++)
                    OutfitPart(PrimitiveType.Cube, leg,
                        new Vector3(0, -.12f - i * .095f, .012f),
                        new Vector3(.205f, .05f, .22f),
                        i % 2 == 0 ? highlight : bandage,
                        new Vector3(0, 0, i % 2 == 0 ? 7f : -7f));
        }

        Transform Pivot(string n, Vector3 lp)
        {
            var t = new GameObject(n).transform;
            t.SetParent(root, false);
            t.localPosition = lp;
            return t;
        }

        void CacheRealAnimatorTriggers()
        {
            hasFireTrigger = false;
            if (realAnimator == null) return;
            foreach (AnimatorControllerParameter parameter in realAnimator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == "Fire")
                    hasFireTrigger = true;
        }

        public void PlayFireAnimation()
        {
            if (realAnimator != null && realAnimator.isActiveAndEnabled && hasFireTrigger)
                realAnimator.SetTrigger("Fire");
        }

        public void SetVisible(bool v)
        {
            visible = v;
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

            if (realAnimator != null)
                realAnimator.SetFloat("MoveSpeed", movementBlend * (pc.sprinting ? 1f : .55f), .12f, dt);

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

            // GLB الحالي مجسم ثابت بلا هيكل عظمي؛ نضيف حركة جسم مرئية
            // حتى لا يبقى الجندي منزلقاً أثناء المشي والانحناء.
            if (usingRealModel && realModelRoot != null)
            {
                float visualBob = bob + (movementBlend > .01f
                    ? Mathf.Abs(Mathf.Sin(phase * 2f)) * .018f * movementBlend
                    : 0f);
                realModelRoot.localPosition = realModelBasePosition + Vector3.up * visualBob;
                realModelRoot.localRotation = realModelBaseRotation *
                    Quaternion.Euler(0f, 0f, -lean * .45f);
            }
        }
    }
}
