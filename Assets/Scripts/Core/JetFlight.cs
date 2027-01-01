using UnityEngine;

namespace WarZone
{
    /// طائرة مقاتلة YF-23: ركوب، إقلاع، طيران، هبوط، نزول.
    /// المجسم: bohmerang (Sketchfab) برخصة CC BY-NC-SA 4.0 — للاستخدام غير التجاري مع ذكر المؤلف.
    /// العصا: يمين/يسار للتوجيه، أعلى/أسفل لرفع المقدمة وخفضها. زرا الدفع على اليمين.
    /// لا تتحطم هذه الطائرة ولا تتوقف: العوائق تُتفادى بالانزلاق والانعطاف، والهبوط القاسي يُخفَّف تلقائياً،
    /// وعند حدود الخريطة تعود بنفسها. وصوت المحرك حلقة متواصلة لا تنقطع طوال القيادة.
    public class JetFlight : MonoBehaviour
    {
        // ===== إعدادات الطيران =====
        const float Length = 17f;          // طول الطائرة بالمتر
        const float MaxSpeed = 90f;
        const float TakeoffSpeed = 35f;
        const float MinAirSpeed = 30f;     // أقل من هذه تهبط الطائرة تدريجياً
        const float LandingMaxSpeed = 60f;
        const float Ceiling = 450f;
        const float WorldLimit = 2000f;
        CameraBoom chaseBoom;
        float chaseArm;
        Quaternion chaseRotation;
        const int Mask = ~(1 << 2);

        public bool Piloted { get; private set; }
        internal bool PassengerStopped => Piloted && !airborne && speed <= 5f;
        public static JetFlight Instance { get; private set; }
        public Vector3 ParkedPosition { get; private set; }
        public float ParkedYaw { get; private set; }
        internal static readonly Vector3 Airport = new Vector3(-1420f,20.05f,1025f);
        internal bool Taken => taken;
        Vector3 trainingPosition;
        float trainingYaw;
        internal void ResetParking(bool online)
        {
            FinishRound();
            Park(online ? Airport : trainingPosition, online ? 90f : trainingYaw);
            SetTaken(false);
        }

        bool taken;   // another player in the room is flying it

        void Awake()
        {
            Instance = this;
            trainingPosition = transform.position;
            trainingYaw = transform.eulerAngles.y;
            ParkedPosition = transform.position; ParkedYaw = transform.eulerAngles.y;
        }

        /// Another player left the jet here.
        public void Park(Vector3 position, float yawDeg)
        {
            ParkedPosition = position; ParkedYaw = yawDeg;
            if (Piloted) return;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDeg, 0f));
        }

        public void SetTaken(bool value)
        {
            if (value == taken || Piloted) return;
            taken = value;
            if (transform.childCount > 0) transform.GetChild(0).gameObject.SetActive(!value);
            if (body != null) body.enabled = !value;
        }
        public float Yaw => yaw;
        bool wheelsDown;
        // Quarter-turn range at one degree resolution, plus the actual landing gear state.
        internal ushort FlightPose => (ushort)(Mathf.Clamp(Mathf.RoundToInt(pitch),-63,63)+63 |
            ((Mathf.Clamp(Mathf.RoundToInt(roll),-63,63)+63)<<7) | (wheelsDown ? 16384 : 0));

        /// يفرز عجلات الهبوط (نازلة/مرفوعة) ويخفي شاشة HUD وزجاج العدادات. يستعملها الطيار ومجسم اللاعب الآخر عبر الشبكة.
        public static void SortParts(Transform root, out Renderer[] gearDownOut, out Renderer[] gearUpOut)
        {
            var down = new System.Collections.Generic.List<Renderer>();
            var up = new System.Collections.Generic.List<Renderer>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                for (var t = r.transform; t != null && t != root; t = t.parent)
                {
                    if (t.name.Contains("landingOn")) { down.Add(r); break; }
                    if (t.name.Contains("landingOff")) { up.Add(r); break; }
                    // شاشة HUD وزجاج العدادات شفافان في الأصل ولا يدعمهما المحمّل
                    if (t.name.Contains("yf23-hud") || t.name.Contains("instrGlass")) { r.enabled = false; break; }
                }
            }
            gearDownOut = down.ToArray();
            gearUpOut = up.ToArray();
        }

        PlayerController pc; CameraRig rig; WeaponSystem ws; Health hp;
        GameObject weaponHolder;
        BoxCollider body;
        Renderer[] gearDown, gearUp;
        float homeYaw;
        float yaw, pitch, roll, speed, throttle, sink;
        float avoidTimer, edgeTimer, prevFov, lastSay, hardLandTimer;
        bool airborne;
        string message = ""; float messageUntil;

        // صوت المحرك: مصدران يتناوبان على نفس المقطع بفارق نصف مدته، فلا تُسمع نقطة التكرار ولا يسكت الصوت أبداً
        AudioClip engineClip; AudioSource engineA, engineB; float clipLen, nextRestart;

        // أزرار اللمس (نقرأ اللمسات مباشرة لأن IMGUI لا يدعم إصبعين مع عصا الحركة)
        Rect upRect, downRect, exitRect, gaugeRect;
        bool exitPressed, upHeld, downHeld, exitWas, exitHeld;
        GUIStyle text;

        static readonly Color Glass = new Color(.04f, .07f, .10f, .86f);
        static readonly Color Accent = new Color(1f, .62f, .10f, 1f);
        static readonly Color Cyan = new Color(0f, .85f, 1f, 1f);
        static readonly Color Good = new Color(.20f, .95f, .45f, 1f);
        static readonly Color Danger = new Color(1f, .25f, .20f, 1f);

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
            homeYaw = transform.eulerAngles.y;
            yaw = homeYaw;

            SortParts(transform, out gearDown, out gearUp);
            SetGear(true);

            body = gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1.9f, 0f);
            body.size = new Vector3(3f, 2.6f, Length * .9f);

            SetupEngine();
        }

        // ===================== الصوت =====================
        void SetupEngine()
        {
            engineClip = Resources.Load<AudioClip>("Audio/jet_engine");
            clipLen = engineClip != null ? engineClip.length : 0f;
            engineA = NewEngineSource();
            engineB = NewEngineSource();
        }

        AudioSource NewEngineSource()
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = engineClip;
            a.loop = true;
            a.playOnAwake = false;
            a.spatialBlend = .5f;
            a.minDistance = 20f;
            a.maxDistance = 400f;
            a.dopplerLevel = 0f;
            a.priority = 0;
            a.ignoreListenerPause = true;
            return a;
        }

        void StartEngine()
        {
            if (engineClip == null || engineA == null) return;
            nextRestart = Time.unscaledTime + .5f;
            engineA.volume = engineB.volume = 0f;   // يبدآن صامتين ثم تفتحهما UpdateEngine تدريجياً (بلا طقطقة)
            engineA.Play(); engineA.time = 0f;
            engineB.Play(); engineB.time = Mathf.Min(clipLen * .5f, clipLen - .05f);
            engineA.pitch = engineB.pitch = .6f;
        }

        void StopEngine()
        {
            if (engineA != null) engineA.Stop();
            if (engineB != null) engineB.Stop();
        }

        void UpdateEngine(float dt)
        {
            if (engineClip == null || engineA == null || clipLen < .5f) return;
            // مراقب: إن توقف أي مصدر لأي سبب (فقدان تركيز النظام مثلاً) أعده فوراً
            if ((!engineA.isPlaying || !engineB.isPlaying) && Time.unscaledTime >= nextRestart) StartEngine();

            float load = speed / MaxSpeed;
            float pitchTarget = .65f + load * .6f + throttle * .15f;
            float volume = Mathf.Lerp(.45f, 1f, Mathf.Max(load, throttle));
            float k = 1f - Mathf.Exp(-3f * dt);
            float p = Mathf.Lerp(engineA.pitch, pitchTarget, k);
            engineA.pitch = engineB.pitch = p;

            // نافذتان sin: مجموع مربعيهما = 1 فيبقى الصوت ثابتاً ويختفي موضع القطع في كل مصدر عند صمته
            float tA = Mathf.Repeat(engineA.time / clipLen, 1f);
            float tB = Mathf.Repeat(engineB.time / clipLen, 1f);
            engineA.volume = volume * Mathf.Sin(Mathf.PI * tA);
            engineB.volume = volume * Mathf.Sin(Mathf.PI * tB);
        }

        void OnApplicationFocus(bool focus)
        {
            if (focus && Piloted) StartEngine();
        }

        // ===================== عام =====================
        void SetGear(bool isDown)
        {
            wheelsDown = isDown;
            foreach (var r in gearDown) if (r != null) r.enabled = isDown;
            foreach (var r in gearUp) if (r != null) r.enabled = !isDown;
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

        internal bool CanOfferSeat => isActiveAndEnabled && !Piloted && pc && PlayerNear && (!hp || !hp.IsDead);

        bool PlayerNear => !taken && pc.enabled && !pc.Dropping && pc.GroundedNow &&
            Vector3.Distance(pc.transform.position, transform.position) < 11f;

        float GroundHeight()
        {
            // المصادم الخاص بالطائرة معطّل أثناء القيادة فلا يصيبه الشعاع
            return Physics.Raycast(transform.position + Vector3.up * 3f, Vector3.down,
                out var hit, 1000f, Mask, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;
        }

        void Say(string s)
        {
            message = s; messageUntil = Time.unscaledTime + 2.5f; lastSay = Time.unscaledTime;
        }

        void SayOnce(string s, float cooldown)
        {
            if (Time.unscaledTime - lastSay < cooldown) return;
            Say(s);
        }

        internal bool TryBoardNearby(float nearestVehicleSquared)
        {
            if (!isActiveAndEnabled || Piloted || !FindRefs() || !PlayerNear || (hp != null && hp.IsDead) ||
                (pc.transform.position-transform.position).sqrMagnitude > nearestVehicleSquared) return false;
            if (Net.NetLobby.InRoom) Net.NetWorldSync.RequestSeat();
            else AcceptSeat();
            return true;
        }

        internal bool Summon(Vector3 point,float heading)
        {
            if(Piloted || taken || !FindRefs() || !pc.isActiveAndEnabled || !pc.GroundedNow) return false;
            Park(point,heading);
            Board();
            return Piloted;
        }

        internal bool AcceptSeat()
        {
            if (Piloted) return true;
            if (!isActiveAndEnabled || !FindRefs() || !PlayerNear || (hp != null && hp.IsDead) ||
                Time.timeScale <= 0f) return false;
            Board();
            return Piloted;
        }

        void Board()
        {
            if (!FindRefs()) return;
            Piloted = true;
            body.enabled = false;
            throttle = 0f; speed = 0f; pitch = 0f; roll = 0f; sink = 0f; airborne = false;
            avoidTimer = edgeTimer = hardLandTimer = 0f;
            yaw = transform.eulerAngles.y;

            pc.enabled = false;
            var cc = pc.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            if (rig.body != null) rig.body.gameObject.SetActive(false);
            rig.enabled = false;
            chaseArm = 24f;
            chaseBoom = default;
            chaseRotation = Quaternion.Euler(-pitch * .6f, yaw, 0f);
            if (rig.cam != null) prevFov = rig.cam.fieldOfView;
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(true);

            StartEngine();
            Say("اضغط الدفع + للإقلاع");
        }

        internal void FinishRound()
        {
            if (!Piloted || pc == null) return;
            transform.SetPositionAndRotation(ParkedPosition, Quaternion.Euler(0f, ParkedYaw, 0f));
            yaw = ParkedYaw;
            Leave(ParkedPosition + transform.right * 9f + Vector3.up, false);
        }

        void Leave(Vector3 playerPos, bool publish = true)
        {
            Piloted = false;
            airborne = false;
            SetGear(true);
            transform.rotation = Quaternion.Euler(0f,yaw,0f);
            StopEngine();
            ParkedPosition = transform.position; ParkedYaw = yaw;
            if (publish) Net.NetWorldSync.JetParked(ParkedPosition, ParkedYaw);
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
            if (rig.cam != null && prevFov > 1f) rig.cam.fieldOfView = prevFov;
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

        // ===================== اللمس =====================
        void Layout()
        {
            float W = Screen.width, H = Screen.height, s = H / 1080f;
            float bx = W - 196f * s, bw = 160f * s;
            upRect = new Rect(bx, H * .20f, bw, 120f * s);
            gaugeRect = new Rect(bx + bw * .5f - 34f * s, upRect.yMax + 12f * s, 68f * s, 330f * s);
            downRect = new Rect(bx, gaugeRect.yMax + 12f * s, bw, 120f * s);
            exitRect = new Rect(36f * s, 36f * s, 230f * s, 100f * s);
        }

        void ReadButtons()
        {
            Layout();
            bool exit = false;
            upHeld = downHeld = exitPressed = false;
            if (GameUI.SettingsOpen) { exitWas = exitHeld = false; return; }
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                Press(t.position, ref exit);
            }
            if (Input.touchCount == 0 && Input.GetMouseButton(0)) Press(Input.mousePosition, ref exit);
            exitPressed = exit && !exitWas; exitWas = exit; exitHeld = exit;
        }

        void Press(Vector2 screen, ref bool exit)
        {
            var p = new Vector2(screen.x, Screen.height - screen.y);
            if (exitRect.Contains(p)) exit = true;
            if (upRect.Contains(p)) upHeld = true;
            if (downRect.Contains(p)) downHeld = true;
        }

        // ===================== الطيران =====================
        void Update()
        {
            if (!FindRefs() || Time.timeScale <= 0f) return;
            if (!Piloted) return; // Boarding is an owned uGUI click, never a drag through a screen rectangle.
            ReadButtons();

            UpdateEngine(Time.deltaTime);

            if (hp != null && hp.IsDead)
            {
                airborne = false; speed = 0f;
                // the empty jet must not stay hanging in the air
                transform.SetPositionAndRotation(new Vector3(transform.position.x, GroundHeight(), transform.position.z),
                    Quaternion.Euler(0f, yaw, 0f));
                Leave(pc.transform.position);
                pc.enabled = false;
                if (ws != null) ws.enabled = false;
                return;
            }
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
            avoidTimer = Mathf.Max(0f, avoidTimer - dt);
            edgeTimer = Mathf.Max(0f, edgeTimer - dt);
            hardLandTimer = Mathf.Max(0f, hardLandTimer - dt);

            // ---- العودة التلقائية قرب حدود الخريطة (لا جدار يوقف الطائرة) ----
            float edge = Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.z));
            if (edge >= WorldLimit)
            {
                Vector3 toCenter = new Vector3(-pos.x, 0f, -pos.z);
                float wanted = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, wanted, 70f * dt);
                edgeTimer = .5f;
                SayOnce("اقتربت من الحدود: عودة تلقائية", 4f);
            }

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
                if (pos.y > Ceiling - 25f) wanted = Mathf.Min(wanted, -4f);   // سقف الارتفاع: انزل بلطف
                pitch = Mathf.MoveTowards(pitch, wanted, 40f * dt);
                roll = Mathf.MoveTowards(roll, -stick.x * 40f, 80f * dt);
                sink = speed < MinAirSpeed ? Mathf.MoveTowards(sink, (MinAirSpeed - speed) * .6f, 12f * dt)
                                           : Mathf.MoveTowards(sink, 0f, 20f * dt);
            }

            Vector3 forward = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            Vector3 move = (forward * speed + Vector3.down * sink) * dt;

            // ---- العوائق: لا تحطم ولا توقف. تنزلق الطائرة على السطح وتنعطف مبتعدة وترتفع ----
            float step = move.magnitude;
            if (speed > 1f && Physics.SphereCast(pos + Vector3.up * 2.2f, 1.5f, forward, out var wall,
                    step + Length * .55f, Mask, QueryTriggerInteraction.Ignore) && wall.normal.y < .6f)
            {
                avoidTimer = .7f;
                Vector3 flatN = new Vector3(wall.normal.x, 0f, wall.normal.z);
                Vector3 flatF = new Vector3(forward.x, 0f, forward.z);
                if (flatN.sqrMagnitude > .0001f && flatF.sqrMagnitude > .0001f)
                {
                    float side = Vector3.Cross(flatF.normalized, flatN.normalized).y >= 0f ? 1f : -1f;
                    yaw += side * 80f * dt;
                }
                if (airborne) pitch = Mathf.MoveTowards(pitch, 30f, 70f * dt);
                move = Vector3.ProjectOnPlane(move, wall.normal);
                if (speed < 6f) speed = 6f;   // لا توقف تام عند التماس
            }

            pos += move;
            // إن بقيت الطائرة داخل مجسم فاخرج منه صعوداً
            if (airborne && Physics.CheckSphere(pos + Vector3.up * 2.2f, 1.2f, Mask, QueryTriggerInteraction.Ignore))
                pos += Vector3.up * 14f * dt;

            pos.x = Mathf.Clamp(pos.x, -WorldLimit, WorldLimit);
            pos.z = Mathf.Clamp(pos.z, -WorldLimit, WorldLimit);
            pos.y = Mathf.Min(pos.y, Ceiling);

            if (!airborne) pos.y = Mathf.MoveTowards(pos.y, ground, 20f * dt);
            else if (pos.y <= ground + .15f)
            {
                // هبوط دائماً سليم: نخفف العنف تلقائياً بدل التحطم
                bool hard = pitch < -14f || speed > LandingMaxSpeed || sink >= 14f;
                airborne = false; pos.y = ground; pitch = 0f; sink = 0f;
                if (hard)
                {
                    speed *= .55f; hardLandTimer = 1.2f;
                    Say("هبوط قاسٍ — الطائرة سليمة. اضغط الدفع - للتوقف");
                }
                else Say("هبطت. اضغط الدفع - للتوقف");
            }

            transform.SetPositionAndRotation(pos, Quaternion.Euler(-pitch, yaw, roll));
            // اللاعب المخفي يتبع الطائرة حتى تُحمَّل تضاريس الجزيرة حولها
            pc.transform.position = pos;

            SetGear(!airborne || (pos.y - ground < 12f && speed < LandingMaxSpeed));
        }

        void LateUpdate()
        {
            if (!Piloted || rig == null || rig.cam == null || rig.enabled) return;
            float dt = Time.deltaTime;
            var cam = rig.cam.transform;
            chaseRotation = Quaternion.Slerp(chaseRotation, Quaternion.Euler(-pitch * .6f, yaw, 0f),
                1f - Mathf.Exp(-11f * dt));
            Quaternion look = chaseRotation * rig.VehicleView.Step(dt, false);
            Vector3 want = transform.position - look * Vector3.forward * 23f + Vector3.up * 6.5f;
            // لا تنزل الكاميرا تحت الأرض
            if (Physics.Raycast(want + Vector3.up * 30f, Vector3.down, out var hit, 40f, Mask, QueryTriggerInteraction.Ignore)
                && want.y < hit.point.y + 1.5f && hit.point.y < transform.position.y + 8f)
                want.y = hit.point.y + 1.5f;
            Vector3 pivot = transform.position + Vector3.up * 2f;
            Vector3 arm = want - pivot;
            float len = arm.magnitude;
            Vector3 dir = arm / Mathf.Max(.001f, len);
            float clear = CameraClearance.Reach(rig.cam, pivot, dir, len, .34f, Mask);
            chaseArm = chaseBoom.Resolve(len, clear, Mathf.Min(dt,.05f));
            want = pivot + dir * chaseArm;
            // Lift above the disabled pilot hull if the trailing arm is trapped behind scenery.
            float lift = 2.25f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f, 12f, chaseArm)));
            want = CameraClearance.Offset(rig.cam, want, Vector3.up * lift, .24f, Mask);
            cam.position = want;
            cam.rotation = Quaternion.LookRotation(transform.position + Vector3.up * 2f + look * Vector3.forward * 12f - want);
            // زاوية رؤية أوسع مع السرعة تعطي إحساساً بالانطلاق
            float fov = Mathf.Lerp(62f, 78f, Mathf.Clamp01(speed / MaxSpeed));
            rig.cam.fieldOfView = Mathf.Lerp(rig.cam.fieldOfView, fov, 1f - Mathf.Exp(-4f * dt));
        }

        // ===================== الواجهة =====================
        void MakeStyle()
        {
            text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            var font = Resources.Load<Font>("Fonts/ArabicFont");
            if (font != null) text.font = font;
            text.normal.textColor = Color.white;
            text.wordWrap = false;
        }

        static void Fill(Rect r, Color c, float rad)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, rad);
        }

        static void Frame(Rect r, Color c, float w, float rad)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, w, rad);
        }

        static readonly string[] Instruments = { "السرعة كم/س", "الارتفاع م", "الاتجاه" };
        static readonly string[] Units = NumberLabels(512, "");
        static readonly string[] Degrees = NumberLabels(360, "°");
        static readonly string[] Percent = NumberLabels(101, "%");
        readonly System.Collections.Generic.Dictionary<string, string> shaped =
            new System.Collections.Generic.Dictionary<string, string>(24);

        static string[] NumberLabels(int count, string suffix)
        {
            var labels = new string[count];
            for (int i = 0; i < count; i++) labels[i] = i.ToString() + suffix;
            return labels;
        }

        static string Readout(float value)
        {
            int rounded = Mathf.RoundToInt(value);
            return rounded >= 0 && rounded < Units.Length ? Units[rounded] : rounded.ToString();
        }

        void Label(Rect r, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter)
        {
            text.fontSize = Mathf.Max(10, size);
            text.alignment = a;
            text.normal.textColor = c;
            if (!string.IsNullOrEmpty(s) && !char.IsDigit(s[0]))
            {
                if (!shaped.TryGetValue(s, out var formatted))
                {
                    formatted = ArabicText.Fix(s);
                    if (shaped.Count < 32) shaped[s] = formatted;
                }
                s = formatted;
            }
            GUI.Label(r, s, text);
        }

        // زر زجاجي: ظل، جسم، إطار مضيء، لمعة علوية
        void Button(Rect r, string label, bool pressed, Color accent, int size)
        {
            float s = Screen.height / 1080f, rad = 20f * s;
            Fill(new Rect(r.x, r.y + 6f * s, r.width, r.height), new Color(0f, 0f, 0f, .45f), rad);
            Fill(r, pressed ? Color.Lerp(Glass, accent, .6f) : Glass, rad);
            Frame(r, pressed ? Color.white : accent, 3f * s, rad);
            Fill(new Rect(r.x + 10f * s, r.y + 8f * s, r.width - 20f * s, r.height * .26f), new Color(1f, 1f, 1f, pressed ? .02f : .07f), rad * .6f);
            Label(r, label, size, Color.white);
        }

        void Gauge()
        {
            float s = Screen.height / 1080f;
            var g = gaugeRect;
            Fill(g, Glass, 16f * s);
            Frame(g, Accent, 3f * s, 16f * s);
            float inner = g.height - 20f * s;
            float h = Mathf.Max(0f, inner * throttle);
            Color c = Color.Lerp(Good, Danger, Mathf.InverseLerp(.65f, 1f, throttle));
            if (h > 2f) Fill(new Rect(g.x + 10f * s, g.yMax - 10f * s - h, g.width - 20f * s, h), c, 8f * s);
            for (int i = 0; i <= 4; i++)
            {
                float y = g.yMax - 10f * s - inner * i / 4f;
                Fill(new Rect(g.x + 4f * s, y - 1f * s, 12f * s, 2f * s), new Color(1f, 1f, 1f, .75f), 0f);
                Fill(new Rect(g.xMax - 16f * s, y - 1f * s, 12f * s, 2f * s), new Color(1f, 1f, 1f, .75f), 0f);
            }
            Label(g, Percent[Mathf.Clamp(Mathf.RoundToInt(throttle * 100f), 0, 100)], Mathf.RoundToInt(28f * s), Color.white);
        }

        // أفق صناعي: السماء والأرض يميلان مع الطائرة، ورمز الطائرة ثابت
        void Horizon(Vector2 center, float size)
        {
            float s = Screen.height / 1080f;
            var box = new Rect(center.x - size * .5f, center.y - size * .5f, size, size);
            Fill(box, new Color(0f, 0f, 0f, .35f), size * .5f);
            GUI.BeginClip(box);
            var old = GUI.matrix;
            var pivot = new Vector2(size * .5f, size * .5f);
            GUIUtility.RotateAroundPivot(roll, pivot);
            float ppd = size / 60f;
            float hy = size * .5f + pitch * ppd;
            Fill(new Rect(-size, hy - size * 2f, size * 3f, size * 2f), new Color(.16f, .42f, .85f, .60f), 0f);
            Fill(new Rect(-size, hy, size * 3f, size * 2f), new Color(.42f, .28f, .14f, .70f), 0f);
            Fill(new Rect(-size, hy - 1.5f * s, size * 3f, 3f * s), Color.white, 0f);
            for (int d = -30; d <= 30; d += 10)
            {
                if (d == 0) continue;
                float w = (d % 20 == 0 ? .36f : .22f) * size;
                Fill(new Rect(size * .5f - w * .5f, hy - d * ppd - 1f * s, w, 2f * s), new Color(1f, 1f, 1f, .85f), 0f);
            }
            GUI.matrix = old;
            Fill(new Rect(size * .5f - 34f * s, size * .5f - 2f * s, 26f * s, 4f * s), Accent, 0f);
            Fill(new Rect(size * .5f + 8f * s, size * .5f - 2f * s, 26f * s, 4f * s), Accent, 0f);
            Fill(new Rect(size * .5f - 3f * s, size * .5f - 3f * s, 6f * s, 6f * s), Accent, 3f * s);
            GUI.EndClip();
            Frame(box, Accent, 3f * s, size * .5f);
        }

        void Chip(Rect r, string s, Color c, bool on)
        {
            float k = Screen.height / 1080f;
            Fill(r, new Color(c.r * .25f, c.g * .25f, c.b * .25f, on ? .92f : .55f), 14f * k);
            Frame(r, on ? c : new Color(c.r, c.g, c.b, .35f), 2.5f * k, 14f * k);
            Label(r, s, Mathf.RoundToInt(26f * k), on ? Color.white : new Color(1f, 1f, 1f, .5f));
        }

        void OnGUI()
        {
            if (GameUI.SettingsOpen || pc == null || rig == null || Time.timeScale <= 0f) return;
            if (text == null) MakeStyle();
            Layout();
            float W = Screen.width, H = Screen.height, s = H / 1080f;

            if (Piloted)
            {
                // لوحة العدادات العلوية: السرعة | الارتفاع | الاتجاه
                var panel = new Rect(W * .5f - 390f * s, 24f * s, 780f * s, 112f * s);
                Fill(new Rect(panel.x, panel.y + 6f * s, panel.width, panel.height), new Color(0f, 0f, 0f, .4f), 22f * s);
                Fill(panel, Glass, 22f * s);
                Frame(panel, Accent, 3f * s, 22f * s);
                float cw = panel.width / 3f;
                int hdg = Mathf.RoundToInt(Mathf.Repeat(yaw, 360f)) % 360;
                for (int i = 0; i < 3; i++)
                {
                    string reading = i == 0 ? Readout(speed * 3.6f) :
                        i == 1 ? Readout(Mathf.Max(0f, transform.position.y)) : Degrees[hdg];
                    var cell = new Rect(panel.x + cw * i, panel.y, cw, panel.height);
                    Label(new Rect(cell.x, cell.y + 8f * s, cell.width, 34f * s), Instruments[i], Mathf.RoundToInt(24f * s), new Color(1f, 1f, 1f, .7f));
                    Label(new Rect(cell.x, cell.y + 40f * s, cell.width, 64f * s), reading, Mathf.RoundToInt(56f * s), i == 0 ? Cyan : Color.white);
                    if (i > 0) Fill(new Rect(cell.x, cell.y + 18f * s, 2f * s, cell.height - 36f * s), new Color(1f, 1f, 1f, .15f), 0f);
                }

                // أفق صناعي يسار الوسط
                Horizon(new Vector2(W * .5f - 460f * s, 250f * s), 190f * s);

                // مؤشرات الحالة
                float cy = panel.yMax + 18f * s, chipW = 190f * s, chipH = 52f * s, gap = 12f * s;
                float x0 = W * .5f - (chipW * 3f + gap * 2f) * .5f;
                bool stall = airborne && speed < MinAirSpeed + 2f;
                bool flash = Mathf.Repeat(Time.unscaledTime, .6f) < .35f;
                Chip(new Rect(x0, cy, chipW, chipH), "العجلات", Good, !airborne || (gearDown != null && gearDown.Length > 0 && gearDown[0] != null && gearDown[0].enabled));
                Chip(new Rect(x0 + chipW + gap, cy, chipW, chipH), "فقدان السرعة", Danger, stall && flash);
                Chip(new Rect(x0 + (chipW + gap) * 2f, cy, chipW, chipH), "تفادي تلقائي", Cyan, (avoidTimer > 0f || edgeTimer > 0f || hardLandTimer > 0f) && flash);

                // أزرار الدفع والمقياس والنزول
                Button(upRect, "+", upHeld, Good, Mathf.RoundToInt(72f * s));
                Gauge();
                Button(downRect, "-", downHeld, Danger, Mathf.RoundToInt(72f * s));
                Label(new Rect(upRect.x, upRect.y - 40f * s, upRect.width, 36f * s), "الدفع", Mathf.RoundToInt(26f * s), new Color(1f, 1f, 1f, .75f));
                Button(exitRect, "انزل", exitHeld, airborne ? new Color(.6f, .6f, .6f, 1f) : Accent, Mathf.RoundToInt(40f * s));
            }

            if (Time.unscaledTime < messageUntil)
            {
                var m = new Rect(W * .5f - 360f * s, H * .30f, 720f * s, 72f * s);
                Fill(m, new Color(0f, 0f, 0f, .6f), 18f * s);
                Frame(m, new Color(1f, 1f, 1f, .25f), 2f * s, 18f * s);
                Label(m, message, Mathf.RoundToInt(34f * s), Color.white);
            }
        }
    }
    /// صوت محرك الطائرة كما يسمعه اللاعب الآخر: مصدران بنافذتي sin يتناوبان فلا تُسمع نقطة التكرار.
    public class JetEngineLoop : MonoBehaviour
    {
        AudioClip clip; AudioSource a, b; float len, load;

        public static JetEngineLoop Attach(GameObject g)
        {
            var c = Resources.Load<AudioClip>("Audio/jet_engine");
            if (c == null || g == null) return null;
            var l = g.AddComponent<JetEngineLoop>();
            l.Init(c);
            return l;
        }

        void Init(AudioClip c)
        {
            clip = c; len = c.length;
            a = NewSource(); b = NewSource();
            a.volume = b.volume = 0f;
            a.pitch = b.pitch = .65f;
            a.Play(); a.time = 0f;
            b.Play(); b.time = Mathf.Min(len * .5f, len - .05f);
        }

        AudioSource NewSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false;
            s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 28f; s.maxDistance = 1100f; s.dopplerLevel = 0f;
            return s;
        }

        public void SetLoad(float l) { load = Mathf.Clamp01(l); }

        void Update()
        {
            if (clip == null || a == null || b == null || len < .5f) return;
            if (!a.isPlaying) a.Play();
            if (!b.isPlaying) b.Play();
            float p = Mathf.Lerp(a.pitch, .65f + load * .6f, 1f - Mathf.Exp(-3f * Time.deltaTime));
            a.pitch = b.pitch = p;
            float vol = Mathf.Lerp(.45f, 1f, load);
            a.volume = vol * Mathf.Sin(Mathf.PI * Mathf.Repeat(a.time / len, 1f));
            b.volume = vol * Mathf.Sin(Mathf.PI * Mathf.Repeat(b.time / len, 1f));
        }
    }
}
