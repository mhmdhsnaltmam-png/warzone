using UnityEngine;

namespace WarZone
{
    /// نموذج جندي إجرائي مع حركة تدريجية للمشي والجري والانحناء والانبطاح.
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
        internal Transform CompanionShoulder => boneLUpper;
        public bool BodyVisible => visible;
        Renderer[] rends;
        Renderer[] realModelRenderers;
        SkinnedMeshRenderer[] firstPersonArmsRenderers;
        Transform realModelRoot;
        Animator realAnimator;
        bool hasFireTrigger;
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
                "PlayerSoldier", root, 1.8f, out realAnimator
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
                GlbLoader.Spawn("Enemy_Soldier", 1.8f, root, root.position, root.eulerAngles.y, false, true);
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

        Transform fingerIndex,fingerTip,thumbBase,thumbTip;
        void CacheRigBones()
        {
            fingerIndex=fingerTip=thumbBase=thumbTip=null;
            boneChest = boneRUpper = boneRLower = boneRHand = boneLUpper = boneLLower = boneLHand = null;
            boneHips = boneSpine = null;
            boneHead = boneLThigh = boneLCalf = boneLFoot = boneRThigh = boneRCalf = boneRFoot = null;
            if (!usingRealModel || realAnimator == null || !realAnimator.isHuman) return;
            boneHips = realAnimator.GetBoneTransform(HumanBodyBones.Hips);
            boneSpine = realAnimator.GetBoneTransform(HumanBodyBones.Spine);
            fingerIndex=realAnimator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            fingerTip=realAnimator.GetBoneTransform(HumanBodyBones.RightIndexDistal);
            thumbBase=realAnimator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
            thumbTip=realAnimator.GetBoneTransform(HumanBodyBones.RightThumbDistal);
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
            bool align = !pc.Dropping && !playerDeathAnimationPlayed;
            if (align) AlignPelvis(root, boneHips, boneLThigh, boneRThigh);
            ApplyCrouchPose();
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
        internal static float SlingDepth(int outfit) => outfit>=5 && outfit<=15 ? .325f : .24f;

        internal void CastGesture(Quaternion aim,float progress,byte skill)
        {
            if(!HasArmRig) return;
            PoseGesture(aim,progress,skill,boneRUpper,boneRLower,boneRHand,boneLUpper,boneLLower,boneLHand,
                fingerIndex,fingerTip,thumbBase,thumbTip);
        }

        internal static void PoseGesture(Quaternion aim,float progress,byte skill,
            Transform boneRUpper,Transform boneRLower,Transform boneRHand,
            Transform boneLUpper,Transform boneLLower,Transform boneLHand,
            Transform fingerIndex,Transform fingerTip,Transform thumbBase,Transform thumbTip)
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
            SolveTwoBone(boneLUpper,boneLLower,boneLHand,
                boneLUpper.position+aim*new Vector3(-.18f,-.37f+.08f*sweep,.19f+.085f*Mathf.Sin(progress*Mathf.PI)),aim*Vector3.left,lift);
            if(!fingerIndex || !fingerTip || !thumbBase || !thumbTip) return;

            Vector3 fingers=fingerIndex.position-boneRHand.position;
            if(fingers.sqrMagnitude<.000001f) return;
            Vector3 direction=skill==8 ? new Vector3(-sweep,.95f,.45f) :
                skill==6 ? new Vector3(0,.36f,1) : new Vector3(-.15f,1,.2f);
            Quaternion raise=Quaternion.FromToRotation(fingers,aim*direction);
            boneRHand.rotation=Quaternion.Slerp(Quaternion.identity,raise,lift)*boneRHand.rotation;
            Vector3 meet=(fingerTip.position+thumbTip.position)*.5f;
            float pinch=skill==8 ? lift*(1-sweep) : skill==5 ? lift*.68f : 0;
            TurnFinger(fingerIndex,fingerTip,meet,pinch);
            TurnFinger(thumbBase,thumbTip,meet,pinch);
        }

        static void TurnFinger(Transform start,Transform tip,Vector3 target,float weight)
        {
            Vector3 from=tip.position-start.position,to=target-start.position;
            if(from.sqrMagnitude<.000001f || to.sqrMagnitude<.000001f) return;
            var delta=Quaternion.FromToRotation(from,to);
            start.rotation=Quaternion.RotateTowards(Quaternion.identity,delta,55*weight)*start.rotation;
        }

        internal void ShowCastArms(bool show)
        {
            if(firstPersonArmsRenderers==null) return;
            foreach(var arm in firstPersonArmsRenderers)
            {
                if(!arm) continue;
                if(arm.enabled!=show) arm.enabled=show;
                if(currentOutfit>=5) arm.forceRenderingOff=!show;
            }
        }

        internal static void Grip(Transform upper,Transform lower,Transform hand,Vector3 grip,Quaternion aim,float side,float weight)
        {
            if(!upper || !lower || !hand) return;
            Vector3 wrist=grip+aim*new Vector3(side*.035f,-.02f,-.065f);
            SolveTwoBone(upper,lower,hand,wrist,aim*Vector3.right*(side*.55f)+Vector3.down,weight);
        }

        public void ApplyArmIK(Vector3 rightGrip, Vector3 leftGrip, Quaternion gunRot, float weight)
        {
            if (!HasArmRig || weight <= .001f) return;
            Grip(boneRUpper,boneRLower,boneRHand,rightGrip,gunRot,1f,weight);
            Grip(boneLUpper,boneLLower,boneLHand,leftGrip,gunRot,-1f,weight);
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

        // Keep ID 1 retired so old saves still map to the default soldier.
        internal static int NormalizeOutfit(int id) => id >= 2 && id <= 15 ? id : 0;

        internal static string OutfitName(int outfit)
        {
            if (outfit >= 5 && outfit <= 15) return "Wardrobe/" + outfit;
            switch (outfit)
            {
                case 2: return "WhiteMummyOutfit";
                case 3: return "YellowMummyOutfit";
                case 4: return "TacticalOutfit";
                default: return "PlayerSoldier";
            }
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
            hasFireTrigger = false;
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
                    case "Fire": hasFireTrigger = true; break;
                    case "Jump": hasJumpTrigger = true; break;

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
            JumpParity = !JumpParity;
            PlayRealTrigger("Jump", hasJumpTrigger);
        }

        void OnPlayerHealthChanged(Health health)
        {
            if (health == null) return;

            if (playerDeathAnimationPlayed && !health.IsDead)
            {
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

        internal static void DriveGait(Animator realAnimator, PlayerController pc, float speed, bool prone,
            bool reverseAnim, bool hasAnimSpeed, float dt)
        {
            float walk = Mathf.Max(.1f, pc != null ? pc.walkSpeed : 3.8f);
            float gait = speed <= walk ? .5f * speed / walk :
                .5f + .5f * Mathf.InverseLerp(walk, pc != null ? pc.sprintSpeed : 6.6f, speed);
            realAnimator.SetFloat(MoveSpeedHash, gait, .065f, dt);
            // سرعة الأنيميشن تتبع السرعة الفعلية لتقليل انزلاق القدمين.
            float animTarget = speed > .1f ? Mathf.Lerp(.76f, 1f, Mathf.Clamp01(speed / walk)) : 1f;
            realAnimator.speed = Mathf.Lerp(realAnimator.speed, animTarget, 1f - Mathf.Exp(-10f * dt));
            // المشي للخلف: معامل سرعة في الـ Controller (سرعة الـ Animator نفسها لا تقبل السالب).
            if (hasAnimSpeed) realAnimator.SetFloat(AnimSpeedHash, reverseAnim ? -1f : 1f);
            // لا توجد حركة زحف: نثبّت وضعية الوقوف بدل أن تركض الساقان والجندي منبطح.
            if (prone) realAnimator.SetFloat(MoveSpeedHash, 0f);
        }

        void Update()
        {
            if (pc == null || root == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            impact = Mathf.MoveTowards(impact, 0f, dt * 5f);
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
            Vector2 mi = pc.TravelDirection;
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
            float cycleSpeed = pc.HorizontalSpeed * (Mathf.PI * 2f / cycleLen);

            phase = Mathf.Repeat(phase + dt * cycleSpeed, 2f * Mathf.PI);

            if (realAnimator != null)
            {
                DriveGait(realAnimator, pc, pc.Dropping ? 0f : pc.HorizontalSpeed, pc.stance == Stance.Prone, reverseAnim, hasAnimSpeed, dt);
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
