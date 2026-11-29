using UnityEngine;

namespace WarZone
{
    /// كاميرا منظور أول/ثالث + ارتداد + اهتزاز + تكبير التصويب
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig I;
        public PlayerController player;
        public SoldierModel body;
        public Camera cam;
        public bool firstPerson = true;
        public float yaw, pitch, baseFov = 70f;
        public bool aiming;

        float adsFov = 45f, shake;
        Vector2 recoil;
        const int IgnoreMask = ~(1 << 2);

        public static float Sens
        {
            get => PlayerPrefs.GetFloat("sens", 1f);
            set => PlayerPrefs.SetFloat("sens", value);
        }

        public void Init(PlayerController p, SoldierModel b, Camera c)
        {
            I = this; player = p; body = b; cam = c;
            baseFov = PlayerPrefs.GetFloat("fov", 70f);
            cam.fieldOfView = baseFov; cam.nearClipPlane = .03f; cam.farClipPlane = 800f;
            body.SetVisible(!firstPerson);
        }

        /// إدخال السحب بالبكسل، مستقل عن دقة الشاشة
        public void AddLook(Vector2 px)
        {
            float k = 200f / Screen.height * Sens * (aiming ? .55f : 1f);
            yaw += px.x * k;
            pitch = Mathf.Clamp(pitch - px.y * k, -80f, 80f);
        }

        public void AddRecoil(float up, float side) { recoil += new Vector2(up, side); }
        public static void Shake(float m) { if (I != null) I.shake = Mathf.Max(I.shake, m); }
        public void SetAim(bool a, float zoomFov) { aiming = a; adsFov = zoomFov; }
        public void ToggleView() { firstPerson = !firstPerson; body.SetVisible(!firstPerson); }

        void LateUpdate()
        {
            if (player == null) return;
            float dt = Time.deltaTime;

            Vector2 d = recoil * (1f - Mathf.Exp(-18f * dt));
            recoil -= d;
            pitch = Mathf.Clamp(pitch - d.x, -80f, 80f);
            yaw += d.y;

            player.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 pivot = player.transform.position + Vector3.up * player.EyeHeight;

            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, aiming ? adsFov : baseFov, 1f - Mathf.Exp(-12f * dt));

            Vector3 pos;
            if (firstPerson) pos = pivot;
            else
            {
                Vector3 desired = pivot + rot * Vector3.right * (aiming ? .45f : .65f)
                                  - rot * Vector3.forward * (aiming ? 1.6f : 3f) + Vector3.up * .2f;
                Vector3 dir = desired - pivot; float len = dir.magnitude; dir /= len;
                if (Physics.SphereCast(pivot, .2f, dir, out var hit, len, IgnoreMask, QueryTriggerInteraction.Ignore))
                    len = Mathf.Max(.3f, hit.distance);
                pos = pivot + dir * len;
            }
            if (shake > 0f) { pos += Random.insideUnitSphere * shake * .05f; shake = Mathf.MoveTowards(shake, 0f, dt * 2.5f); }
            cam.transform.SetPositionAndRotation(pos, rot);
        }
    }
}
