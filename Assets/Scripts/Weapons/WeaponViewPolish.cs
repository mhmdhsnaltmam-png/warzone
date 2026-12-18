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
        int boundOutfit = -1;

        void Awake() { rp = GetComponent<WarZone.Net.RemotePlayer>(); }

        void Bind()
        {
            boundOutfit = rp.Outfit;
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
            if (rp == null || !rp.Alive || Time.deltaTime <= 0f) return;
            if (boundOutfit != rp.Outfit || (anim == null && Time.unscaledTime >= nextBind))
                Bind();
            if (!anim || !anim.isActiveAndEnabled) return;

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
            Quaternion aim = gun.rotation;
            SoldierModel.Grip(rUp, rLo, rHand, gun.TransformPoint(rightLocal), aim, 1f, 1f);
            SoldierModel.Grip(lUp, lLo, lHand, gun.TransformPoint(leftLocal), aim, -1f, 1f);
        }
    }
}
