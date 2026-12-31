using UnityEngine;

namespace WarZone
{
    // Pose the actual Humanoid chains after arm IK. Never assume a particular FBX bone roll.
    internal sealed class PowerHands
    {
        readonly Transform[] digits = new Transform[30];
        internal readonly float RightReach, LeftReach;
        readonly Quaternion rightPalm, leftPalm;
        readonly bool rightArticulated, leftArticulated;
        readonly Quaternion[] rest = new Quaternion[30];
        static readonly AnimationCurve Gather = new AnimationCurve(
            new Keyframe(0,0), new Keyframe(.25f,.48f), new Keyframe(.56f,1), new Keyframe(.92f,0));
        static readonly AnimationCurve Release = new AnimationCurve(
            new Keyframe(0,0), new Keyframe(.39f,0), new Keyframe(.73f,1), new Keyframe(1,.7f));

        readonly Vector3 rightContact,leftContact;
        internal Vector3 WristPoint(Vector3 grip,Quaternion aim,float side) =>
            grip + aim * (side>0 ? rightContact : leftContact);

        Vector3 PalmOffset(Animator animator,bool right,float reach)
        {
            int start=right ? 15 : 0;
            Transform wrist=animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            // Middle knuckle follows the palm length; the index-to-pinky span
            // controls lateral grip clearance. Rigid mitts use measured reach.
            float length=wrist && digits[start+6] ? Vector3.Distance(wrist.position,digits[start+6].position) : reach*.15f;
            float span=digits[start+3] && digits[start+12] ? Vector3.Distance(digits[start+3].position,digits[start+12].position) : reach*.1f;
            float radius=Mathf.Clamp(span*.55f,.022f,.045f);
            return new Vector3(right?radius:-radius,-radius*.55f,-Mathf.Clamp(length*.74f,.045f,.09f));
        }

        internal PowerHands(Animator animator)
        {
            for (int i = 0; i < digits.Length; i++)
                digits[i] = animator.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.LeftThumbProximal + i));
            for (int i = 0; i < digits.Length; i++)
                if (digits[i]) rest[i] = digits[i].localRotation;
            RightReach = BindArm(animator, true, out rightPalm, out rightArticulated);
            LeftReach = BindArm(animator, false, out leftPalm, out leftArticulated);
            rightContact=PalmOffset(animator,true,RightReach);
            leftContact=PalmOffset(animator,false,LeftReach);
        }

        float BindArm(Animator animator, bool right, out Quaternion palm, out bool articulated)
        {
            Transform upper = animator.GetBoneTransform(right ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
            Transform lower = animator.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            Transform wrist = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            palm = Quaternion.identity;
            articulated = false;
            if (!upper || !lower || !wrist) return 0f;
            int start = right ? 15 : 0;
            Transform middle = digits[start+6], index = digits[start+3], little = digits[start+12];
            Vector3 direction = middle ? middle.position - wrist.position : wrist.position - lower.position;
            Vector3 normal = index && little ? Vector3.Cross(direction, index.position - little.position)
                * (right ? 1f : -1f) : Vector3.zero;
            // The original soldier has rigid mitts without finger bones.
            articulated = middle && normal.sqrMagnitude > 1e-10f;
            if (articulated)
                palm = Quaternion.Inverse(Quaternion.LookRotation(direction, normal)) * wrist.rotation;
            else if (direction.sqrMagnitude > 1e-7f)
                palm = Quaternion.FromToRotation(Vector3.forward, wrist.InverseTransformDirection(direction));
            return .97f * (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, wrist.position));
        }

        internal void Hold(Transform right, Transform left, Quaternion aim, bool pistol, float support)
        {
            HoldHand(15, right, aim, Vector3.left, rightPalm, 1f);
            if (support > .001f)
                HoldHand(0, left, aim, pistol ? Vector3.right : new Vector3(.65f, .76f, 0), leftPalm, support);
        }

        void HoldHand(int start, Transform wrist, Quaternion aim, Vector3 inward, Quaternion palm, float weight)
        {
            if (!wrist) return;
            if (!(start == 15 ? rightArticulated : leftArticulated))
            {
                Vector3 forward = wrist.rotation * (palm * Vector3.forward);
                Quaternion turn = Quaternion.FromToRotation(forward, aim * Vector3.forward);
                wrist.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * wrist.rotation;
                return;
            }
            Quaternion target = aim * Quaternion.LookRotation(Vector3.forward, inward);
            wrist.rotation = Quaternion.Slerp(wrist.rotation, target * palm, weight);
            for (int i = 0; i < 5; i++)
            {
                float curl = start == 15 && i == 1 ? .36f : .85f;
                Bend(start + i * 3, i, start == 15 ? 1f : -1f, target, curl, weight);
            }
        }

        internal void Animate(Transform right, Transform left, Quaternion aim, byte skill, float t, float weight)
        {
            float gather = Gather.Evaluate(t), release = Release.Evaluate(t);
            Pose(15, right, aim, skill, gather, release, weight);
            Pose(0, left, aim, skill, gather, release, weight);
        }

        void Pose(int start, Transform wrist, Quaternion aim, byte skill, float gather, float release, float weight)
        {
            var index = digits[start+3];
            var little = digits[start+12];
            var middle = digits[start+6];
            bool main = start == 15;
            float side = main ? 1f : -1f;
            Vector3 forward = middle ? middle.position-wrist.position :
                index ? index.position-wrist.position : Vector3.zero;
            Vector3 across = index && little ? index.position-little.position :
                digits[start] ? digits[start].position-wrist.position : Vector3.zero;
            Vector3 normal = Vector3.Cross(forward, across) * side;
            Vector3 point = new Vector3(-side*.22f, 1f, .24f);
            Vector3 palm = Vector3.forward;
            switch (skill)
            {
                case 2: point.x = side * (.6f - release); palm.y = .4f; break;
                case 4: point.y = .9f; point.z = .2f; break;
                case 5: point.z = .8f; palm = new Vector3(-side,.35f,.5f); break;
                case 6: point = main ? new Vector3(0,1.1f-release,1) : new Vector3(.65f,.5f,.8f); break;
                case 7: point = new Vector3(-side,.4f,.45f); palm = Vector3.up; break;
                case 8: point = new Vector3(-side*release,.9f,.5f); palm.x = side*.55f; break;
            }
            if (forward.sqrMagnitude < 1e-7f || normal.sqrMagnitude < 1e-10f) return;
            Quaternion target = aim * Quaternion.LookRotation(point,palm);
            Quaternion delta = target * Quaternion.Inverse(Quaternion.LookRotation(forward,normal));
            wrist.rotation = Quaternion.Slerp(Quaternion.identity,delta,weight) * wrist.rotation;
            for (int finger=0; finger<5; finger++)
            {
                float curl = .12f + gather*.27f;
                switch (skill)
                {
                    case 2: curl += .09f*finger; break;
                    case 4: curl = .72f*gather*(1-release); break;
                    case 5: curl = .08f + release*(.67f+.045f*finger); break;
                    case 6: curl = main && finger==1 ? 0 : .35f+.61f*gather; break;
                    case 7: curl = .08f + .15f*(1-release); break;
                    case 8: curl = finger>1 ? .8f*(1-release) : .2f; break;
                }
                Bend(start+3*finger, finger, side, target, curl, weight);
            }
            if (main && (skill == 8 || skill == 5))
            {
                Transform thumbTip = digits[start+2], indexTip = digits[start+5];
                if (!thumbTip || !indexTip) return;
                Vector3 meet = (thumbTip.position+indexTip.position)*.5f;
                float pinch = weight * (skill == 8 ? gather*(1-release) : release*.65f);
                Pinch(digits[start],thumbTip,meet,pinch);
                Pinch(index,indexTip,meet,pinch);
            }
        }

        void Bend(int first, int finger, float side, Quaternion target, float curl, float weight)
        {
            float spread = (finger-2.5f)*.105f*side*(1-curl);
            for (int joint=0; joint<3; joint++)
            {
                Transform bone = digits[first+joint];
                if (!bone) continue;
                if (joint==2)
                {
                    // Both grip and skill clips may omit the last joint.
                    bone.localRotation = rest[first+joint];
                    Transform prev = digits[first+1];
                    if (!prev) continue;
                    Vector3 axis = Vector3.Cross(bone.position-prev.position,target*Vector3.up);
                    if (axis.sqrMagnitude>1e-9f)
                        bone.rotation = Quaternion.AngleAxis(36f*curl*weight,axis) * bone.rotation;
                    continue;
                }
                Transform next = digits[first+joint+1];
                if (!next) continue;
                float angle = curl * (joint==0 ? 57f : 132f) * Mathf.Deg2Rad;
                Vector3 direction = finger==0 ? new Vector3(side*(-.85f+curl*1.24f),.42f+curl*.35f,.58f)
                    : new Vector3(spread,Mathf.Sin(angle),Mathf.Cos(angle));
                Vector3 from = next.position-bone.position;
                if (from.sqrMagnitude < 1e-9f) continue;
                var turn = Quaternion.FromToRotation(from,target*direction);
                bone.rotation = Quaternion.Slerp(Quaternion.identity,turn,weight) * bone.rotation;
                float limit = finger==0 ? 80f : joint==0 ? 90f : 110f;
                bone.localRotation = Quaternion.RotateTowards(rest[first+joint],bone.localRotation,limit);
            }
        }

        static void Pinch(Transform root,Transform tip,Vector3 meet,float amount)
        {
            if (!root || amount<=0) return;
            Vector3 from=tip.position-root.position,to=meet-root.position;
            if (from.sqrMagnitude<1e-8f || to.sqrMagnitude<1e-8f) return;
            root.rotation=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(from,to),55f*amount)*root.rotation;
        }
    }
}
