using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// تحسينات عرض السلاح واليدين، في ملف مستقل حتى لا نلمس الملفات التي تحرسها فحوص البناء.
    /// 1) منظور أول: إخفاء ذراعي الجندي الإجرائيتين الطافيتين، وتصغير السلاح عند الإطلاق من الخصر.
    /// 2) منظور ثالث: رفع السلاح واليدين قليلاً أثناء الانبطاح حتى لا يختفي داخل الأرض.
    /// 3) اللاعبون الآخرون: يحملون سلاحاً ويمسكونه بيديهم (IK) بدل أن يظهروا فارغي اليدين.
    [DefaultExecutionOrder(500)]
    public class WeaponViewPolish : MonoBehaviour
    {
        // قيم قابلة للضبط بسهولة بعد التجربة على الجهاز.
        const float ProneLift = .14f;       // ارتفاع السلاح واليدين عند الانبطاح (متر)
        const float HipScaleRef = .66f;     // طول السلاح المرجعي على الشاشة عند الإطلاق من الخصر
        const float HipScaleMin = .6f;
        const float HipScaleMax = .9f;

        WeaponSystem ws;
        float nextFind, nextScan, nextArmScan;
        float aimK, proneK;
        SoldierModel armsFor, animFor;
        Animator bodyAnim;
        readonly List<Renderer> procArms = new List<Renderer>();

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
            float dt = Time.deltaTime;
            ScanRemotes();

            var rig = CameraRig.I;
            if (rig == null || rig.cam == null) return;

            if (ws == null && Time.unscaledTime >= nextFind)
            {
                nextFind = Time.unscaledTime + 1f;
                ws = FindFirstObjectByType<WeaponSystem>();
            }

            Transform holder = Holder();
            if (rig.firstPerson)
            {
                proneK = 0f;
                HideProceduralArms(rig);
                ApplyFirstPersonScale(rig, holder, dt);
            }
            else
            {
                aimK = 0f;
                ApplyProneLift(rig, holder, dt);
            }
        }

        // ---------- منظور أول ----------
        void HideProceduralArms(CameraRig rig)
        {
            if (rig.body == null) return;
            if (armsFor != rig.body || Time.unscaledTime >= nextArmScan)
            {
                armsFor = rig.body;
                nextArmScan = Time.unscaledTime + 1f;
                procArms.Clear();
                Transform[] ts = rig.body.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < ts.Length; i++)
                {
                    if (ts[i] == null || (ts[i].name != "ArmL" && ts[i].name != "ArmR")) continue;
                    MeshRenderer[] rs = ts[i].GetComponentsInChildren<MeshRenderer>(true);
                    for (int k = 0; k < rs.Length; k++) procArms.Add(rs[k]);
                }
            }
            for (int i = 0; i < procArms.Count; i++)
                if (procArms[i] != null && procArms[i].enabled) procArms[i].enabled = false;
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

        // ---------- منظور ثالث: الانبطاح ----------
        void ApplyProneLift(CameraRig rig, Transform holder, float dt)
        {
            bool prone = rig.player != null && rig.player.stance == Stance.Prone;
            proneK = Mathf.MoveTowards(proneK, prone ? 1f : 0f, dt * 3f);
            if (proneK <= .001f || holder == null || rig.body == null || !rig.body.HasArmRig) return;

            if (animFor != rig.body || bodyAnim == null || !bodyAnim.gameObject.activeInHierarchy)
            {
                animFor = rig.body;
                bodyAnim = rig.body.GetComponentInChildren<Animator>();
            }
            if (bodyAnim == null || !bodyAnim.isHuman) return;
            Transform rh = bodyAnim.GetBoneTransform(HumanBodyBones.RightHand);
            Transform lh = bodyAnim.GetBoneTransform(HumanBodyBones.LeftHand);
            if (rh == null || lh == null) return;

            Vector3 d = Vector3.up * (ProneLift * proneK);
            holder.position += d;
            rig.body.ApplyArmIK(rh.position + d, lh.position + d, holder.rotation, 1f);
        }

        // ---------- اللاعبون الآخرون ----------
        void ScanRemotes()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            WarZone.Net.RemotePlayer[] all = FindObjectsByType<WarZone.Net.RemotePlayer>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].GetComponent<RemoteSoldierGun>() == null)
                    all[i].gameObject.AddComponent<RemoteSoldierGun>();
        }
    }

    /// يعطي اللاعب الآخر سلاحاً في يديه (بنفس منطق حمل اللاعب المحلي): السلاح عند الكتف
    /// باتجاه نظره، واليدان تمسكانه بـ IK. لا يغيّر أي رسائل شبكة.
    public class RemoteSoldierGun : MonoBehaviour
    {
        WarZone.Net.RemotePlayer rp;
        Animator anim;
        Transform holder, rUp, rLo, rHand, lUp, lLo, lHand;
        GameObject gun;
        WeaponStats stats;
        float nextBind;
        bool buildFailed;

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

        void BuildGun()
        {
            if (gun != null || buildFailed) return;
            WeaponStats[] all = WeaponStats.CreateAll();
            stats = all[0];
            for (int i = 0; i < all.Length; i++)
                if (all[i].id == "m4_fire") { stats = all[i]; break; }
            Transform muzzle;
            gun = GunModels.Build(stats, out muzzle);
            if (gun == null) { buildFailed = true; return; }
            holder = new GameObject("RemoteGunHolder").transform;
            holder.SetParent(transform, false);
            gun.transform.SetParent(holder, false);
        }

        void SetShown(bool v)
        {
            if (holder != null && holder.gameObject.activeSelf != v) holder.gameObject.SetActive(v);
        }

        void LateUpdate()
        {
            if (rp == null) return;
            if (anim == null)
            {
                if (Time.unscaledTime >= nextBind) Bind();
                if (anim == null) { SetShown(false); return; }
            }
            if (!rp.Alive || !anim.gameObject.activeInHierarchy) { SetShown(false); return; }
            if (gun == null)
            {
                BuildGun();
                if (gun == null) return;
            }
            SetShown(true);

            Quaternion rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            float z0 = stats.stockLen > .01f ? .08f + stats.stockLen : .36f;
            holder.SetPositionAndRotation(rUp.position + rot * new Vector3(-.035f, .02f, z0), rot);

            float gz = Mathf.Clamp(stats.bodyLen * .3f, .05f, .16f);
            Vector3 rightLocal = new Vector3(0f, -.12f, gz);
            Vector3 leftLocal = stats.stockLen > .01f
                ? new Vector3(0f, -.075f, stats.bodyLen * .9f + stats.barrelLen * .22f)
                : new Vector3(-.02f, -.13f, gz);
            if (stats.hasGrip) { rightLocal = stats.gripR; leftLocal = stats.gripL; }

            Vector3 side = rot * Vector3.right;
            Solve(rUp, rLo, rHand, holder.TransformPoint(rightLocal), side * .5f + Vector3.down);
            Solve(lUp, lLo, lHand, holder.TransformPoint(leftLocal), -side * .5f + Vector3.down);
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
