using UnityEngine;

namespace WarZone
{
    /// طائرة مقاتلة YF-23: ركوب، إقلاع، طيران، هبوط، نزول.
    /// المجسم: bohmerang (Sketchfab) برخصة CC BY-NC-SA 4.0 — للاستخدام غير التجاري مع ذكر المؤلف.
    /// العصا: يمين/يسار للتوجيه، أعلى/أسفل لرفع المقدمة وخفضها. زرا السرعة على اليمين.
    public class JetFlight : MonoBehaviour
    {
        // ===== إعدادات الطيران =====
        const float Length = 17f;          // طول الطائرة بالمتر
        const float MaxSpeed = 90f;
        const float TakeoffSpeed = 35f;
        const float MinAirSpeed = 30f;     // أقل من هذه تهبط الطائرة تدريجياً
        const float LandingMaxSpeed = 60f;
        const float Ceiling = 450f;
        const float WorldLimit = 1850f;
        const int Mask = ~(1 << 2);

        public bool Piloted { get; private set; }

        PlayerController pc; CameraRig rig; WeaponSystem ws; Health hp;
        GameObject weaponHolder;
        BoxCollider body;
        AudioSource engine;
        Renderer[] gearDown, gearUp;
        Vector3 home; float homeYaw;
        float yaw, pitch, roll, speed, throttle, sink;
        bool airborne;
        string message = ""; float messageUntil;

        // أزرار اللمس (نقرأ اللمسات مباشرة لأن IMGUI لا يدعم إصبعين مع عصا الحركة)
        Rect rideRect, upRect, downRect, exitRect;
        bool ridePressed, exitPressed, upHeld, downHeld, rideWas, exitWas;
        GUIStyle text;

        public static JetFlight Create(Transform parent, Vector3 pos, float yawDeg)
        {
            if (!GlbLoader.Available("Jet_YF23")) return null;
            var g = new GameObject("FlyableJet");
            g.transform.SetParent(parent, false);
            g.transform.position = pos;
            // مقدمة المجسم تتجه نحو -X بعد التحميل؛ الدوران 90 يجعلها نحو +Z.
            var model = GlbLoader.Spawn("Jet_YF23", Length, g.transform, pos, 90f, false);
            if (model == null) { Destroy(g); return null; }
            g.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            return g.AddComponent<JetFlight>();
        }

        void Start()
        {
            home = transform.position;
            homeYaw = transform.eulerAngles.y;
            yaw = homeYaw;

            var down = new System.Collections.Generic.List<Renderer>();
            var up = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                for (var t = r.transform; t != null && t != transform; t = t.parent)
                {
                    if (t.name.Contains("landingOn")) { down.Add(r); break; }
                    if (t.name.Contains("landingOff")) { up.Add(r); break; }
                    // شاشة HUD وزجاج العدادات شفافان في الأصل ولا يدعمهما المحمّل
                    if (t.name.Contains("yf23-hud") || t.name.Contains("instrGlass")) { r.enabled = false; break; }
                }
            }
            gearDown = down.ToArray();
            gearUp = up.ToArray();
            SetGear(true);

            body = gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1.9f, 0f);
            body.size = new Vector3(3f, 2.6f, Length * .9f);

            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = Resources.Load<AudioClip>("Audio/jet_engine");
            engine.loop = true;
            engine.playOnAwake = false;
            engine.spatialBlend = .5f;
            engine.minDistance = 20f;
            engine.maxDistance = 400f;
            engine.dopplerLevel = 0f;
        }

        void SetGear(bool isDown)
        {
            foreach (var r in gearDown) r.enabled = isDown;
            foreach (var r in gearUp) r.enabled = !isDown;
        }

        bool FindRefs()
        {
            if (pc == null) pc = Object.FindFirstObjectByType<PlayerController>();
            if (rig == null) rig = CameraRig.I;
            if (pc == null || rig == null) return false;
            if (ws == null) ws = pc.GetComponent<WeaponSystem>();
            if (hp == null) hp = pc.GetComponent<Health>();
            if (weaponHolder == null) weaponHolder = GameObject.Find("WeaponHolder");
            return true;
        }

        bool PlayerNear => pc.enabled &&
            Vector3.Distance(pc.transform.position, transform.position) < 11f;

        float GroundHeight()
        {
            // المصادم الخاص بالطائرة معطّل أثناء القيادة فلا يصيبه الشعاع
            return Physics.Raycast(transform.position + Vector3.up * 3f, Vector3.down,
                out var hit, 1000f, Mask, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;
        }

        void Say(string s) { message = s; messageUntil = Time.unscaledTime + 2.5f; }

        void Board()
        {
            if (!FindRefs()) return;
            Piloted = true;
            body.enabled = false;
            throttle = 0f; speed = 0f; pitch = 0f; roll = 0f; sink = 0f; airborne = false;
            yaw = transform.eulerAngles.y;

            pc.enabled = false;
            var cc = pc.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            if (rig.body != null) rig.body.gameObject.SetActive(false);
            rig.enabled = false;
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(true);

            if (engine.clip != null) { engine.pitch = .6f; engine.volume = .35f; engine.Play(); }
            Say("اضغط سرعة + للإقلاع");
        }

        void Leave(Vector3 playerPos)
        {
            Piloted = false;
            engine.Stop();
            body.enabled = true;

            if (rig.body != null) rig.body.gameObject.SetActive(true);
            var cc = pc.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = true;
            pc.enabled = true;
            pc.Teleport(playerPos);
            if (ws != null) ws.enabled = true;
            if (weaponHolder != null) weaponHolder.SetActive(true);
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(false);
            rig.enabled = true; rig.yaw = yaw; rig.pitch = 0f;
            if (rig.body != null) rig.body.SetVisible(!rig.firstPerson);
        }

        void TryExit()
        {
            if (airborne || speed > 6f) { Say("اهبط وأوقف الطائرة أولاً"); return; }
            Vector3 side = transform.position - transform.right * 8f;
            if (Physics.Raycast(side + Vector3.up * 6f, Vector3.down, out var hit, 30f, Mask, QueryTriggerInteraction.Ignore))
                side.y = hit.point.y;
            Leave(side + Vector3.up * .3f);
        }

        void Crash()
        {
            Fx.Explosion(transform.position + Vector3.up, 10f);
            Sfx.Play("explosion", transform.position, 1f, 1f, .9f);
            Vector3 respawn = home - Quaternion.Euler(0f, homeYaw, 0f) * Vector3.right * 8f;
            transform.SetPositionAndRotation(home, Quaternion.Euler(0f, homeYaw, 0f));
            yaw = homeYaw; speed = 0f; throttle = 0f; airborne = false;
            SetGear(true);
            Leave(respawn + Vector3.up * .3f);
            Say("تحطمت الطائرة وعادت إلى مكانها");
        }

        void ReadButtons()
        {
            float H = Screen.height, W = Screen.width;
            rideRect = new Rect(W * .56f, H * .60f, W * .17f, H * .11f);
            upRect = new Rect(W * .86f, H * .46f, W * .11f, H * .16f);
            downRect = new Rect(W * .86f, H * .66f, W * .11f, H * .16f);
            exitRect = new Rect(W * .70f, H * .80f, W * .12f, H * .12f);

            bool ride = false, exit = false;
            upHeld = downHeld = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                Press(t.position, ref ride, ref exit);
            }
            if (Input.touchCount == 0 && Input.GetMouseButton(0)) Press(Input.mousePosition, ref ride, ref exit);
            ridePressed = ride && !rideWas; rideWas = ride;
            exitPressed = exit && !exitWas; exitWas = exit;
        }

        void Press(Vector2 screen, ref bool ride, ref bool exit)
        {
            var p = new Vector2(screen.x, Screen.height - screen.y);
            if (rideRect.Contains(p)) ride = true;
            if (exitRect.Contains(p)) exit = true;
            if (upRect.Contains(p)) upHeld = true;
            if (downRect.Contains(p)) downHeld = true;
        }

        void Update()
        {
            if (!FindRefs() || Time.timeScale <= 0f) return;
            ReadButtons();

            if (!Piloted)
            {
                if (ridePressed && PlayerNear && (hp == null || !hp.IsDead)) Board();
                return;
            }

            if (hp != null && hp.IsDead) { airborne = false; speed = 0f; Leave(pc.transform.position); return; }
            if (exitPressed) { TryExit(); if (!Piloted) return; }

            float dt = Time.deltaTime;
            Vector2 stick = pc.joystick != null ? pc.joystick.Value : Vector2.zero;
            if (stick.sqrMagnitude < .0001f)
                stick = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (upHeld || Input.GetKey(KeyCode.LeftShift)) throttle = Mathf.MoveTowards(throttle, 1f, dt * .6f);
            if (downHeld || Input.GetKey(KeyCode.LeftControl)) throttle = Mathf.MoveTowards(throttle, 0f, dt * .8f);

            float target = throttle * MaxSpeed;
            speed = Mathf.MoveTowards(speed, target, (target > speed ? 18f : 22f) * dt);

            Vector3 pos = transform.position;
            float ground = GroundHeight();

            if (!airborne)
            {
                yaw += stick.x * 40f * Mathf.Clamp01(speed / 10f) * dt;
                pitch = Mathf.MoveTowards(pitch, 0f, 30f * dt);
                roll = Mathf.MoveTowards(roll, 0f, 60f * dt);
                sink = 0f;
                if (speed >= TakeoffSpeed && stick.y > -.3f) { airborne = true; pitch = 16f; pos.y += .6f; }
            }
            else
            {
                yaw += stick.x * 45f * dt;
                // بدون لمس العصا تستقيم الطائرة (بعد الإقلاع تبقى صاعدة قليلاً حتى ترتفع)
                float hold = pos.y - ground < 25f && speed > 45f && pitch > 0f ? 14f : 0f;
                float wanted = Mathf.Abs(stick.y) > .15f ? stick.y * 35f : hold;
                pitch = Mathf.MoveTowards(pitch, wanted, 40f * dt);
                roll = Mathf.MoveTowards(roll, -stick.x * 40f, 80f * dt);
                sink = speed < MinAirSpeed ? Mathf.MoveTowards(sink, (MinAirSpeed - speed) * .6f, 12f * dt)
                                           : Mathf.MoveTowards(sink, 0f, 20f * dt);
            }

            Vector3 forward = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            Vector3 move = (forward * speed + Vector3.down * sink) * dt;

            // عائق أمامنا: في الجو تحطم، وعلى الأرض توقف
            float step = move.magnitude;
            if (speed > 1f && Physics.SphereCast(pos + Vector3.up * 2.2f, 1.4f, forward, out var wall,
                    step + Length * .45f, Mask, QueryTriggerInteraction.Ignore) && wall.normal.y < .6f)
            {
                if (airborne) { Crash(); return; }
                speed = 0f; throttle = 0f; move = Vector3.zero;
            }

            pos += move;
            pos.x = Mathf.Clamp(pos.x, -WorldLimit, WorldLimit);
            pos.z = Mathf.Clamp(pos.z, -WorldLimit, WorldLimit);
            pos.y = Mathf.Min(pos.y, Ceiling);

            if (!airborne) pos.y = Mathf.MoveTowards(pos.y, ground, 20f * dt);
            else if (pos.y <= ground + .15f)
            {
                // هبوط سليم: مقدمة شبه مستوية وسرعة معقولة وهبوط غير عنيف
                bool gentle = pitch > -14f && speed <= LandingMaxSpeed && sink < 14f && ground > -1f;
                if (!gentle) { Crash(); return; }
                airborne = false; pos.y = ground; pitch = 0f;
                Say("هبطت. اضغط سرعة - للتوقف");
            }

            transform.SetPositionAndRotation(pos, Quaternion.Euler(-pitch, yaw, roll));
            // اللاعب المخفي يتبع الطائرة حتى تُحمَّل تضاريس الجزيرة حولها
            pc.transform.position = pos;

            SetGear(!airborne || (pos.y - ground < 12f && speed < LandingMaxSpeed));

            float load = speed / MaxSpeed;
            engine.pitch = Mathf.Lerp(engine.pitch, .65f + load * .6f + throttle * .15f, 1f - Mathf.Exp(-3f * dt));
            engine.volume = Mathf.Lerp(.35f, 1f, Mathf.Max(load, throttle));
        }

        void LateUpdate()
        {
            if (!Piloted || rig == null || rig.cam == null) return;
            var cam = rig.cam.transform;
            Quaternion look = Quaternion.Euler(-pitch * .6f, yaw, 0f);
            Vector3 want = transform.position - look * Vector3.forward * 23f + Vector3.up * 6.5f;
            // لا تنزل الكاميرا تحت الأرض
            if (Physics.Raycast(want + Vector3.up * 30f, Vector3.down, out var hit, 40f, Mask, QueryTriggerInteraction.Ignore)
                && want.y < hit.point.y + 1.5f && hit.point.y < transform.position.y + 8f)
                want.y = hit.point.y + 1.5f;
            cam.position = want;
            cam.rotation = Quaternion.LookRotation(transform.position + Vector3.up * 2f + look * Vector3.forward * 12f - want);
        }

        void OnGUI()
        {
            if (pc == null || rig == null || Time.timeScale <= 0f) return;
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                var font = Resources.Load<Font>("Fonts/ArabicFont");
                if (font != null) text.font = font;
                text.normal.textColor = Color.white;
            }
            text.fontSize = Mathf.Max(14, Screen.height / 36);

            if (!Piloted)
            {
                if (PlayerNear) Draw(rideRect, "اركب الطائرة");
            }
            else
            {
                Draw(upRect, "سرعة +");
                Draw(downRect, "سرعة -");
                Draw(exitRect, "انزل");
                float W = Screen.width, H = Screen.height;
                Draw(new Rect(W * .31f, H * .09f, W * .38f, H * .08f),
                    "السرعة " + Mathf.RoundToInt(speed * 3.6f) + "    الارتفاع " +
                    Mathf.RoundToInt(Mathf.Max(0f, transform.position.y)) + "    الدفع " +
                    Mathf.RoundToInt(throttle * 100f) + "%");
            }

            if (Time.unscaledTime < messageUntil)
                Draw(new Rect(Screen.width * .3f, Screen.height * .2f, Screen.width * .4f, Screen.height * .09f), message);
        }

        // ArabicText.Fix يشكّل الحروف ويرتبها من اليمين
        void Draw(Rect r, string s)
        {
            UiKit.Panel(r);
            GUI.Label(r, ArabicText.Fix(s), text);
        }
    }
}
