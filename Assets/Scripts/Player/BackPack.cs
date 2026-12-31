using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// حقيبة ظهر اختيارية تظهر على ظهر اللاعب (ثلاثة تصاميم). الاختيار محفوظ في PlayerPrefs.
    [DefaultExecutionOrder(120)] // After WeaponSystem samples dances and applies the final torso pose.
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
        Transform bag;
        int shown = -2;
        static readonly Dictionary<int, bool> prepared = new Dictionary<int, bool>();

        public void Init(PlayerController p, SoldierModel s)
        {
            soldier = s ? s : (p ? p.transform : transform).GetComponentInChildren<SoldierModel>(true);
        }

        // Prepare the contact surface before WeaponSystem.LateUpdate on a swap.
        void Update()
        {
            if(soldier) UpdateModel(ref bag,ref shown,Selected);
        }

        void LateUpdate()
        {
            if (soldier == null) { if (bag) bag.gameObject.SetActive(false); return; }

            if (bag == null) return;
            bool show = soldier.BodyVisible && soldier.isActiveAndEnabled;
            if (bag.gameObject.activeSelf != show) bag.gameObject.SetActive(show);
            if (!show) return;
            Place(bag, soldier.CarryPose,soldier.StrapSpan);
        }

        internal static void Place(Transform model, Pose pose,float span)
        {
            var straps=model.GetComponent<StrapFit>();
            if(straps && span>0) straps.Fit(span);
            model.SetPositionAndRotation(pose.position,
                Quaternion.LookRotation(-pose.forward, pose.up));
        }

        internal static void UpdateModel(ref Transform model, ref int shown, int want)
        {
            if (want == shown) return;
            shown = want;
            if (model != null) { model.gameObject.SetActive(false); Destroy(model.gameObject); model = null; }
            if (want < 0 || want >= Models.Length || !GlbLoader.Available(Models[want])) return;
            var go = GlbLoader.Clone(Models[want], null);
            if (go == null) return;
            go.name = "BackPack";
            model = go.transform;
            model.localScale = Vector3.one * RackSurface.BagScale;
            RackSurface.Pack(model,want);
            go.AddComponent<StrapFit>();
            var mat = HdWeapon.GetPbr(Stems[want]);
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

        void OnDisable() { if (bag != null) bag.gameObject.SetActive(false); }
        void OnDestroy() { if (bag != null) Destroy(bag.gameObject); }
    }
}
