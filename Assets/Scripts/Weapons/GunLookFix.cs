using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// تحسين مظهر خامات الأسلحة (GLB).
    /// السبب المرجّح لمظهر "الأبيض المسطّح": الخامة تُنشأ بمعدنية كاملة مع لمعان صفر،
    /// فتعكس السماء الساطعة وتضيع تفاصيل النسيج. هنا نخفف المعدنية ونعطي لمعاناً معتدلاً
    /// مع إبقاء خريطة الألوان وخريطة النورمال (التفاصيل) كما هي.
    /// لا يعدّل أي ملف آخر: يعمل تلقائياً بعد تجهيز نظام الأسلحة.
    public class GunLookFix : MonoBehaviour
    {
        const float Metallic = .5f;
        const float Smoothness = .5f;

        static GunLookFix inst;
        static readonly HashSet<int> fixedMats = new HashSet<int>();
        readonly HashSet<int> doneModels = new HashSet<int>();
        WeaponSystem ws;
        float next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("GunLookFix");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<GunLookFix>();
        }

        internal static void BindLocal(WeaponSystem weapons)
        {
            Boot();
            inst.ws = weapons;
        }

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f;
            if (ws == null || ws.slots == null) return;
            for (int i = 0; i < ws.slots.Length; i++)
            {
                var sl = ws.slots[i];
                if (sl == null || sl.model == null) continue;
                if (!doneModels.Add(sl.model.GetInstanceID())) continue;
                Fix(sl.model);
            }
        }

        static void Fix(GameObject model)
        {
            var rs = model.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                var mats = rs[i].sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k];
                    if (m == null || m.HasProperty("_RawGLTF") || m.name.StartsWith("HD_")) continue;   // الأسلحة عالية الدقة تحتفظ بخرائطها
                    // فقط خامات GLB التي تحمل خريطة معدنية/لمعان (لا نلمس خامات المجسمات البدائية المشتركة).
                    if (!m.HasProperty("_MetallicGlossMap") || m.GetTexture("_MetallicGlossMap") == null) continue;
                    if (!fixedMats.Add(m.GetInstanceID())) continue;
                    m.SetTexture("_MetallicGlossMap", null);
                    m.DisableKeyword("_METALLICGLOSSMAP");
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Metallic);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Smoothness);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", Smoothness);
                }
            }
        }
    }
}
