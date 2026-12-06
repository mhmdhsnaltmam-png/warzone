using UnityEngine;

namespace WarZone
{
    /// طائرة قابلة للقيادة (UAV): اقترب منها واضغط "Ride UAV". عصا الحركة = توجيه، وزر Exit للنزول.
    public class UavFlight : MonoBehaviour
    {
        public bool Flying;
        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        float yaw, pitch, roll, speed = 12f, curSpeed = 12f, hp = 150f, nextGun, nextMissile, hitFlash;
        float gunHeld; Health playerHealth;
        bool camFpv; float scanUntil, nextScan, flashUntil, nextBomb;
        readonly System.Collections.Generic.List<EnemyAI> scanned = new System.Collections.Generic.List<EnemyAI>();
        GUIStyle sBtn, sBtnBig, sHud, sTag;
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

        AudioSource hum;
        static AudioClip humClip;

        static AudioClip MakeHum()
        {
            if (humClip != null) return humClip;
            const int rate = 22050; int n = rate;   // ثانية واحدة قابلة للتكرار بسلاسة (دورات صحيحة)
            var d = new float[n]; var rnd = new System.Random(7); float noise = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float saw = 2f * (t * 84f - Mathf.Floor(t * 84f + .5f));
                noise = noise * .85f + ((float)rnd.NextDouble() * 2f - 1f) * .15f;
                d[i] = (Mathf.Sin(2f * Mathf.PI * 84f * t) * .35f + saw * .18f + Mathf.Sin(2f * Mathf.PI * 168f * t) * .2f + Mathf.Sin(2f * Mathf.PI * 336f * t) * .08f * (.6f + .4f * Mathf.Sin(2f * Mathf.PI * 14f * t)) + noise * .25f) * .6f;
            }
            humClip = AudioClip.Create("UavHum", n, 1, rate, false);
            humClip.SetData(d, 0);
            return humClip;
        }

        void StartHum()
        {
            if (hum == null) { hum = gameObject.AddComponent<AudioSource>(); hum.clip = MakeHum(); hum.loop = true; hum.spatialBlend = 0f; hum.volume = .55f; }
            hum.pitch = .9f; if (!hum.isPlaying) hum.Play();
        }

        void StopHum() { if (hum != null) hum.Stop(); }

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
            Flying = true; StartHum();
            pc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(true);
            if (rig.body != null) rig.body.SetVisible(false);
            rig.enabled = false;
            yaw = transform.eulerAngles.y; pitch = 6f; roll = 0f; hp = 150f; curSpeed = speed;
            transform.position += Vector3.up * 3f;
            if (cols != null) foreach (var c in cols) c.enabled = false;
        }

        void Exit(bool crashed)
        {
            Flying = false; StopHum();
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
            }
        }

        void Update()
        {
            if (!Flying) return;
            if (hum != null) hum.pitch = .85f + Mathf.Clamp01(Mathf.Abs(curSpeed) / 14f) * .55f;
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

            if (gunHeld > Time.time - .2f && Time.time >= nextGun) { nextGun = Time.time + .09f; FireGun(fwd); }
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

        void LaunchMissile()
        {
            if (Time.time < nextMissile) return;
            nextMissile = Time.time + 1.8f;
            var fwd = CurFwd();
            Missile.Spawn(Nose(fwd), fwd, 110f, 9f, 170f, pc != null ? pc.gameObject : null, playerHealth);
            Sfx.Play("shot_shotgun", transform.position, .9f, .6f, .8f);
        }

        void DropBomb()
        {
            if (Time.time < nextBomb) return;
            nextBomb = Time.time + 2.5f;
            var d = (CurFwd() * .35f + Vector3.down).normalized;
            Missile.Spawn(transform.position - Vector3.up * 1.2f, d, 45f, 11f, 220f, pc != null ? pc.gameObject : null, playerHealth);
        }

        // مسح المنطقة: يكشف الأعداء القريبين لمدة 10 ثوانٍ (علامات حمراء على الشاشة حتى خلف الجدران)
        void Scan()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + 8f; scanUntil = Time.time + 6f; flashUntil = Time.time + .25f;
            scanned.Clear();
            foreach (var e in EnemyAI.All)
                if (e != null && !e.IsDead && (e.transform.position - transform.position).sqrMagnitude < 320f * 320f) scanned.Add(e);
            Sfx.Play2D("bolt", .8f, .7f);
        }

        public class Missile : MonoBehaviour
        {
            Vector3 dir; float speed, radius, damage, life = 5f; GameObject src; Health ignoreHp;

            public static void Spawn(Vector3 pos, Vector3 dir, float speed, float radius, float damage, GameObject src, Health ignoreHp)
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
                m.dir = dir.normalized; m.speed = speed; m.radius = radius; m.damage = damage; m.src = src; m.ignoreHp = ignoreHp;
            }

            void Update()
            {
                float dt = Time.deltaTime, step = speed * dt;
                life -= dt;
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
            float bw = W * .10f, bh = H * .085f, gap = H * .012f;

            if (!Flying)
            {
                if ((pc.transform.position - transform.position).sqrMagnitude < 14f * 14f)
                    if (GUI.Button(new Rect(W * .5f - bw, H * .56f, bw * 2f, bh), "Ride UAV", sBtnBig)) Enter();
                return;
            }

            // لوحة جهاز التحكم (أعلى الوسط)
            int near = 0; foreach (var e in EnemyAI.All) if (e != null && !e.IsDead && (e.transform.position - transform.position).sqrMagnitude < 140f * 140f) near++;
            var panel = new Rect(W * .5f - W * .21f, H * .015f, W * .42f, H * .075f);
            GUI.Box(panel, GUIContent.none);
            sHud.normal.textColor = Time.time < hitFlash ? Color.red : new Color(.6f, 1f, .6f);
            GUI.Label(panel, "UAV  HP " + Mathf.CeilToInt(Mathf.Max(0, hp)) + "   ALT " + Mathf.RoundToInt(transform.position.y) + "m   SPD " + Mathf.RoundToInt(curSpeed)
                + "   ENEMY " + near, sHud);

            // يسار (أعلى): خروج / كاميرا / دوران الموديل
            float lx = W * .015f, ly = H * .015f;
            if (GUI.Button(new Rect(lx, ly, bw, bh), "EXIT", sBtn)) Exit(false);
            if (GUI.Button(new Rect(lx, ly + (bh + gap), bw, bh), camFpv ? "CAM: FPV" : "CAM: CHASE", sBtn)) camFpv = !camFpv;
            if (GUI.Button(new Rect(lx, ly + (bh + gap) * 2f, bw, bh), "TURN 90", sBtn))
            {
                yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                PlayerPrefs.SetFloat("uav_yaw", yawOffset); ApplyVisual();
            }

            // يمين (أسفل): شبكة 2×2 صغيرة
            float rx = W - bw * 2f - gap - W * .015f, ry = H - bh * 2f - gap - H * .03f;
            if (GUI.RepeatButton(new Rect(rx, ry, bw, bh), "GUN", sBtnBig)) gunHeld = Time.time;
            if (GUI.Button(new Rect(rx + bw + gap, ry, bw, bh), Time.time < nextMissile ? "..." : "MISSILE", sBtn)) LaunchMissile();
            if (GUI.Button(new Rect(rx, ry + bh + gap, bw, bh), Time.time < nextBomb ? "..." : "BOMB", sBtn)) DropBomb();
            if (GUI.Button(new Rect(rx + bw + gap, ry + bh + gap, bw, bh), Time.time < nextScan ? "SCAN " + Mathf.CeilToInt(nextScan - Time.time) : "SCAN", sBtn)) Scan();

            // علامات الأعداء بعد المسح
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
            // وميض الصورة (تصوير)
            if (Time.time < flashUntil)
            {
                var old = GUI.color; GUI.color = new Color(1, 1, 1, (flashUntil - Time.time) * 3f);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = old;
            }
        }
    }
}
