using UnityEngine;

namespace WarZone
{
    // The soldier owns the cached renderers, including outfit changes.
    [DefaultExecutionOrder(110)]
    public class FirstPersonViewFix : MonoBehaviour
    {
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
            if (!rig || !rig.body) return;
            var ui=GameUI.Instance;
            rig.body.ShowCastArms(rig.firstPerson && ui && ui.CastProgress>=0);
        }
    }
}
