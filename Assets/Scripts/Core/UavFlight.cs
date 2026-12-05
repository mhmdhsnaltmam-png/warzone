using UnityEngine;

namespace WarZone
{
    /// طائرة قابلة للقيادة (UAV): اقترب منها واضغط "Ride UAV". عصا الحركة = توجيه، وزر Exit للنزول.
    public class UavFlight : MonoBehaviour
    {
        public bool Flying;
        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        float yaw, pitch, roll, speed = 22f, curSpeed = 22f, hp = 150f, nextGun, nextMissile, hitFlash;
        float gunHeld, missileHeld; Health playerHealth;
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
            if (playerHealth == null && pc != null) playerHealth = pc.GetComponent<Health>();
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
            yaw = transform.eulerAngles.y; pitch = 6f; roll = 0f; hp = 150f; curSpeed = speed;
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
            // تحكم ناعم: العصا تُنعَّم ولا تدور بحدّة
            yaw += j.x * 38f * dt;
            float targetPitch = Mathf.Clamp(j.y * 28f, -28f, 28f);
            pitch = Mathf.MoveTowards(pitch, targetPitch, 35f * dt);
            roll = Mathf.MoveTowards(roll, -j.x * 25f, 50f * dt);
            transform.rotation = Quaternion.Euler(-pitch, yaw, roll);

            Vector3 fwd = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            curSpeed = Mathf.MoveTowards(curSpeed, speed, 12f * dt);
            float step = curSpeed * dt;
            if (Physics.Raycast(transform.position, fwd, out var hit, step + 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform) && hit.collider.transform != transform
                && hit.collider.GetComponentInParent<PlayerController>() == null)
            {
                // اصطدام: ارتداد وضرر بدل الخروج الفوري
                hp -= 20f; curSpeed = 0f; hitFlash = Time.time + .4f;
                transform.position += hit.normal * 4f;
                yaw += 25f;
                Fx.Impact(hit.point, hit.normal, false);
                Sfx.Play("hit", hit.point, 1f, .6f, .9f);
                if (hp <= 0f) { Fx.Explosion(transform.position, 8f); Exit(true); return; }
                return;
            }
            Vector3 np = transform.position + fwd * step;
            np.x = Mathf.Clamp(np.x, -215f, 215f); np.z = Mathf.Clamp(np.z, -215f, 215f);
            np.y = Mathf.Clamp(np.y, 4f, 150f);
            transform.position = np;
            if (pc != null) pc.transform.position = np;

            if (gunHeld > Time.time - .2f && Time.time >= nextGun) { nextGun = Time.time + .09f; FireGun(fwd); }
            if (missileHeld > Time.time - .2f && Time.time >= nextMissile) { nextMissile = Time.time + 2.2f; FireMissile(fwd); }
        }

        Vector3 Nose(Vector3 fwd) => transform.position + fwd * 3.5f - Vector3.up * .6f;

        void FireGun(Vector3 fwd)
        {
            Vector3 o = Nose(fwd);
            Vector3 d = (fwd + Random.insideUnitSphere * .012f).normalized;
            Vector3 end = o + d * 220f;
            if (Physics.Raycast(o, d, out var h, 220f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                end = h.point;
                var hp2 = h.collider.GetComponentInParent<Health>();
                if (hp2 != null && hp2 != playerHealth) { hp2.Damage(45f, pc != null ? pc.gameObject : null); Fx.Impact(h.point, h.normal, true); }
                else Fx.Impact(h.point, h.normal, false);
            }
            Fx.Tracer(o, end);
            Sfx.Play("shot_rifle", o, .7f, 1.1f, .8f);
        }

        void FireMissile(Vector3 fwd)
        {
            Vector3 o = Nose(fwd);
            Vector3 end = o + fwd * 260f;
            if (Physics.Raycast(o, fwd, out var h, 260f, ~(1 << 2), QueryTriggerInteraction.Ignore)) end = h.point;
            Fx.Tracer(o, end);
            Fx.Explosion(end, 9f);
            Sfx.Play("explosion", end, 1f, 1f, .9f);
            var seen = new System.Collections.Generic.HashSet<Health>();
            foreach (var c in Physics.OverlapSphere(end, 9f))
            {
                var t = c.GetComponentInParent<Health>();
                if (t == null || t == playerHealth || !seen.Add(t)) continue;
                float dist = Vector3.Distance(end, c.bounds.ClosestPoint(end));
                t.Damage(160f * (1f - Mathf.Clamp01(dist / 9f)), pc != null ? pc.gameObject : null);
            }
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
                var big = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(18, Screen.height / 28) };
                float fw = Screen.width * .2f, fh = Screen.height * .2f;
                if (GUI.RepeatButton(new Rect(Screen.width - fw - 20f, Screen.height - fh * 2f - 40f, fw, fh), "FIRE", big)) gunHeld = Time.time;
                if (GUI.RepeatButton(new Rect(Screen.width - fw - 20f, Screen.height - fh - 20f, fw, fh), "MISSILE", big)) missileHeld = Time.time;
                var hs = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(16, Screen.height / 32), fontStyle = FontStyle.Bold };
                hs.normal.textColor = Time.time < hitFlash ? Color.red : Color.white;
                GUI.Label(new Rect(20f, 20f, 400f, 50f), "UAV HP: " + Mathf.CeilToInt(Mathf.Max(0, hp)), hs);
                if (GUI.Button(new Rect(Screen.width * .5f - w * .5f, y + h + 6f, w, h * .8f), "Turn model 90", bs))
                {
                    yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                    PlayerPrefs.SetFloat("uav_yaw", yawOffset); ApplyVisual();
                }
            }
        }
    }
}
