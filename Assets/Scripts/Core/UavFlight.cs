using UnityEngine;

namespace WarZone
{
    /// طائرة قابلة للقيادة (UAV): اقترب منها واضغط "Ride UAV". عصا الحركة = توجيه، وزر Exit للنزول.
    public class UavFlight : MonoBehaviour
    {
        public bool Flying;
        public static UavFlight Active { get; private set; }
        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        float yaw, pitch, roll, speed = 12f, curSpeed = 12f, hp = 150f, nextGun, nextMissile, hitFlash;
        bool gunHeld; Health playerHealth; EnemyAI lockedTarget; AudioSource rotor;
        bool camFpv; int zoomLevel; float originalFov = 70f; string callSign = "UAV";
        float scanUntil, nextScan, flashUntil, nextBomb;
        readonly System.Collections.Generic.List<EnemyAI> scanned = new System.Collections.Generic.List<EnemyAI>();
        GUIStyle sBtn, sBtnBig, sHud, sTag;
        Vector3 home; GameObject weaponHolder;
        Collider[] cols;

        public static GameObject Create(Transform parent, Vector3 pos, string callSign = "UAV")
        {
            var g = GlbLoader.Spawn("Prop_UAV", 7f, parent, pos, 20f, true, false);
            if (g == null) return null;
            g.name = "Flyable_" + callSign;
            var flight = g.AddComponent<UavFlight>();
            flight.callSign = callSign;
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
            rotor = gameObject.AddComponent<AudioSource>();
            rotor.clip = Sfx.Get("uav_rotor"); rotor.loop = true; rotor.playOnAwake = false;
            rotor.spatialBlend = .8f; rotor.minDistance = 6f; rotor.maxDistance = 180f; rotor.volume = .06f; rotor.Play();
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
            if (pc == null || rig == null || (Active != null && Active != this)) return;
            Active = this;
            Flying = true;
            pc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(true);
            if (rig.body != null) rig.body.SetVisible(false);
            rig.enabled = false;
            yaw = transform.eulerAngles.y; pitch = 6f; roll = 0f; hp = 150f; curSpeed = speed;
            originalFov = rig.cam != null ? rig.cam.fieldOfView : rig.baseFov; zoomLevel = 0; lockedTarget = null;
            transform.position += Vector3.up * 3f;
            if (cols != null) foreach (var c in cols) c.enabled = false;
        }

        void Exit(bool crashed)
        {
            Flying = false; gunHeld = false;
            if (Active == this) Active = null;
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
            var gui2 = Object.FindFirstObjectByType<GameUI>(); if (gui2 != null) gui2.SetFlight(false);
            if (rig != null)
            {
                rig.enabled = true; rig.yaw = yaw; rig.pitch = 0f;
                if (rig.body != null) rig.body.SetVisible(!rig.firstPerson);
                if (rig.cam != null) rig.cam.fieldOfView = rig.baseFov;
            }
        }

        void Update()
        {
            if (rotor != null) rotor.volume = Flying ? .32f : .06f;
            if (!Flying) return;
            Vector2 j = joy != null ? joy.Value : Vector2.zero;
            float dt = Time.deltaTime;
            // تحكم ناعم: العصا تُنعَّم ولا تدور بحدّة
            yaw += j.x * 30f * dt;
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

            if (gunHeld && Time.time >= nextGun) { nextGun = Time.time + .1f; FireGun(fwd); }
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

        Vector3 CurFwd() => Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;

        public void SetGunHeld(bool held) { if (Flying) gunHeld = held; }
        public void ToggleCamera() { camFpv = !camFpv; }
        public void ExitFlight() { if (Flying) Exit(false); }

        public bool ToggleTargetLock()
        {
            if (lockedTarget != null && !lockedTarget.IsDead) { lockedTarget = null; return false; }
            lockedTarget = AcquireTarget();
            if (lockedTarget != null && !scanned.Contains(lockedTarget)) scanned.Add(lockedTarget);
            if (lockedTarget != null) scanUntil = Mathf.Max(scanUntil, Time.time + 600f);
            return lockedTarget != null;
        }

        public void ToggleZoom()
        {
            if (rig == null || rig.cam == null) return;
            zoomLevel = (zoomLevel + 1) % 3;
            float[] levels = { originalFov, Mathf.Max(24f, originalFov * .55f), Mathf.Max(12f, originalFov * .3f) };
            rig.cam.fieldOfView = levels[zoomLevel];
        }

        EnemyAI AcquireTarget()
        {
            if (rig == null || rig.cam == null) return null;
            Transform cam = rig.cam.transform; EnemyAI best = null; float bestAngle = 12f;
            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.IsDead) continue;
                Vector3 point = e.transform.position + Vector3.up * 1.2f;
                Vector3 to = point - cam.position; float d = to.magnitude;
                if (d < 2f || d > 500f) continue;
                float angle = Vector3.Angle(cam.forward, to);
                if (angle >= bestAngle) continue;
                if (Physics.Raycast(cam.position, to / d, out var hit, d + 1f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<EnemyAI>() != e) continue;
                best = e; bestAngle = angle;
            }
            return best;
        }

        public void LaunchMissile()
        {
            if (!Flying || Time.time < nextMissile) return;
            nextMissile = Time.time + 1.8f;
            var fwd = CurFwd();
            if (lockedTarget == null || lockedTarget.IsDead) lockedTarget = AcquireTarget();
            Missile.Spawn(Nose(fwd), fwd, 110f, 9f, 170f, pc != null ? pc.gameObject : null, playerHealth, lockedTarget);
            Sfx.Play("shot_shotgun", transform.position, .9f, .6f, .8f);
        }

        public void DropBomb()
        {
            if (Time.time < nextBomb) return;
            nextBomb = Time.time + 2.5f;
            var d = (CurFwd() * .35f + Vector3.down).normalized;
            Missile.Spawn(transform.position - Vector3.up * 1.2f, d, 45f, 11f, 220f, pc != null ? pc.gameObject : null, playerHealth);
        }

        // مسح المنطقة: يكشف الأعداء القريبين لمدة 10 ثوانٍ (علامات حمراء على الشاشة حتى خلف الجدران)
        public void Scan()
        {
            if (!Flying || Time.time < nextScan) return;
            nextScan = Time.time + 12f; scanUntil = Time.time + 600f; flashUntil = Time.time + .25f;
            scanned.Clear();
            foreach (var e in EnemyAI.All)
                if (e != null && !e.IsDead && (e.transform.position - transform.position).sqrMagnitude < 350f * 350f) scanned.Add(e);
            Sfx.Play2D("bolt", .8f, .7f);
        }

        public class Missile : MonoBehaviour
        {
            Vector3 dir; float speed, radius, damage, life = 8f; GameObject src; Health ignoreHp; EnemyAI target;

            public static void Spawn(Vector3 pos, Vector3 dir, float speed, float radius, float damage, GameObject src, Health ignoreHp, EnemyAI target = null)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                var col = g.GetComponent<Collider>(); if (col != null) Destroy(col);
                g.name = "UavMissile";
                g.transform.position = pos; g.transform.localScale = new Vector3(.22f, .55f, .22f);
                g.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0);
                g.GetComponent<Renderer>().sharedMaterial = Gfx.Mat(new Color(.25f, .27f, .22f), .5f, .6f);
                var tr = g.AddComponent<TrailRenderer>();
                tr.time = .35f; tr.startWidth = .25f; tr.endWidth = 0f;
                tr.material = Gfx.Mat(new Color(1f, .7f, .3f), .1f); tr.startColor = Color.white; tr.endColor = new Color(1f, 1f, 1f, 0f);
                var m = g.AddComponent<Missile>();
                m.dir = dir.normalized; m.speed = speed; m.radius = radius; m.damage = damage; m.src = src; m.ignoreHp = ignoreHp; m.target = target;
            }

            void Update()
            {
                float dt = Time.deltaTime, step = speed * dt;
                life -= dt;
                if (target != null && target.IsDead) target = null;
                if (target != null)
                {
                    Vector3 aimPoint = target.transform.position + Vector3.up * 1.1f;
                    Vector3 desired = aimPoint - transform.position;
                    if (desired.sqrMagnitude > .01f) dir = Vector3.RotateTowards(dir, desired.normalized, 150f * Mathf.Deg2Rad * dt, 0f).normalized;
                    transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90f, 0f, 0f);
                }
                if (Physics.Raycast(transform.position, dir, out var h, step + .3f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                    && h.collider.GetComponentInParent<PlayerController>() == null)
                { Boom(h.point); return; }
                transform.position += dir * step;
                if (life <= 0f || transform.position.y < -1f) Boom(transform.position);
            }

            void Boom(Vector3 end)
            {
                Fx.Explosion(end, radius);
                Sfx.Play("explosion", end, 1f, 1f, .9f);
                var seen = new System.Collections.Generic.HashSet<Health>();
                foreach (var c in Physics.OverlapSphere(end, radius))
                {
                    var t = c.GetComponentInParent<Health>();
                    if (t == null || t == ignoreHp || !seen.Add(t)) continue;
                    float dist = Vector3.Distance(end, c.bounds.ClosestPoint(end));
                    t.Damage(damage * (1f - Mathf.Clamp01(dist / radius)), src);
                }
                Destroy(gameObject);
            }
        }

        void LateUpdate()
        {
            if (!Flying || rig == null || rig.cam == null) return;
            var cam = rig.cam.transform;
            if (camFpv)
            {
                Vector3 f2 = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                cam.position = transform.position + f2 * 4f - Vector3.up * .3f;
                cam.rotation = Quaternion.LookRotation(f2, Vector3.up);
                return;
            }
            Vector3 fwd = Quaternion.Euler(-pitch * .6f, yaw, 0) * Vector3.forward;
            Vector3 want = transform.position - fwd * 16f + Vector3.up * 5f;
            cam.position = Vector3.Lerp(cam.position, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
            var look = transform.position + fwd * 12f - cam.position;
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        void MakeStyles()
        {
            if (sBtn != null) return;
            sBtn = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(11, Screen.height / 55), fontStyle = FontStyle.Bold };
            sBtnBig = new GUIStyle(sBtn) { fontSize = Mathf.Max(13, Screen.height / 45) };
            sHud = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 50), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            sTag = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(10, Screen.height / 62), fontStyle = FontStyle.Bold };
        }

        void OnGUI()
        {
            FindRefs();
            if (pc == null) return;
            MakeStyles();
            float H = Screen.height, W = Screen.width;
            if (!Flying)
            {
                if (Active == null && (pc.transform.position - transform.position).sqrMagnitude < 14f * 14f)
                    if (GUI.Button(new Rect(W * .5f - W * .11f, H * .56f, W * .22f, H * .085f), "قيادة " + callSign, sBtnBig)) Enter();
                return;
            }
            if (lockedTarget != null && lockedTarget.IsDead) lockedTarget = null;
            int near = 0;
            foreach (var e in EnemyAI.All)
                if (e != null && !e.IsDead && (e.transform.position - transform.position).sqrMagnitude < 350f * 350f) near++;
            var panel = new Rect(W * .5f - W * .23f, H * .015f, W * .46f, H * .075f);
            GUI.Box(panel, GUIContent.none);
            sHud.normal.textColor = Time.time < hitFlash ? Color.red : new Color(.6f, 1f, .6f);
            string lockText = lockedTarget != null ? "   LOCKED" : "";
            GUI.Label(panel, callSign + "   ALT " + Mathf.RoundToInt(transform.position.y) + "m   ENEMY " + near + lockText, sHud);
            if (lockedTarget != null && rig != null && rig.cam != null)
            {
                Vector3 lp = rig.cam.WorldToScreenPoint(lockedTarget.transform.position + Vector3.up * 1.2f);
                if (lp.z > 0f)
                {
                    float x = lp.x, y = H - lp.y, sz = Mathf.Clamp(300f / lp.z * H / 540f, 20f, 55f);
                    var old = GUI.color; GUI.color = new Color(.25f, 1f, .45f, .95f);
                    GUI.DrawTexture(new Rect(x - sz * .5f, y - sz * .5f, sz, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(x - sz * .5f, y + sz * .5f - 2, sz, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(x - sz * .5f, y - sz * .5f, 2, sz), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(x + sz * .5f - 2, y - sz * .5f, 2, sz), Texture2D.whiteTexture);
                    GUI.color = old;
                    sTag.normal.textColor = new Color(.35f, 1f, .5f);
                    GUI.Label(new Rect(x + sz * .5f + 4, y - sz * .5f, 90, 22), "مقفل", sTag);
                }
            }
            if (Time.time < scanUntil && rig != null && rig.cam != null)
            {
                for (int i = scanned.Count - 1; i >= 0; i--)
                {
                    var e = scanned[i];
                    if (e == null || e.IsDead) { scanned.RemoveAt(i); continue; }
                    Vector3 sp = rig.cam.WorldToScreenPoint(e.transform.position + Vector3.up * 1f);
                    if (sp.z <= 0f) continue;
                    float x = sp.x, y = H - sp.y, sz = Mathf.Clamp(260f / sp.z * H / 540f, 14f, 46f);
                    var r = new Rect(x - sz * .5f, y - sz * .5f, sz, sz);
                    var old = GUI.color; GUI.color = new Color(1f, .15f, .1f, .9f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - 2, r.width, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.y, 2, r.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.xMax - 2, r.y, 2, r.height), Texture2D.whiteTexture);
                    GUI.color = old;
                    sTag.normal.textColor = new Color(1f, .3f, .2f);
                    GUI.Label(new Rect(r.xMax + 3, r.y - 2, 90, 22), Mathf.RoundToInt(sp.z) + "m", sTag);
                }
            }
            if (Time.time < flashUntil)
            {
                var old = GUI.color; GUI.color = new Color(1, 1, 1, (flashUntil - Time.time) * 3f);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = old;
            }
        }
    }
}
