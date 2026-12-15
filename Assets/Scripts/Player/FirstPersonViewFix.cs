using UnityEngine;

namespace WarZone
{
    /// في منظور الشخص الأول: يخفي ذراعي النموذج لأنهما لا تُثبَّتان على السلاح،
    /// فتظهر معلّقة وسط الشاشة أو كأشكال سوداء. السلاح نفسه يبقى ظاهراً.
    /// ملف مستقل حتى لا نلمس SoldierModel (تحرسه فحوص البناء).
    public class FirstPersonViewFix : MonoBehaviour
    {
        SkinnedMeshRenderer[] arms;
        SoldierModel scannedFor;
        float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<FirstPersonViewFix>() != null) return;
            var go = new GameObject("FirstPersonViewFix");
            DontDestroyOnLoad(go);
            go.AddComponent<FirstPersonViewFix>();
        }

        void LateUpdate()
        {
            var rig = CameraRig.I;
            if (rig == null || !rig.firstPerson || rig.body == null) return;

            if (arms == null || scannedFor != rig.body || Time.unscaledTime >= nextScan)
            {
                scannedFor = rig.body;
                nextScan = Time.unscaledTime + 1f;
                var all = rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var found = new System.Collections.Generic.List<SkinnedMeshRenderer>();
                for (int i = 0; i < all.Length; i++)
                    if (all[i] != null && all[i].name.StartsWith("FirstPersonArmsMesh_"))
                        found.Add(all[i]);
                arms = found.ToArray();
            }

            for (int i = 0; i < arms.Length; i++)
                if (arms[i] != null && arms[i].enabled) arms[i].enabled = false;
        }
    }
}
