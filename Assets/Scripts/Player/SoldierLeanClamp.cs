using UnityEngine;

namespace WarZone
{
    /// Limits how far the soldier's torso leans forward (or back) while moving.
    /// The running clip plus the aim tilt made the whole body lean almost flat, which looked crippled.
    /// Runs after the Animator and BEFORE WeaponSystem's aim pose / arm IK (execution order -1000),
    /// so the hands still end up on the gun. Creates itself after the scene loads.
    [DefaultExecutionOrder(-1000)]
    public class SoldierLeanClamp : MonoBehaviour
    {
        // ===== Tune here (degrees) =====
        const float MaxForwardLean = 16f;        // standing / running
        const float MaxForwardLeanCrouch = 30f;  // crouching leans more naturally
        const float MaxBackLean = 12f;

        PlayerController pc;
        Animator anim;
        Transform hips, spine, chest;
        float nextSearch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindFirstObjectByType<SoldierLeanClamp>() != null) return;
            new GameObject("SoldierLeanClamp").AddComponent<SoldierLeanClamp>();
        }

        // Finds the player's Humanoid animator again if it was replaced (outfit change) or not built yet.
        bool Resolve()
        {
            if (pc == null)
            {
                if (Time.unscaledTime < nextSearch) return false;
                nextSearch = Time.unscaledTime + .5f;
                pc = Object.FindFirstObjectByType<PlayerController>();
                if (pc == null) return false;
            }
            if (anim == null || !anim.gameObject.activeInHierarchy || !anim.isHuman)
            {
                if (Time.unscaledTime < nextSearch) return false;
                nextSearch = Time.unscaledTime + .5f;
                anim = null;
                var all = pc.GetComponentsInChildren<Animator>(false);
                for (int i = 0; i < all.Length; i++)
                    if (all[i] != null && all[i].isHuman) { anim = all[i]; break; }
                if (anim == null) return false;
                hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                spine = anim.GetBoneTransform(HumanBodyBones.Spine);
                chest = anim.GetBoneTransform(HumanBodyBones.Chest);
                if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
                if (chest == null) chest = spine;
            }
            return hips != null && spine != null && chest != null;
        }

        void LateUpdate()
        {
            if (!Resolve()) return;
            if (pc.stance == Stance.Prone) return;     // prone is posed separately by SoldierModel

            Vector3 fwd = Vector3.ProjectOnPlane(pc.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) return;
            fwd.Normalize();

            Vector3 seg = chest.position - hips.position;            // pelvis -> chest direction
            if (seg.sqrMagnitude < 1e-6f) return;
            // + = leaning forward, - = leaning back
            float lean = Mathf.Atan2(Vector3.Dot(seg, fwd), Vector3.Dot(seg, Vector3.up)) * Mathf.Rad2Deg;

            float maxFwd = pc.stance == Stance.Crouch ? MaxForwardLeanCrouch : MaxForwardLean;
            float excess = lean > maxFwd ? lean - maxFwd : (lean < -MaxBackLean ? lean + MaxBackLean : 0f);
            if (Mathf.Abs(excess) < .5f) return;

            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            // Rotate the whole upper body about the pelvis so the torso comes back by exactly the excess.
            spine.RotateAround(hips.position, right, -excess);
        }
    }
}
