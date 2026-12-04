using UnityEngine;

namespace WarZone
{
    /// طائرة قابلة للقيادة (UAV): اقترب منها واضغط "Ride UAV". عصا الحركة = توجيه، وزر Exit للنزول.
    public class UavFlight : MonoBehaviour
    {
        public bool Flying;
        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        float yaw, pitch, roll, speed = 32f, nextCrashCheck;
        Vector3 home; GameObject weaponHolder;
        Collider[] cols;

        public static GameObject Create(Transform parent, Vector3 pos)
        {
            var g = GlbLoader.Spawn("Prop_UAV", 7f, parent, pos, 20f, true, false);
            if (g == null) return null;
            g.name = "FlyableUav";
            g.AddComponent<UavFlight>();
            return g;
        }

        void Start()
        {
            home = transform.position;
            visual = transform.childCount > 0 ? transform.GetChild(0) : null;
            if (visual != null) visualBasePos = visual.localPosition;
            yawOffset = PlayerPrefs.GetFloat("uav_yaw", 0f);
            ApplyVisual();
            cols = GetComponents<Collider>();
        }

        void ApplyVisual()
        {
            if (visual == null) return;
            var q = Quaternion.Euler(0, yawOffset, 0);
            visual.localRotation = q;
            visual.localPosition = q * visualBasePos;
        }

        void FindRefs()
        {
            if (pc == null) pc = Object.FindFirstObjectByType<PlayerController>();
            if (rig == null) rig = CameraRig.I;
            if (ws == null && pc != null) ws = pc.GetComponent<WeaponSystem>();
            if (pc != null && joy == null) joy = pc.joystick;
            if (weaponHolder == null) weaponHolder = GameObject.Find("WeaponHolder");
        }

        void Enter()
        {
            FindRefs();
            if (pc == null || rig == null) return;
            Flying = true;
            pc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            if (rig.body != null) rig.body.SetVisible(false);
            rig.enabled = false;
            yaw = transform.eulerAngles.y; pitch = 8f; roll = 0f;
            transform.position += Vector3.up * 3f;
            if (cols != null) foreach (var c in cols) c.enabled = false;
        }

        void Exit(bool crashed)
        {
            Flying = false;
            Vector3 p = transform.position;
            float gy = 0f;
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 400f, ~(1 << 2))) gy = hit.point.y;
            Vector3 land = new Vector3(p.x, gy, p.z);
            if (crashed) land = home;
            transform.position = land; transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (cols != null) foreach (var c in cols) c.enabled = true;
            if (pc != null)
            {
                pc.enabled = true;
                pc.Teleport(land + new Vector3(8f, 1.2f, 0f));
            }
            if (ws != null) ws.enabled = true;
            if (weaponHolder != null) weaponHolder.SetActive(true);
            if (rig != null)
            {
                rig.enabled = true; rig.yaw = yaw; rig.pitch = 0f;
                if (rig.body != null) rig.body.SetVisible(!rig.firstPerson);
            }
        }

        void Update()
        {
            if (!Flying) return;
            Vector2 j = joy != null ? joy.Value : Vector2.zero;
            float dt = Time.deltaTime;
            yaw += j.x * 55f * dt;
            float targetPitch = Mathf.Clamp(j.y * 40f, -40f, 40f);
            pitch = Mathf.MoveTowards(pitch, targetPitch, 60f * dt);
            roll = Mathf.MoveTowards(roll, -j.x * 35f, 70f * dt);
            transform.rotation = Quaternion.Euler(-pitch, yaw, roll);

            Vector3 fwd = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            float step = speed * dt;
            if (Physics.Raycast(transform.position, fwd, out var hit, step + 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform) && hit.collider.transform != transform)
            {
                Exit(true);
                return;
            }
            Vector3 np = transform.position + fwd * step;
            np.x = Mathf.Clamp(np.x, -215f, 215f); np.z = Mathf.Clamp(np.z, -215f, 215f);
            np.y = Mathf.Clamp(np.y, 2.5f, 180f);
            transform.position = np;
            if (pc != null) pc.transform.position = np;   // اللاعب داخل الطائرة (ليبقى هدفاً للأعداء)
        }

        void LateUpdate()
        {
            if (!Flying || rig == null || rig.cam == null) return;
            Vector3 fwd = Quaternion.Euler(-pitch * .6f, yaw, 0) * Vector3.forward;
            Vector3 want = transform.position - fwd * 16f + Vector3.up * 5f;
            var cam = rig.cam.transform;
            cam.position = Vector3.Lerp(cam.position, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
            var look = transform.position + fwd * 12f - cam.position;
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        void OnGUI()
        {
            FindRefs();
            if (pc == null) return;
            var bs = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(14, Screen.height / 40) };
            float w = Screen.width * .22f, h = Screen.height * .1f, y = Screen.height * .56f;
            if (!Flying)
            {
                if ((pc.transform.position - transform.position).sqrMagnitude < 14f * 14f)
                    if (GUI.Button(new Rect(Screen.width * .5f - w * .5f, y, w, h), "Ride UAV", bs)) Enter();
            }
            else
            {
                if (GUI.Button(new Rect(Screen.width * .5f - w * .5f, y, w, h), "Exit UAV", bs)) Exit(false);
                if (GUI.Button(new Rect(Screen.width * .5f - w * .5f, y + h + 6f, w, h * .8f), "Turn model 90", bs))
                {
                    yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                    PlayerPrefs.SetFloat("uav_yaw", yawOffset); ApplyVisual();
                }
            }
        }
    }
}
