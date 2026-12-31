using UnityEngine;

namespace WarZone
{
    /// نموذج جندي إجرائي مع حركة تدريجية للمشي والجري والانحناء والانبطاح.
    [DefaultExecutionOrder(30)]
    public class SoldierModel : MonoBehaviour
    {
        internal const float ProneAngle = 88f;
        internal static readonly Vector3 ProneOffset = new Vector3(0f,.115f,-.85f);
        static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        PlayerController pc;

        Transform root, legL, legR, armL, armR;
        public Transform WeaponAnchor { get; private set; }
        public Transform CarryBone => boneChest != null ? boneChest : boneSpine;
        public Transform CarryHips => boneHips;
        Quaternion backBasis;
        internal Pose CarryPose => BackPose(root ? root : transform, CarryBone, backBasis);
        internal Transform CompanionShoulder => boneLUpper;
        public bool BodyVisible => visible;
        Renderer[] rends;
        Renderer[] realModelRenderers;
        SkinnedMeshRenderer[] firstPersonArmsRenderers;
        Transform realModelRoot;
        internal Animator DanceAnimator => playerDeathAnimationPlayed ? null : realAnimator;
        Animator realAnimator;
        readonly FirstPersonViewFix viewArms = new FirstPersonViewFix();
        bool showViewArms;
        internal float FireKick { get; private set; }
        bool hasJumpTrigger;
        float impact;
        internal bool JumpParity { get; private set; }
        internal bool HitParity { get; private set; }
        bool hasDeadTrigger;
        Health playerHealth;
        float observedHealth;
        bool playerDeathAnimationPlayed;
        Quaternion realModelBaseRotation;
        bool usingRealModel;
        string realModelName = "PlayerSoldier";
        bool visible = true;
        int currentOutfit;
        public int CurrentOutfit => currentOutfit;


        Quaternion armLBase, armRBase;
        float phase;
        float movementBlend;
        float crouchBlend;
        float proneBlend;
        internal float ProneBlend => proneBlend;
        float lean;
        GaitResponse gait;
        internal float AirCarry => gait.Carry;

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

            legL = Pivot("LegL", new Vector3(-.12f, .9f, 0));
            legR = Pivot("LegR", new Vector3(.12f, .9f, 0));

            armL = Pivot("ArmL", new Vector3(-.3f, 1.42f, 0));
            armR = Pivot("ArmR", new Vector3(.3f, 1.42f, 0));

            armLBase = Quaternion.Euler(-75f, 0f, 20f);
            armRBase = Quaternion.Euler(-80f, 0f, 0f);

            armL.localRotation = armLBase;
            armR.localRotation = armRBase;

            // نقطة إمساك السلاح عند اليد اليمنى للنموذج الإجرائي.
            WeaponAnchor = new GameObject("RightHandWeaponAnchor").transform;
            WeaponAnchor.SetParent(armR, false);
            WeaponAnchor.localPosition = new Vector3(0f, -.48f, .08f);
            WeaponAnchor.localRotation = Quaternion.identity;

            GameObject realSoldier = Phase1CharacterFactory.Attach(
                "PlayerSoldier", root, Phase1CharacterFactory.StandingHeight, out realAnimator
            );
            if (realSoldier != null)
            {
                usingRealModel = true;
                CacheRealAnimatorTriggers();
                realModelRoot = realSoldier.transform;
                realModelBaseRotation = realModelRoot.localRotation;
                realModelRenderers = realSoldier.GetComponentsInChildren<Renderer>();
                CacheFirstPersonArms();
                RefreshWeaponAnchor();
            }
            else
            {
                GlbLoader.Spawn("Enemy_Soldier", Phase1CharacterFactory.StandingHeight, root, root.position, root.eulerAngles.y, false, true);
            }
            SetOutfit(PlayerPrefs.GetInt("soldier_outfit", 0));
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
            showViewArms = false;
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

        PowerHands powerHands;
        void CacheRigBones()
        {
            viewArms.Restore();
            powerHands=null;
            boneChest = boneRUpper = boneRLower = boneRHand = boneLUpper = boneLLower = boneLHand = null;
            boneHips = boneSpine = null;
            boneHead = boneLThigh = boneLCalf = boneLFoot = boneRThigh = boneRCalf = boneRFoot = null;
            if (!usingRealModel || realAnimator == null || !realAnimator.isHuman) return;
            boneHips = realAnimator.GetBoneTransform(HumanBodyBones.Hips);
            boneSpine = realAnimator.GetBoneTransform(HumanBodyBones.Spine);
            powerHands = new PowerHands(realAnimator);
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
            backBasis = BindBack(root, CarryBone, boneHips, boneLUpper, boneRUpper);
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
        public void ApplyAimPose(float pitch, float weight, bool aiming = false)
        {
            if (pc == null || Time.deltaTime <= 0f) return;   // أثناء الإيقاف لا تتحدث العظام فلا نكرر التعديل
            bool align = !pc.Dropping && !playerDeathAnimationPlayed;
            if (align) AlignPelvis(root, boneHips, boneLThigh, boneRThigh);
            if (proneBlend > .05f && movementBlend > .01f)
                Crawl(pc.transform, phase, proneBlend * movementBlend, boneLThigh, boneLCalf,
                    boneLFoot, boneRThigh, boneRCalf, boneRFoot);
            StraightenTorso();
            // التفاف الساقين نحو اتجاه الحركة (مثل ببجي): الجذع يبقى باتجاه الكاميرا والساقان تتجهان للحركة.
            if (boneHips != null && boneSpine != null && Mathf.Abs(legYaw) > .5f)
            {
                Quaternion twist = Quaternion.AngleAxis(legYaw, pc.transform.up);
                boneHips.rotation = twist * boneHips.rotation;
                boneSpine.rotation = Quaternion.Inverse(twist) * boneSpine.rotation;
            }
            if (!playerDeathAnimationPlayed)
                gait.Pose(pc.transform,boneHips,boneChest,boneLThigh,boneLCalf,boneLFoot,
                    boneRThigh,boneRCalf,boneRFoot,crouchBlend,proneBlend,aiming ? 1f : 0f);
            if (align && proneBlend < .05f)
                AlignJacket(pc.transform,boneSpine,boneLUpper,boneRUpper);
            if (boneChest == null) return;
            float tilt = -3f * impact + Mathf.Clamp(pitch, -60f, 60f) * .45f * weight;
            boneChest.rotation = Quaternion.AngleAxis(tilt, pc.transform.right) * boneChest.rotation;
        }

        // Use the visual frame so that prone pitch is not mistaken for a turn.
        // Measure before the intentional strafe twist and before planting crouched feet.
        internal static void AlignPelvis(Transform frame, Transform hips, Transform left, Transform right)
        {
            if (!frame || !hips || !left || !right) return;
            Vector3 axis = frame.InverseTransformDirection(right.position - left.position);
            if (axis.x * axis.x + axis.z * axis.z < .0025f) return;
            float yaw = Mathf.Atan2(-axis.z, axis.x) * Mathf.Rad2Deg;
            float correction = FacingCorrection(yaw, 12f);
            if (Mathf.Abs(correction) > .01f)
                hips.rotation = Quaternion.AngleAxis(correction, frame.up) * hips.rotation;
        }

        // Allow gait sway. Fade the residual to zero for side-facing or reversed rigs.
        static float FacingCorrection(float yaw, float limit)
        {
            float sway = Mathf.Clamp(yaw, -limit, limit);
            return sway * (1f - Mathf.InverseLerp(limit, 90f, Mathf.Abs(yaw))) - yaw;
        }

        internal static void AlignJacket(Transform actor, Transform spine, Transform left, Transform right)
        {
            if (!actor || !spine || !left || !right) return;
            Vector3 axis = actor.InverseTransformDirection(right.position - left.position);
            float width = axis.x * axis.x + axis.z * axis.z;
            if (width < .01f) return;
            float yaw = Mathf.Atan2(-axis.z, axis.x) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(axis.y, Mathf.Sqrt(width)) * Mathf.Rad2Deg;
            float yawFix = FacingCorrection(yaw, 8f);
            float rollFix = Mathf.Clamp(Mathf.Clamp(roll, -3f, 3f) - roll, -25f, 25f);
            if (Mathf.Abs(yawFix) + Mathf.Abs(rollFix) < .01f) return;
            Vector3 forward = Quaternion.AngleAxis(yaw, actor.up) * actor.forward;
            spine.rotation = Quaternion.AngleAxis(yawFix, actor.up)
                * Quaternion.AngleAxis(rollFix, forward) * spine.rotation;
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
        internal static void Crawl(Transform actor, float cycle, float weight,
            Transform lt, Transform lc, Transform lf, Transform rt, Transform rc, Transform rf)
        {
            if (lt == null || lc == null || lf == null || rt == null || rc == null || rf == null) return;
            float stride = Mathf.Sin(cycle);
            CrawlLeg(actor, lt, lc, lf, -1f, .5f + .5f * stride, weight);
            CrawlLeg(actor, rt, rc, rf, 1f, .5f - .5f * stride, weight);
        }

        static void CrawlLeg(Transform actor, Transform thigh, Transform calf, Transform foot,
            float side, float pull, float weight)
        {
            var rotation = foot.rotation;
            Vector3 target = foot.position + actor.forward * (.21f * pull)
                + actor.right * (side * (.07f + .1f * pull)) + Vector3.up * (.04f * pull);
            SolveTwoBone(thigh, calf, foot, target, actor.right * side + Vector3.up * .1f, weight);
            foot.rotation = rotation;
        }

        /// يثبّت اليد اليمنى على مقبض السلاح واليسرى على الحامل الأمامي مع كوع طبيعي.
        // GunModels centers the mesh at Pivot, while the root is near the grip.
        internal static Vector3 SlingCenter(Transform model)
        {
            var pivot = model.Find("Pivot");
            return pivot != null ? pivot.localPosition : Vector3.zero;
        }

        // Calibrate once per outfit. Humanoid chest bones have different local axes.
        internal static Quaternion BindBack(Transform frame, Transform chest, Transform hips,
            Transform leftArm, Transform rightArm)
        {
            if (!chest) return Quaternion.identity;
            Vector3 up = hips ? chest.position - hips.position : frame.up;
            Vector3 right = leftArm && rightArm ? rightArm.position - leftArm.position : frame.right;
            Vector3 forward = Vector3.Cross(right, up);
            Quaternion basis = forward.sqrMagnitude > .000001f ? Quaternion.LookRotation(forward, up) : frame.rotation;
            return Quaternion.Inverse(chest.rotation) * basis;
        }

        internal static Pose BackPose(Transform frame, Transform chest, Quaternion basis)
        {
            return chest ? new Pose(chest.position, chest.rotation * basis)
                : new Pose(frame.TransformPoint(Vector3.up * 1.2f), frame.rotation);
        }

        internal static void PlaceSling(Transform mount, Vector3 center, Pose pose, int outfit, int bagIndex)
        {
            Vector3 back = -pose.forward;
            bool packed = bagIndex >= 0;
            float depth = SlingDepth(outfit);
            // Match the pack anchor and clear its outer face.
            // Outer Z of Sakura is .2046 m, Ice/Dragon .2264 m, all scaled by .95.
            if (packed) depth = depth * .38f + (bagIndex == 2 ? .2046f : .2264f) * .95f + .055f;
            Vector3 target = pose.position + pose.up * (packed ? .27f : .22f) + back * depth;
            Vector3 axis = pose.up - pose.right * .62f;
            // Rest the broad side on the pack, with the magazine parallel to the back.
            Quaternion rotation = Quaternion.LookRotation(axis, packed ? Vector3.Cross(axis, back) : back);
            mount.SetPositionAndRotation(target - rotation * Vector3.Scale(center, mount.localScale), rotation);
        }

        internal static float SlingDepth(int outfit) => NormalizeOutfit(outfit) != 0 ? .325f : .24f;

        internal void CastGesture(Quaternion aim,float progress,byte skill)
        {
            if(!HasArmRig) return;
            PoseGesture(aim,progress,skill,boneRUpper,boneRLower,boneRHand,boneLUpper,boneLLower,boneLHand,
                powerHands);
        }

        internal static void PoseGesture(Quaternion aim,float progress,byte skill,
            Transform boneRUpper,Transform boneRLower,Transform boneRHand,
            Transform boneLUpper,Transform boneLLower,Transform boneLHand,
            PowerHands hands)
        {
            if(!boneRUpper || !boneRLower || !boneRHand || !boneLUpper || !boneLLower || !boneLHand) return;
            float lift=Mathf.SmoothStep(0,1,progress/.28f)*Mathf.SmoothStep(0,1,(1-progress)/.16f);
            float sweep=Mathf.SmoothStep(0,1,(progress-.43f)/.39f);
            Vector3 offset=new Vector3(.19f-.52f*sweep,.11f,.36f+.1f*Mathf.Sin(sweep*Mathf.PI));
            float phase=progress*Mathf.PI*2;
            switch(skill)
            {
                case 2: offset=new Vector3(.08f+.115f*Mathf.Cos(phase),.06f+.10f*Mathf.Sin(phase),.39f); break;
                case 4: offset=new Vector3(.04f,.03f,.21f+.32f*sweep); break;
                case 5: offset=new Vector3(.12f-.1f*progress,.02f+.19f*progress,.5f-.21f*progress); break;
                case 6: offset=new Vector3(.07f,.29f-.23f*sweep,.32f+.17f*sweep); break;
                case 7: offset=new Vector3(.14f*Mathf.Cos(phase),.08f-.14f*Mathf.Sin(phase),.39f); break;
            }
            SolveTwoBone(boneRUpper,boneRLower,boneRHand,boneRUpper.position+aim*offset,
                aim*new Vector3(.6f,-1,0),lift);
            Vector3 support = new Vector3(-.09f,-.12f,.31f);
            switch (skill)
            {
                case 2: support = new Vector3(-offset.x,-offset.y,.35f); break;
                case 4: support = new Vector3(-.04f,.03f,offset.z); break;
                case 5: support = new Vector3(-offset.x,offset.y,offset.z); break;
                case 6: support = new Vector3(.09f,-.18f,.25f); break;
                case 7: support = new Vector3(-offset.x,-offset.y,.4f); break;
                case 8: support = new Vector3(.13f-.25f*sweep,-.08f,.26f); break;
            }
            SolveTwoBone(boneLUpper,boneLLower,boneLHand,boneLUpper.position+aim*support,
                aim*new Vector3(-.6f,-1,0),lift);
            hands?.Animate(boneRHand,boneLHand,aim,skill,progress,lift);
        }

        internal void ShowFirstPersonArms(bool show)
        {
            show = show && !visible && !playerDeathAnimationPlayed && HasArmRig &&
                firstPersonArmsRenderers != null && firstPersonArmsRenderers.Length > 0;
            if (!show) viewArms.Restore();
            if (showViewArms == show) return;
            showViewArms = show;
            if(firstPersonArmsRenderers==null) return;
            foreach(var arm in firstPersonArmsRenderers)
            {
                if(!arm) continue;
                arm.enabled = show;
                arm.forceRenderingOff = !show;
                // These sleeves follow the camera beyond the original body bounds.
                arm.updateWhenOffscreen = show;
            }
        }

        static Vector3 Wrist(Vector3 grip, Quaternion aim, float side) =>
            grip + aim * new Vector3(side * .035f, -.02f, -.065f);

        // Keep the support point inside this avatar's reach. Moving the gun
        // with both grips preserves its shape even for short-armed outfits.
        internal static Vector3 HoldOrigin(Vector3 right, Vector3 left, float reach, Quaternion aim,
            WeaponStats stats, Vector3 support, float prone)
        {
            float depth = stats.stockLen > .01f ? .08f + stats.stockLen : .36f;
            if (Arsenal.Blade(stats.series)) depth = .29f;
            Vector3 origin = right + aim * new Vector3(-.035f, .02f, depth) + Vector3.up * (.14f * prone);
            if (reach <= .02f) return origin;
            Vector3 offset = Wrist(origin + aim * support, aim, -1f) - left;
            return origin + (Vector3.ClampMagnitude(offset, reach) - offset);
        }

        internal Vector3 HoldOrigin(Quaternion aim, WeaponStats stats, Vector3 support) =>
            HoldOrigin(RightShoulderPosition, boneLUpper.position, powerHands.LeftReach, aim, stats, support, proneBlend);

        internal static void Grip(Transform upper, Transform lower, Transform hand, Vector3 grip, Quaternion aim, float side)
        {
            if (!upper || !lower || !hand) return;
            SolveTwoBone(upper, lower, hand, Wrist(grip, aim, side), aim * new Vector3(side * .55f, -1f, 0f), 1f);
        }

        internal void ApplyArmIK(Vector3 rightGrip, Vector3 leftGrip, Quaternion gunRot,
            bool pistol, float support, Transform view)
        {
            if (!HasArmRig || powerHands == null) return;
            if (view && showViewArms && powerHands.RightReach > .02f && powerHands.LeftReach > .02f)
                viewArms.Place(view, boneRUpper, boneLUpper,
                    Wrist(rightGrip, gunRot, 1f), Wrist(leftGrip, gunRot, -1f), powerHands);
            Grip(boneRUpper, boneRLower, boneRHand, rightGrip, gunRot, 1f);
            Grip(boneLUpper, boneLLower, boneLHand, leftGrip, gunRot, -1f);
            powerHands.Hold(boneRHand, boneLHand, gunRot, pistol, support);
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

        // Keep the four-bit network field. Retired IDs resolve to the soldier.
        internal static int NormalizeOutfit(int id) => id >= 5 && id <= 14 ? id : 0;

        internal static string OutfitName(int outfit)
        {
            return NormalizeOutfit(outfit) == 0 ? "PlayerSoldier" : "Hero" + outfit;
        }

        public void SetOutfit(int outfit)
        {
            currentOutfit = NormalizeOutfit(outfit);
            PlayerPrefs.SetInt("soldier_outfit", currentOutfit);
            PlayerPrefs.Save();

            if (root == null) return;

            // عند استخدام نموذج GLB لا نضيف أشكالاً بدائية فوقه؛ نغيّر لونه
            // عبر MaterialPropertyBlock مع إبقاء خاماته وملمسها الأصلي.
            if (usingRealModel && realModelRenderers != null)
            {
                string requestedModel = OutfitName(currentOutfit);
                if (!SwapRealModel(requestedModel))
                {
                    currentOutfit = 0;
                    PlayerPrefs.SetInt("soldier_outfit", 0);
                    SwapRealModel("PlayerSoldier");
                }
                if (realModelName == "PlayerSoldier") ApplyRealOutfitTint();
                rends = realModelRenderers;
                SetVisible(visible);
                LogOutfitApplied();
                return;
            }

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
                : 0;

            Debug.Log("[SoldierModel] OUTFIT_APPLIED id=" + currentOutfit +
                " model=" + realModelName +
                " enabledRenderers=" + enabledRenderers +
                " skinned=" + skinnedRenderers +
                " firstPersonArms=" + firstPersonArms);

            if (enabledRenderers == 0)
                Debug.LogError("[SoldierModel] OUTFIT_HAS_NO_ENABLED_RENDERERS id=" + currentOutfit);
        }

        bool SwapRealModel(string name)
        {
            if (name == realModelName) return true;
            Animator animator;
            GameObject next = Phase1CharacterFactory.Attach(name, root, Phase1CharacterFactory.StandingHeight, out animator);
            if (next == null) return false;
            if (realModelRoot != null)
            {
                realModelRoot.gameObject.SetActive(false);
                Destroy(realModelRoot.gameObject);
            }
            gait = default;
            realModelName = name;
            realAnimator = animator;
            CacheRealAnimatorTriggers();
            realModelRoot = next.transform;
            groundSnap = next.GetComponent<CharGroundSnap>();
            realModelBaseRotation = realModelRoot.localRotation;
            realModelRenderers = next.GetComponentsInChildren<Renderer>();
            CacheFirstPersonArms();
            RefreshWeaponAnchor();
            return true;
        }

        void ApplyRealOutfitTint() => TintOutfit(realModelRenderers, currentOutfit);

        internal static void TintOutfit(Renderer[] realModelRenderers, int currentOutfit)
        {
            Color tint = currentOutfit == 2 ? new Color(1f, .98f, .9f, 1f) :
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

        Transform Pivot(string n, Vector3 lp)
        {
            var t = new GameObject(n).transform;
            t.SetParent(root, false);
            t.localPosition = lp;
            return t;
        }

        void CacheRealAnimatorTriggers()
        {
            hasJumpTrigger = false;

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
                    case "Jump": hasJumpTrigger = true; break;

                    case "Dead": hasDeadTrigger = true; break;
                }
            }
        }

        // The imported Fire clip moves the hips and feet. Drive only the
        // weapon and its two IK targets while locomotion keeps the lower body.
        public void PlayFireAnimation() => FireKick = 1f;
        internal void ResetFireAnimation() => FireKick = 0f;

        void PlayRealTrigger(string trigger, bool available)
        {
            if (available && realAnimator != null &&
                realAnimator.isActiveAndEnabled)
                realAnimator.SetTrigger(trigger);
        }

        void OnDisable()
        {
            gait = default;
            ShowFirstPersonArms(false);
            ResetFireAnimation();
        }

        void OnPlayerJumped()
        {
            if (playerHealth != null && playerHealth.IsDead) return;
            JumpParity = !JumpParity;
            PlayRealTrigger("Jump", hasJumpTrigger);
        }

        void OnPlayerHealthChanged(Health health)
        {
            if (health == null) return;

            if (playerDeathAnimationPlayed && !health.IsDead)
            {
                gait = default;
                playerDeathAnimationPlayed = false;
                if (realAnimator != null && realAnimator.isActiveAndEnabled &&
                    realAnimator.runtimeAnimatorController != null) realAnimator.Rebind();
            }
            if (health.health < observedHealth && !health.IsDead)
            {
                // A full-body stagger interrupts the gait and can lift both feet.
                impact = 1f;
                HitParity = !HitParity;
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
            if (rends == null) return;

            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                bool isFirstPersonArm = false;
                if (firstPersonArmsRenderers != null)
                    for (int a = 0; a < firstPersonArmsRenderers.Length; a++)
                        if (r == firstPersonArmsRenderers[a]) { isFirstPersonArm = true; break; }
                if (isFirstPersonArm)
                {
                    r.enabled = !v && showViewArms;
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

        internal static void DriveGait(Animator realAnimator, PlayerController pc, float speed, bool prone,
            bool reverseAnim, bool hasAnimSpeed, float dt)
        {
            float walk = Mathf.Max(.1f, pc != null ? pc.walkSpeed : PlayerController.DefaultWalkSpeed);
            float gait = speed <= walk ? .5f * speed / walk :
                .5f + .5f * Mathf.InverseLerp(walk, pc != null ? pc.sprintSpeed : PlayerController.DefaultSprintSpeed, speed);
            // Share the same deceleration curve for local and replicated avatars.
            float previous = realAnimator.GetFloat(MoveSpeedHash);
            if (gait >= previous)
                realAnimator.SetFloat(MoveSpeedHash, gait, .065f, dt);
            else
            {
                realAnimator.SetFloat(MoveSpeedHash, GaitBlend.Release(previous,gait,dt));
            }
            // سرعة الأنيميشن تتبع السرعة الفعلية لتقليل انزلاق القدمين.
            // Beyond the last blend key the pose no longer changes. Track boost
            // speed in the locomotion clock only, with a cap for network corrections.
            float sprint = Mathf.Max(walk, pc != null ? pc.sprintSpeed : PlayerController.DefaultSprintSpeed);
            float clipSpeed = Mathf.Lerp(3.8f,6.6f,Mathf.InverseLerp(walk,sprint,speed));
            float animTarget = !prone && speed > .1f
                ? Mathf.Lerp(.56f, 1f, Mathf.Clamp01(speed / walk)) * Mathf.Clamp(speed / clipSpeed, 1f, 1.25f)
                : 1f;
            // المشي للخلف: معامل سرعة في الـ Controller (سرعة الـ Animator نفسها لا تقبل السالب).
            if (hasAnimSpeed)
            {
                // Apply cadence to the locomotion tree alone, leaving jump and combat clocks intact.
                float cadence = Mathf.Lerp(Mathf.Abs(realAnimator.GetFloat(AnimSpeedHash)),animTarget,1f-Mathf.Exp(-16f*dt));
                realAnimator.SetFloat(AnimSpeedHash, reverseAnim ? -cadence : cadence);
            }
            // لا توجد حركة زحف: نثبّت وضعية الوقوف بدل أن تركض الساقان والجندي منبطح.
            if (prone) realAnimator.SetFloat(MoveSpeedHash, 0f);
        }

        void Update()
        {
            viewArms.Restore();
            if (pc == null || root == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            FireKick = Mathf.MoveTowards(FireKick, 0f, dt * 7f);
            impact = Mathf.MoveTowards(impact, 0f, dt * 5f);
            float stanceSpeed = pc.stance == Stance.Prone ? pc.proneSpeed :
                pc.stance == Stance.Crouch ? pc.crouchSpeed :
                pc.sprinting ? pc.sprintSpeed : pc.walkSpeed;
            float maxAnimationSpeed = Mathf.Max(.01f, stanceSpeed * pc.speedMultiplier);
            // Sample the resolved controller velocity once for heading, cycle and blend.
            Vector2 mi = pc.TravelDirection;
            float measuredSpeed = mi.magnitude;
            float targetMove = Mathf.Clamp01(measuredSpeed / maxAnimationSpeed);

            movementBlend = Mathf.MoveTowards(
                movementBlend, targetMove, dt * (targetMove > movementBlend ? 5f : 7f)
            );

            // طول الخطوة الكاملة (م) حسب الوضعية: يطابق سرعة الرجلين مع سرعة الحركة الفعلية فلا تنزلق القدمان.
            // اتجاه الحركة بالنسبة للجذع: أمام/جانب/خلف. الخلف يُشغَّل الأنيميشن عكسياً (مشي للخلف).
            if (!pc.Dropping && movementBlend > .1f && mi.sqrMagnitude > .04f && pc.stance != Stance.Prone)
            {
                float ang = Mathf.Atan2(mi.x, mi.y) * Mathf.Rad2Deg;
                reverseAnim = Mathf.Abs(ang) > (reverseAnim ? 94f : 108f);
                if (reverseAnim) ang -= Mathf.Sign(ang) * 180f;
                legYawTarget = Mathf.Clamp(ang, -55f, 55f);
            }
            else { legYawTarget = 0f; reverseAnim = false; }
            legYaw = Mathf.LerpAngle(legYaw, legYawTarget, 1f - Mathf.Exp(-13f * dt));

            float cycleLen = pc.stance == Stance.Prone ? 1.0f :
                pc.stance == Stance.Crouch ? 1.5f :
                pc.sprinting ? 3.0f : 2.3f;
            float cycleSpeed = measuredSpeed * (Mathf.PI * 2f / cycleLen);

            phase = Mathf.Repeat(phase + dt * cycleSpeed, 2f * Mathf.PI);

            if (realAnimator != null)
            {
                if (pc.isActiveAndEnabled && !pc.OnTransport && !playerDeathAnimationPlayed)
                    gait.Sample(pc.transform, realAnimator, pc.GroundedNow && !pc.Dropping, pc.ChuteOpen, dt);
                else gait = default;
                DriveGait(realAnimator, pc, pc.Dropping ? 0f : measuredSpeed, pc.stance == Stance.Prone, reverseAnim, hasAnimSpeed, dt);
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
            float targetLean = currentOutfit>=5 ? 0f : -sideInput * movementBlend * 2f;

            lean = Mathf.Lerp(
                lean, targetLean, 1f - Mathf.Exp(-7f * dt)
            );

            float proneAngle = ProneAngle * proneBlend;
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
            root.localPosition += ProneOffset * proneBlend;
            if (usingRealModel && realModelRoot != null)
            {
                if (groundSnap == null) groundSnap = realModelRoot.GetComponent<CharGroundSnap>();
                if (groundSnap != null)
                {
                    groundSnap.airborne = gait.InAir || pc.Dropping;
                    groundSnap.suspended = proneBlend > .01f || Quaternion.Angle(root.localRotation, Quaternion.identity) > 5f;
                }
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
