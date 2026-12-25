using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// حقيبة ظهر اختيارية تظهر على ظهر اللاعب (ثلاثة تصاميم). الاختيار محفوظ في PlayerPrefs.
    public class BackPack : MonoBehaviour
    {
        public static readonly string[] Models = { "wz_bag_dragon", "wz_bag_ice", "wz_bag_sakura" };
        public static readonly string[] Stems = { "bag_dragon", "bag_ice", "bag_sakura" };
        public static readonly string[] Names = { "حقيبة التنين", "حقيبة الجليد", "حقيبة الساكورا" };
        const string Key = "bag_skin";

        public static int Selected
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(Key, -1), -1, Models.Length - 1); }
            set { PlayerPrefs.SetInt(Key, Mathf.Clamp(value, -1, Models.Length - 1)); PlayerPrefs.Save(); }
        }

        SoldierModel soldier;
        PlayerController player;
        Transform bag;
        int shown = -2;
        static readonly Dictionary<int, bool> prepared = new Dictionary<int, bool>();

        public void Init(PlayerController p, SoldierModel s) { player = p; soldier = s; }

        void LateUpdate()
        {
            if (soldier == null) soldier = GetComponentInChildren<SoldierModel>(true);
            if (soldier == null) return;
            int want = Selected;
            if (want != shown) Rebuild(want);
            if (bag == null) return;
            bool show = soldier.BodyVisible && soldier.isActiveAndEnabled;
            if (bag.gameObject.activeSelf != show) bag.gameObject.SetActive(show);
            if (!show) return;
            Transform bone = soldier.CarryBone;
            Transform body = player != null ? player.transform : transform;
            Vector3 pivot = bone != null ? bone.position : body.position + Vector3.up * 1.2f;
            Vector3 up = body.up;   // الحقيبة تبقى عمودية مع الجسم ولا تميل مع عظم العمود الفقري
            if (up.sqrMagnitude < .1f) up = body.up;
            Vector3 forward = Vector3.Cross(body.right, up).normalized;
            if (forward.sqrMagnitude < .1f) forward = body.forward;
            float depth = SoldierModel.SlingDepth(soldier.CurrentOutfit) * .38f;
            // الحقيبة الخام: +Z المحلي نحو الخارج (الخلف)، لذا نوجّه +Z عكس اتجاه الجندي.
            bag.localScale = Vector3.one * .95f;
            bag.SetPositionAndRotation(pivot - forward * depth + up * .27f + body.right * .11f, Quaternion.LookRotation(-forward, up));
        }

        void Rebuild(int want)
        {
            shown = want;
            if (bag != null) { Destroy(bag.gameObject); bag = null; }
            if (want < 0 || !GlbLoader.Available(Models[want])) return;
            var go = GlbLoader.Clone(Models[want], null);
            if (go == null) return;
            go.name = "BackPack";
            bag = go.transform;
            var mat = HdWeapon.GetPbr(Stems[want]);
            if (mat != null)
            {   // أوضح: رفع سطوع الخامة لتبرز فوق ملابس الجندي الداكنة
                var boost = new Color(1.45f, 1.45f, 1.45f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", boost);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", boost);
            }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m != null && !prepared.ContainsKey(m.GetInstanceID())) { m.RecalculateTangents(); prepared[m.GetInstanceID()] = true; }
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null) continue;
                if (mat != null) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void OnDestroy() { if (bag != null) Destroy(bag.gameObject); }
    }
}
