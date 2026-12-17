using UnityEngine;

namespace WarZone
{
    /// نموذج جندي إجرائي مع حركة تدريجية للمشي والجري والانحناء والانبطاح.
    public class SoldierModel : MonoBehaviour
    {
        static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        PlayerController pc;

        Transform root, legL, legR, armL, armR;
        public Transform WeaponAnchor { get; private set; }
        public Transform CarryBone => boneChest != null ? boneChest : boneSpine;
        public Transform CarryHips => boneHips;
        public bool BodyVisible => visible;
        Renderer[] rends;
        Renderer[] realModelRenderers;
        SkinnedMeshRenderer[] firstPersonArmsRenderers;
        Renderer[] fallbackFirstPersonArmRenderers;
        Transform realModelRoot;
        Animator realAnimator;
        bool hasFireTrigger;
        bool hasJumpTrigger;
        bool hasHitTrigger;
        bool hasHurtTrigger;
        bool hasDeadTrigger;
        Health playerHealth;
        float observedHealth;
        bool playerDeathAnimationPlayed;
        Quaternion realModelBaseRotation;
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

        public void Build(PlayerController p)
        {
            pc = p;
            playerHealth = pc != null ? pc.GetComponent<Health>() : null;
            if (playerHealth != null)
            {
                observedHealth = playerHealth.health;
                playerHealth.Changed += OnPlayerHealthChanged;
                playerHealth.Died += OnPlayerDied;
            }
            if (pc != null) pc.Jumped += OnPlayerJumped;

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

            // نقطة إمساك السلاح عند اليد اليمنى للنموذج الإجرائي.
            WeaponAnchor = new GameObject("RightHandWeaponAnchor").transform;
            WeaponAnchor.SetParent(armR, false);
            WeaponAnchor.localPosition = new Vector3(0f, -.48f, .08f);
            WeaponAnchor.localRotation = Quaternion.identity;

            // ابنِ البديل أولاً ليبقى جاهزاً إذا تعذر تحميل النموذج الحقيقي.
            BuildTacticalGear();
            CacheFallbackFirstPersonArms();
            Renderer[] fallbackRenderers = root.GetComponentsInChildren<Renderer>();
            GameObject realSoldier = Phase1CharacterFactory.Attach(
                "PlayerSoldier", root, 1.8f, out realAnimator
            );
            // لا نستبدل البديل الإجرائي بمجسم GLB ثابت؛ لا يُخفى البديل
            // إلا عندما يعيد المستورد شخصية Humanoid ذات SkinnedMeshRenderer صالحة.
            if (realSoldier != null)
            {
                usingRealModel = true;
                CacheRealAnimatorTriggers();
                realModelRoot = realSoldier.transform;
                realModelBaseRotation = realModelRoot.localRotation;
                realModelRenderers = realSoldier.GetComponentsInChildren<Renderer>();
                CacheFirstPersonArms();
                RefreshWeaponAnchor();
                for (int i = 0; i < fallbackRenderers.Length; i++)
                    if (fallbackRenderers[i] != null)
                        fallbackRenderers[i].enabled = false;
            }
            SetOutfit(PlayerPrefs.GetInt("soldier_outfit", 0));
        }

        void CacheFallbackFirstPersonArms()
        {
            var found = new System.Collections.Generic.List<Renderer>();
            if (armL != null) found.AddRange(armL.GetComponentsInChildren<Renderer>(true));
            if (armR != null) found.AddRange(armR.GetComponentsInChildren<Renderer>(true));
            fallbackFirstPersonArmRenderers = found.ToArray();
        }

        void CacheFirstPersonArms()
        {
            firstPersonArmsRenderers = realModelRoot != null
                ? realModelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                : null;
            if (firstPersonArmsRenderers == null) return;
            var found = new System.Collections.Generic.List<SkinnedMeshRenderer>();
            for (int i = 0; i < firstPersonArmsRenderers.Length; i++)
                if (firstPersonArmsRenderers[i] != null &&
                    firstPersonArmsRenderers[i].name.StartsWith("FirstPersonArmsMesh_"))
                    found.Add(firstPersonArmsRenderers[i]);
            firstPersonArmsRenderers = found.ToArray();
        }

        // ---------- وضعية التصويب وتثبيت اليدين على السلاح (IK برمجي) ----------
        Transform boneHips, boneSpine;
        Transform boneHead, boneLThigh, boneLCalf, boneLFoot, boneRThigh, boneRCalf, boneRFoot;
        CharGroundSnap groundSnap;
        bool hasAnimSpeed;
        static readonly int AnimSpeedHash = Animator.StringToHash("AnimSpeed");
        float legYaw, legYawTarget;
        bool reverseAnim;
        Transform boneChest, boneRUpper, boneRLower, boneRHand, boneLUpper, boneLLower, boneLHand;

        void CacheRigBones()
        {
            boneChest = boneRUpper = boneRLower = boneRHand = boneLUpper = boneLLower = boneLHand = null;
            boneHips = boneSpine = null;
            boneHead = boneLThigh = boneLCalf = boneLFoot = boneRThigh = boneRCalf = boneRFoot = null;
            if (!usingRealModel || realAnimator == null || !realAnimator.isHuman) return;
            boneHips = realAnimator.GetBoneTransform(HumanBodyBones.Hips);
            boneSpine = realAnimator.GetBoneTransform(HumanBodyBones.Spine);
            boneHead = realAnimator.GetBoneTransform(HumanBodyBones.Head);
            boneLThigh = realAnimator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            boneLCalf = realAnimator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            boneLFoot = realAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            boneRThigh = realAnimator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            boneRCalf = realAnimator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            boneRFoot = realAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            boneChest = realAnimator.GetBoneTransform(HumanBodyBones.Chest);
            if (boneChest == null) boneChest = realAnimator.GetBoneTransform(HumanBodyBones.Spine);
            boneRUpper = realAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            boneRLower = realAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            boneRHand = realAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            boneLUpper = realAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            boneLLower = realAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            boneLHand = realAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        /// true عندما يملك النموذج الحقيقي عظام الصدر والذراعين لتطبيق وضعية حمل السلاح.
        public bool HasArmRig
        {
            get
            {
                return boneChest != null && boneRUpper != null && boneRLower != null && boneRHand != null &&
                       boneLUpper != null && boneLLower != null && boneLHand != null;
            }
        }

        public Vector3 RightShoulderPosition { get { return boneRUpper != null ? boneRUpper.position : transform.position + Vector3.up * 1.4f; } }

        /// يميل الصدر مع زاوية النظر حتى يتبع الجذع اتجاه التصويب (يُستدعى بعد تحديث الأنيميشن).
        public void ApplyAimPose(float pitch, float weight)
        {
            if (pc == null || Time.deltaTime <= 0f) return;   // أثناء الإيقاف لا تتحدث العظام فلا نكرر التعديل
            ApplyCrouchPose();
            StraightenTorso();
            // التفاف الساقين نحو اتجاه الحركة (مثل ببجي): الجذع يبقى باتجاه الكاميرا والساقان تتجهان للحركة.
            if (boneHips != null && boneSpine != null && Mathf.Abs(legYaw) > .5f)
            {
                Quaternion twist = Quaternion.AngleAxis(legYaw, pc.transform.up);
                boneHips.rotation = twist * boneHips.rotation;
                boneSpine.rotation = Quaternion.Inverse(twist) * boneSpine.rotation;
            }
            if (boneChest == null) return;
            float tilt = Mathf.Clamp(pitch, -60f, 60f) * .45f * weight;
            boneChest.rotation = Quaternion.AngleAxis(tilt, pc.transform.right) * boneChest.rotation;
        }

        /// حركة الركض في ملف الأنيميشن منحنية ~30 درجة فيبدو الجندي كأنه يسقط للأمام؛
        /// نحدّ ميل الجذع (الأمامي/الخلفي) مهما كانت الحركة.
        void StraightenTorso()
        {
            if (boneHips == null || boneSpine == null || boneHead == null) return;
            if (proneBlend > .5f)
            {
                // منبطحاً: نرفع الصدر والرأس عن الأرض ليبدو مستنداً ومصوّباً للأمام.
                boneSpine.rotation = Quaternion.AngleAxis(-22f * proneBlend, pc.transform.right) * boneSpine.rotation;
                return;
            }
            Vector3 torso = boneHead.position - boneHips.position;
            float forwardLean = Mathf.Atan2(Vector3.Dot(torso, pc.transform.forward), torso.y) * Mathf.Rad2Deg;
            float maxLean = pc.stance == Stance.Crouch ? 24f : pc.sprinting ? 14f : 8f;
            float fix = Mathf.Clamp(forwardLean, -4f, maxLean) - forwardLean;
            if (Mathf.Abs(fix) > .1f)
                boneSpine.rotation = Quaternion.AngleAxis(fix, pc.transform.right) * boneSpine.rotation;
        }

        /// انحناء حقيقي: ينزل الحوض وتنثني الركبتان وتبقى القدمان على الأرض (بدل ضغط المجسم كله).
        void ApplyCrouchPose()
        {
            if (crouchBlend <= .001f || boneHips == null || boneLThigh == null || boneLCalf == null ||
                boneLFoot == null || boneRThigh == null || boneRCalf == null || boneRFoot == null) return;
            Vector3 leftFoot = boneLFoot.position, rightFoot = boneRFoot.position;
            Quaternion leftRot = boneLFoot.rotation, rightRot = boneRFoot.rotation;
            boneHips.position += Vector3.down * (.42f * crouchBlend);
            SolveTwoBone(boneLThigh, boneLCalf, boneLFoot, leftFoot, pc.transform.forward, 1f);
            SolveTwoBone(boneRThigh, boneRCalf, boneRFoot, rightFoot, pc.transform.forward, 1f);
            boneLFoot.rotation = leftRot;
            boneRFoot.rotation = rightRot;
        }

        /// يثبّت اليد اليمنى على مقبض السلاح واليسرى على الحامل الأمامي مع كوع طبيعي.
        public void ApplyArmIK(Vector3 rightGrip, Vector3 leftGrip, Quaternion gunRot, float weight)
        {
            if (!HasArmRig || weight <= .001f) return;
            Vector3 right = gunRot * Vector3.right;
            SolveTwoBone(boneRUpper, boneRLower, boneRHand, rightGrip, right * .5f + Vector3.down, weight);
            SolveTwoBone(boneLUpper, boneLLower, boneLHand, leftGrip, -right * .5f + Vector3.down, weight);
        }

        internal static void SolveTwoBone(Transform upper, Transform lower, Transform end,
            Vector3 target, Vector3 poleHint, float weight)
        {
            Quaternion upper0 = upper.rotation, lower0 = lower.rotation;
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float l1 = (b - a).magnitude, l2 = (c - b).magnitude;
            if (l1 < .01f || l2 < .01f) return;

            Vector3 to = target - a;
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + .005f, (l1 + l2) * .999f);
            Vector3 dir = to.sqrMagnitude > 1e-6f ? to.normalized : (c - a).normalized;
            Vector3 side = Vector3.ProjectOnPlane(poleHint, dir);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.ProjectOnPlane(Vector3.down, dir);
            side.Normalize();

            float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 elbow = a + (dir * cosA + side * sinA) * l1;
            Vector3 reach = a + dir * dist;

            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            Vector3 b2 = lower.position, c2 = end.position;
            lower.rotation = Quaternion.FromToRotation(c2 - b2, reach - b2) * lower.rotation;

            if (weight < .999f)
            {
                upper.rotation = Quaternion.Slerp(upper0, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(lower0, lower.rotation, weight);
            }
        }

        void RefreshWeaponAnchor()
        {
            // لا تحتفظ بمرجع اليد الإجرائية بعد إخفاء النموذج البديل؛
            // المرجع القديم قد يضع السلاح بعيداً عن الشخصية الحقيقية.
            WeaponAnchor = null;
            CacheRigBones();

            if (usingRealModel && realAnimator != null && realAnimator.isHuman)
            {
                Transform hand = realAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                if (hand != null)
                {
                    WeaponAnchor = hand;
                    return;
                }

                Debug.LogWarning("[SoldierModel] Humanoid model has no RightHand bone; using safe weapon fallback.");
                return;
            }

            if (armR != null)
                WeaponAnchor = armR.Find("RightHandWeaponAnchor");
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
                // إذا لم يتوفر ملف الزي الحقيقي، ارجع إلى جندي اللاعب وأضف
                // تفاصيل إجرائية للفرعوني والمومياء بدلاً من الاكتفاء بتغيير اللون.
                bool requestedModelLoaded = SwapRealModel(requestedModel);
                if (!requestedModelLoaded && SwapRealModel("PlayerSoldier"))
                {
                    if (currentOutfit == 1) BuildPharaoh();
                    else if (currentOutfit == 2)
                        BuildMummy(new Color(.88f, .86f, .76f), new Color(.99f, .96f, .87f));
                    else if (currentOutfit == 3)
                        BuildMummy(new Color(.72f, .48f, .18f), new Color(.96f, .73f, .36f));
                    else if (currentOutfit == 4)
                        for (int i = 0; i < tacticalParts.Count; i++)
                            if (tacticalParts[i] != null) tacticalParts[i].SetActive(true);
                }
                if (realModelName == "PlayerSoldier") ApplyRealOutfitTint();
                CacheRealModelAndOutfitRenderers();
                SetVisible(visible);
                LogOutfitApplied();
                return;
            }

            if (currentOutfit == 1) BuildPharaoh();
            else if (currentOutfit == 2)
                BuildMummy(new Color(.88f, .86f, .76f), new Color(.99f, .96f, .87f));
            else if (currentOutfit == 3)
                BuildMummy(new Color(.72f, .48f, .18f), new Color(.96f, .73f, .36f));

            rends = GetComponentsInChildren<Renderer>();
            SetVisible(visible);
            LogOutfitApplied();
        }

        // Emit one concise runtime record per outfit selection so device logs can
        // confirm which rig and renderers were actually accepted by the game.
        void LogOutfitApplied()
        {
            int enabledRenderers = 0;
            int skinnedRenderers = 0;
            if (rends != null)
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer renderer = rends[i];
                    if (renderer == null || !renderer.enabled) continue;
                    enabledRenderers++;
                    if (renderer is SkinnedMeshRenderer) skinnedRenderers++;
                }

            int firstPersonArms = firstPersonArmsRenderers != null
                ? firstPersonArmsRenderers.Length
                : (fallbackFirstPersonArmRenderers != null ? fallbackFirstPersonArmRenderers.Length : 0);
            int proceduralParts = outfitParts.Count +
                (currentOutfit == 4 ? tacticalParts.Count : 0);

            Debug.Log("[SoldierModel] OUTFIT_APPLIED id=" + currentOutfit +
                " model=" + realModelName +
                " enabledRenderers=" + enabledRenderers +
                " skinned=" + skinnedRenderers +
                " firstPersonArms=" + firstPersonArms +
                " proceduralParts=" + proceduralParts);

            if (enabledRenderers == 0)
                Debug.LogError("[SoldierModel] OUTFIT_HAS_NO_ENABLED_RENDERERS id=" + currentOutfit);
        }

        // Include procedural outfit details in the same visibility pass as the imported body.
        // This keeps fallback costume pieces visible in third-person and hidden in first-person.
        void CacheRealModelAndOutfitRenderers()
        {
            var all = new System.Collections.Generic.List<Renderer>();
            if (realModelRenderers != null) all.AddRange(realModelRenderers);
            for (int i = 0; i < outfitParts.Count; i++)
                if (outfitParts[i] != null)
                    all.AddRange(outfitParts[i].GetComponentsInChildren<Renderer>(true));
            if (currentOutfit == 4)
                for (int i = 0; i < tacticalParts.Count; i++)
                    if (tacticalParts[i] != null)
                    {
                        Renderer renderer = tacticalParts[i].GetComponent<Renderer>();
                        if (renderer != null) all.Add(renderer);
                    }
            rends = all.ToArray();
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
            realModelRenderers = next.GetComponentsInChildren<Renderer>();
            CacheFirstPersonArms();
            RefreshWeaponAnchor();
            return true;
        }

        void ApplyRealOutfitTint()
        {
            Color tint = currentOutfit == 1 ? new Color(1f, .82f, .58f, 1f) :
                         currentOutfit == 2 ? new Color(1f, .98f, .9f, 1f) :
                         currentOutfit == 3 ? new Color(1f, .78f, .42f, 1f) :
                         Color.white;
            // الزي الافتراضي: لا نفرض اللون الأبيض فوق مادة الجندي (الزيتونية)؛ نمسح الـ block.
            bool keepMaterialColor = tint == Color.white;
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < realModelRenderers.Length; i++)
            {
                var renderer = realModelRenderers[i];
                if (renderer == null) continue;
                if (keepMaterialColor) { renderer.SetPropertyBlock(null); continue; }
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
            Color deepBlue = new Color(.018f, .075f, .18f);
            Color turquoise = new Color(.08f, .62f, .68f);

            // Nemes royal headdress: crown, striped side flaps and rear cloth.
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.72f, 0),
                new Vector3(.31f, .22f, .31f), gold);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.79f, -.025f),
                new Vector3(.43f, .16f, .32f), deepBlue, new Vector3(-5f, 0, 0));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.58f, -.19f),
                new Vector3(.34f, .35f, .09f), blue, new Vector3(-8f, 0, 0));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(-.225f, 1.48f, -.015f),
                new Vector3(.15f, .43f, .2f), blue, new Vector3(0, 0, -10f));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(.225f, 1.48f, -.015f),
                new Vector3(.15f, .43f, .2f), blue, new Vector3(0, 0, 10f));
            for (int i = -1; i <= 1; i++)
            {
                OutfitPart(PrimitiveType.Cube, root, new Vector3(i * .105f, 1.48f, .092f),
                    new Vector3(.035f, .36f, .018f), i == 0 ? bright : turquoise,
                    new Vector3(0, 0, i * 3f));
            }
            // Cobra uraeus and brow ornament.
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.89f, .12f),
                new Vector3(.075f, .12f, .055f), bright);
            OutfitPart(PrimitiveType.Cylinder, root, new Vector3(0, 1.96f, .12f),
                new Vector3(.045f, .08f, .045f), turquoise);
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.64f, .247f),
                new Vector3(.2f, .045f, .025f), bright);

            // Broad ceremonial collar with layered gold / lapis bands.
            for (int i = 0; i < 5; i++)
            {
                float y = 1.49f - i * .055f;
                OutfitPart(PrimitiveType.Cube, root, new Vector3(0, y, .19f - i * .008f),
                    new Vector3(.43f - i * .035f, .045f, .055f),
                    i % 2 == 0 ? gold : blue, new Vector3(0, 0, i % 2 == 0 ? 2f : -2f));
            }
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.19f, .205f),
                new Vector3(.39f, .23f, .045f), bright);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.19f, .235f),
                new Vector3(.19f, .17f, .025f), deepBlue);
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.18f, .258f),
                new Vector3(.075f, .09f, .025f), turquoise);
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.02f, .15f),
                new Vector3(.48f, .075f, .06f), gold);

            // Gold bracers, shoulder plates and royal belt.
            foreach (var arm in new[] { armL, armR })
            {
                OutfitPart(PrimitiveType.Sphere, arm, new Vector3(0, -.07f, 0),
                    new Vector3(.19f, .14f, .18f), gold);
                OutfitPart(PrimitiveType.Cube, arm, new Vector3(0, -.36f, 0),
                    new Vector3(.15f, .09f, .15f), bright);
                OutfitPart(PrimitiveType.Cube, arm, new Vector3(0, -.18f, .015f),
                    new Vector3(.145f, .035f, .15f), turquoise);
            }
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, .96f, .17f),
                new Vector3(.49f, .09f, .065f), bright);
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, .96f, .21f),
                new Vector3(.11f, .09f, .035f), blue);
            foreach (var leg in new[] { legL, legR })
            {
                OutfitPart(PrimitiveType.Cube, leg, new Vector3(0, -.12f, 0),
                    new Vector3(.2f, .09f, .21f), gold);
                OutfitPart(PrimitiveType.Cube, leg, new Vector3(0, -.48f, .015f),
                    new Vector3(.21f, .075f, .22f), blue);
            }
        }

        void BuildMummy(Color bandage, Color highlight)
        {
            OutfitPart(PrimitiveType.Sphere, root, new Vector3(0, 1.7f, 0),
                new Vector3(.305f, .215f, .305f), bandage);

            // Layered linen wraps cover the front, flanks and back instead of a flat chest decal.
            for (int i = 0; i < 6; i++)
            {
                float y = 1.08f + i * .072f;
                Color stripe = i % 2 == 0 ? highlight : bandage;
                float tilt = i % 2 == 0 ? 7f : -7f;
                OutfitPart(PrimitiveType.Cube, root, new Vector3(0, y, .178f),
                    new Vector3(.44f, .045f, .04f), stripe, new Vector3(0, 0, tilt));
                OutfitPart(PrimitiveType.Cube, root, new Vector3(-.222f, y, 0),
                    new Vector3(.04f, .045f, .31f), stripe, new Vector3(tilt, 0, 0));
                OutfitPart(PrimitiveType.Cube, root, new Vector3(.222f, y, 0),
                    new Vector3(.04f, .045f, .31f), stripe, new Vector3(-tilt, 0, 0));
                OutfitPart(PrimitiveType.Cube, root, new Vector3(0, y, -.16f),
                    new Vector3(.42f, .045f, .035f), stripe, new Vector3(0, 0, -tilt));
            }

            // Wrapped skull cap and layered face bands with a visible eye opening.
            for (int i = 0; i < 4; i++)
            {
                float y = 1.58f + i * .045f;
                OutfitPart(PrimitiveType.Cube, root, new Vector3(0, y, .205f),
                    new Vector3(.27f - i * .018f, .035f, .035f),
                    i % 2 == 0 ? highlight : bandage,
                    new Vector3(0, 0, i % 2 == 0 ? 5f : -5f));
            }
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.66f, .238f),
                new Vector3(.205f, .035f, .018f), new Color(.025f, .035f, .04f));
            OutfitPart(PrimitiveType.Cube, root, new Vector3(0, 1.74f, -.02f),
                new Vector3(.31f, .09f, .27f), bandage);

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
            hasJumpTrigger = false;
            hasHitTrigger = false;
            hasHurtTrigger = false;
            hasDeadTrigger = false;
            hasAnimSpeed = false;

            if (realAnimator == null) return;

            foreach (AnimatorControllerParameter parameter in realAnimator.parameters)
            {
                if (parameter.nameHash == AnimSpeedHash) hasAnimSpeed = true;
                if (parameter.type != AnimatorControllerParameterType.Trigger)
                    continue;

                switch (parameter.name)
                {
                    case "Fire": hasFireTrigger = true; break;
                    case "Jump": hasJumpTrigger = true; break;
                    case "Hit": hasHitTrigger = true; break;
                    case "Hurt": hasHurtTrigger = true; break;
                    case "Dead": hasDeadTrigger = true; break;
                }
            }
        }

        public void PlayFireAnimation()
        {
            if (realAnimator != null && realAnimator.isActiveAndEnabled && hasFireTrigger)
                realAnimator.SetTrigger("Fire");
        }

        void PlayRealTrigger(string trigger, bool available)
        {
            if (available && realAnimator != null &&
                realAnimator.isActiveAndEnabled)
                realAnimator.SetTrigger(trigger);
        }

        void OnPlayerJumped()
        {
            if (playerHealth != null && playerHealth.IsDead) return;
            PlayRealTrigger("Jump", hasJumpTrigger);
        }

        void OnPlayerHealthChanged(Health health)
        {
            if (health == null) return;

            if (health.health < observedHealth && !health.IsDead)
            {
                if (hasHitTrigger)
                    PlayRealTrigger("Hit", true);
                else
                    PlayRealTrigger("Hurt", hasHurtTrigger);
            }

            observedHealth = health.health;
        }

        void OnPlayerDied(Health health, GameObject source)
        {
            if (playerDeathAnimationPlayed) return;

            playerDeathAnimationPlayed = true;
            PlayRealTrigger("Dead", hasDeadTrigger);
        }

        void OnDestroy()
        {
            if (pc != null)
                pc.Jumped -= OnPlayerJumped;

            if (playerHealth != null)
            {
                playerHealth.Changed -= OnPlayerHealthChanged;
                playerHealth.Died -= OnPlayerDied;
            }
        }


        public void SetVisible(bool v)
        {
            visible = v;
            // If the imported character has no extracted arm mesh, show only the
            // procedural forearms in first-person instead of leaving the player weapon floating.
            if (fallbackFirstPersonArmRenderers != null)
            {
                // The procedural character is also the only visible body when the
                // imported Humanoid prefab is unavailable. Keep its arms visible
                // in first-person in that fallback path as well.
                bool useFallbackArms = !v &&
                    (!usingRealModel || firstPersonArmsRenderers == null ||
                     firstPersonArmsRenderers.Length == 0);
                for (int i = 0; i < fallbackFirstPersonArmRenderers.Length; i++)
                    if (fallbackFirstPersonArmRenderers[i] != null)
                    {
                        fallbackFirstPersonArmRenderers[i].enabled = useFallbackArms;
                        fallbackFirstPersonArmRenderers[i].shadowCastingMode =
                            UnityEngine.Rendering.ShadowCastingMode.Off;
                        fallbackFirstPersonArmRenderers[i].receiveShadows = false;
                    }
            }
            if (rends == null) return;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                bool isFirstPersonArm = false;
                if (firstPersonArmsRenderers != null)
                    for (int a = 0; a < firstPersonArmsRenderers.Length; a++)
                        if (r == firstPersonArmsRenderers[a]) { isFirstPersonArm = true; break; }
                bool isFallbackFirstPersonArm = false;
                if (fallbackFirstPersonArmRenderers != null)
                    for (int a = 0; a < fallbackFirstPersonArmRenderers.Length; a++)
                        if (r == fallbackFirstPersonArmRenderers[a]) { isFallbackFirstPersonArm = true; break; }

                if (isFirstPersonArm || isFallbackFirstPersonArm)
                {
                    r.enabled = !v;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                else
                {
                    r.enabled = true;
                    r.shadowCastingMode = v
                        ? UnityEngine.Rendering.ShadowCastingMode.On
                        : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                }
            }
        }

        void Update()
        {
            if (pc == null || root == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float stanceSpeed = pc.stance == Stance.Prone ? pc.proneSpeed :
                pc.stance == Stance.Crouch ? pc.crouchSpeed :
                pc.sprinting ? pc.sprintSpeed : pc.walkSpeed;
            float maxAnimationSpeed = Mathf.Max(.01f, stanceSpeed * pc.speedMultiplier);
            float targetMove = Mathf.Clamp01(pc.HorizontalSpeed / maxAnimationSpeed);

            movementBlend = Mathf.MoveTowards(
                movementBlend, targetMove, dt * (targetMove > movementBlend ? 5f : 7f)
            );

            // طول الخطوة الكاملة (م) حسب الوضعية: يطابق سرعة الرجلين مع سرعة الحركة الفعلية فلا تنزلق القدمان.
            // اتجاه الحركة بالنسبة للجذع: أمام/جانب/خلف. الخلف يُشغَّل الأنيميشن عكسياً (مشي للخلف).
            Vector2 mi = pc.MoveInput;
            if (movementBlend > .1f && mi.sqrMagnitude > .04f && pc.stance != Stance.Prone)
            {
                float ang = Mathf.Atan2(mi.x, mi.y) * Mathf.Rad2Deg;
                reverseAnim = Mathf.Abs(ang) > 105f;
                if (reverseAnim) ang -= Mathf.Sign(ang) * 180f;
                legYawTarget = Mathf.Clamp(ang, -55f, 55f);
            }
            else { legYawTarget = 0f; reverseAnim = false; }
            legYaw = Mathf.MoveTowardsAngle(legYaw, legYawTarget, 420f * dt);

            float cycleLen = pc.stance == Stance.Prone ? 1.0f :
                pc.stance == Stance.Crouch ? 1.5f :
                pc.sprinting ? 3.0f : 2.3f;
            float cycleSpeed = pc.HorizontalSpeed * (Mathf.PI * 2f / cycleLen);

            phase += dt * cycleSpeed;

            if (realAnimator != null)
            {
                realAnimator.SetFloat(MoveSpeedHash, movementBlend * (pc.sprinting ? 1f : .55f), .12f, dt);
                // سرعة الأنيميشن تتبع السرعة الفعلية لتقليل انزلاق القدمين.
                float animTarget = pc.HorizontalSpeed > .3f
                    ? Mathf.Clamp(pc.HorizontalSpeed / maxAnimationSpeed, .65f, 1.25f) : 1f;
                realAnimator.speed = Mathf.Lerp(realAnimator.speed, animTarget, 1f - Mathf.Exp(-10f * dt));
                // المشي للخلف: معامل سرعة في الـ Controller (سرعة الـ Animator نفسها لا تقبل السالب).
                if (hasAnimSpeed) realAnimator.SetFloat(AnimSpeedHash, reverseAnim ? -1f : 1f);
                // لا توجد حركة زحف: نثبّت وضعية الوقوف بدل أن تركض الساقان والجندي منبطح.
                if (pc.stance == Stance.Prone) realAnimator.SetFloat(MoveSpeedHash, 0f);
            }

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
            float targetLean = -sideInput * movementBlend * 2f;

            lean = Mathf.Lerp(
                lean, targetLean, 1f - Mathf.Exp(-7f * dt)
            );

            float proneAngle = 80f * proneBlend;
            // المجسم الحقيقي ينحني بعظامه (ApplyCrouchPose)؛ البديل الإجرائي فقط يُضغط.
            float crouchScale = usingRealModel && HasArmRig ? 1f : 1f - .28f * crouchBlend;

            Quaternion targetRootRotation = Quaternion.Euler(
                proneAngle, 0f, -lean * (1f - proneBlend)
            );

            root.localRotation = Quaternion.Slerp(
                root.localRotation,
                targetRootRotation,
                1f - Mathf.Exp(-7f * dt)
            );

            // Keep the pelvis stable; foot motion comes from the locomotion animation.
            root.localPosition = Vector3.zero;
            // منبطحاً: نوسّط الجسم على موضع اللاعب ونرفعه قليلاً كي لا يغوص في الأرض.
            root.localPosition += new Vector3(0f, .17f, -.85f) * proneBlend;
            if (usingRealModel && realModelRoot != null)
            {
                if (groundSnap == null) groundSnap = realModelRoot.GetComponent<CharGroundSnap>();
                if (groundSnap != null) groundSnap.suspended = proneBlend > .01f || Quaternion.Angle(root.localRotation, Quaternion.identity) > 5f;
            }

            root.localScale = new Vector3(
                1f,
                crouchScale,
                1f
            );

            // GLB الحالي مجسم ثابت بلا هيكل عظمي؛ نضيف حركة جسم مرئية
            // حتى لا يبقى الجندي منزلقاً أثناء المشي والانحناء.
            if (usingRealModel && realModelRoot != null)
            {
                realModelRoot.localRotation = realModelBaseRotation *
                    Quaternion.Euler(0f, 0f, -lean * .45f);
            }
        }
    }
}
