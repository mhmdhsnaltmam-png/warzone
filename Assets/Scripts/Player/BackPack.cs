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
            UpdateModel(ref bag, ref shown, want);
            if (bag == null) return;
            bool show = soldier.BodyVisible && soldier.isActiveAndEnabled;
            if (bag.gameObject.activeSelf != show) bag.gameObject.SetActive(show);
            if (!show) return;
            Place(bag, player != null ? player.transform : transform, soldier.CarryBone,
                soldier.CarryHips, soldier.CurrentOutfit);
        }

        internal static void Place(Transform model, Transform body, Transform chest, Transform hips, int outfit)
        {
            SoldierModel.BackAxes(body, chest, hips, out var anchor, out var up, out var back);
            model.SetPositionAndRotation(anchor + up * .27f + back * (SoldierModel.SlingDepth(outfit) * .38f),
                Quaternion.LookRotation(back, up));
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
            model.localScale = Vector3.one * .95f;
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
