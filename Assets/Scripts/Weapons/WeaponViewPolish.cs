using UnityEngine;

namespace WarZone
{
    /// Scales the first-person weapon. Third-person positioning belongs to WeaponSystem.
    [DefaultExecutionOrder(500)]
    public class WeaponViewPolish : MonoBehaviour
    {
        // قيم قابلة للضبط بسهولة بعد التجربة على الجهاز.
        const float HipScaleRef = .66f;     // طول السلاح المرجعي على الشاشة عند الإطلاق من الخصر
        const float HipScaleMin = .6f;
        const float HipScaleMax = .9f;

        WeaponSystem ws;
        float aimK;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<WeaponViewPolish>() != null) return;
            var go = new GameObject("WeaponViewPolish");
            DontDestroyOnLoad(go);
            go.AddComponent<WeaponViewPolish>();
        }

        Transform Holder()
        {
            if (ws == null || ws.Current == null || ws.Current.model == null) return null;
            Transform modelRoot = ws.Current.model.transform.parent;
            return modelRoot != null ? modelRoot.parent : null;
        }

        // يعيد الحجم الطبيعي قبل أن يحسب WeaponSystem مواضع اليدين في المنظور الثالث.
        void Update()
        {
            var rig = CameraRig.I;
            if (rig == null || rig.firstPerson) return;
            Transform holder = Holder();
            if (holder != null && holder.localScale != Vector3.one) holder.localScale = Vector3.one;
        }

        void LateUpdate()
        {
            var rig = CameraRig.I;
            if (rig == null || rig.player == null) return;
            if (!rig.firstPerson) { aimK = 0f; return; }
            if (ws == null || ws.gameObject != rig.player.gameObject)
                ws = rig.player.GetComponent<WeaponSystem>();
            ApplyFirstPersonScale(rig, Holder(), Time.deltaTime);
        }

        void ApplyFirstPersonScale(CameraRig rig, Transform holder, float dt)
        {
            if (holder == null || ws == null || ws.Current == null || ws.Current.s == null) return;
            WeaponStats s = ws.Current.s;
            float length = Mathf.Max(.2f, s.stockLen + s.bodyLen + s.barrelLen);
            float hip = Mathf.Clamp(HipScaleRef / length, HipScaleMin, HipScaleMax);
            aimK = Mathf.MoveTowards(aimK, rig.aiming ? 1f : 0f, dt * 7f);
            float k = aimK * aimK * (3f - 2f * aimK);
            holder.localScale = Vector3.one * Mathf.Lerp(hip, 1f, k);
        }

    }

    /// يثبّت يدي اللاعب الآخر على السلاح الذي يعرضه NetWeaponSync (اليمنى عند المقبض واليسرى عند الحامل الأمامي).
    /// لا ينشئ أي سلاح ولا يغيّر رسائل الشبكة.
    [DefaultExecutionOrder(600)]
    public class RemoteHandsIK : MonoBehaviour
    {
        WarZone.Net.RemotePlayer rp;
        Animator anim;
        Transform rUp, rLo, rHand, lUp, lLo, lHand;
        float nextBind;

        void Awake() { rp = GetComponent<WarZone.Net.RemotePlayer>(); }

        void Bind()
        {
            nextBind = Time.unscaledTime + 1.5f;
            anim = GetComponentInChildren<Animator>(true);
            if (anim == null) return;
            if (!anim.isHuman) { anim = null; return; }
            rUp = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rLo = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            lUp = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            lLo = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            if (rUp == null || rLo == null || rHand == null || lUp == null || lLo == null || lHand == null)
                anim = null;
        }

        void LateUpdate()
        {
            if (rp == null || !rp.Alive) return;
            if (anim == null)
            {
                if (Time.unscaledTime >= nextBind) Bind();
                if (anim == null) return;
            }
            if (!anim.gameObject.activeInHierarchy) return;

            Transform gun;
            WeaponStats stats;
            if (!WarZone.Net.NetWeaponSync.TryGetGun(rp.ClientId, out gun, out stats)) return;

            float gz = Mathf.Clamp(stats.bodyLen * .3f, .05f, .16f);
            Vector3 rightLocal = new Vector3(0f, -.12f, gz);
            Vector3 leftLocal = stats.stockLen > .01f
                ? new Vector3(0f, -.075f, stats.bodyLen * .9f + stats.barrelLen * .22f)
                : new Vector3(-.02f, -.13f, gz);
            if (stats.hasGrip) { rightLocal = stats.gripR; leftLocal = stats.gripL; }

            if (stats.magH > 0f)
                leftLocal = Vector3.Lerp(leftLocal, new Vector3(-.035f, -.09f - stats.magH,
                    stats.bodyLen * .55f), rp.ReloadBlend);
            Vector3 side = gun.rotation * Vector3.right;
            Solve(rUp, rLo, rHand, gun.TransformPoint(rightLocal), side * .5f + Vector3.down);
            Solve(lUp, lLo, lHand, gun.TransformPoint(leftLocal), -side * .5f + Vector3.down);
        }

        static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 poleHint)
        {
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float l1 = (b - a).magnitude, l2 = (c - b).magnitude;
            if (l1 < .01f || l2 < .01f) return;

            Vector3 to = target - a;
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + .005f, (l1 + l2) * .999f);
            Vector3 dir = to.sqrMagnitude > 1e-6f ? to.normalized : (c - a).normalized;
            Vector3 sideDir = Vector3.ProjectOnPlane(poleHint, dir);
            if (sideDir.sqrMagnitude < 1e-6f) sideDir = Vector3.ProjectOnPlane(Vector3.down, dir);
            sideDir.Normalize();

            float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 elbow = a + (dir * cosA + sideDir * sinA) * l1;
            Vector3 reach = a + dir * dist;

            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            Vector3 b2 = lower.position, c2 = end.position;
            lower.rotation = Quaternion.FromToRotation(c2 - b2, reach - b2) * lower.rotation;
        }
    }
}
