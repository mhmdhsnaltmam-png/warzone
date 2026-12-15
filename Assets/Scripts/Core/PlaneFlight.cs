using UnityEngine;

namespace WarZone
{
    /// مقاتلة قابلة للقيادة (YF-23): اقترب واضغط RIDE JET. عصا الحركة = توجيه، THR+/THR- = المحرك، BOOST = دفع إضافي.
    /// أقلع بسرعة > 46 م/ث مع سحب العصا للأعلى، وللنزول: اهبط وأوقف الطائرة ثم EXIT.
    /// الملفات: Assets/Resources/Real/Plane_YF23.bytes (GLB) و Assets/Resources/Audio/jet_engine.ogg
    public class PlaneFlight : MonoBehaviour
    {
        public bool Flying;

        const float StallSpeed = 36f, RotateSpeed = 46f, MaxSpeed = 120f, BoostSpeed = 175f;

        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy; GameObject weaponHolder;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        Collider[] cols; Vector3 homePos; float homeYaw;
        float yaw, pitch, roll, yawRate, speed, throttle, agl;
        bool camFpv, onGround;
        float thrUpHeld = -9f, thrDownHeld = -9f, boostHeld = -9f;
        float warnUntil; string warnText = "";
        float oldFar = 800f;
        AudioSource engine;
        static AudioClip engineClip; static bool clipTried;
        GUIStyle sBtn, sBig, sHud;

        public static GameObject Create(Transform parent, Vector3 pos, float yaw)
        {
            GameObject g = null;
            if (GlbLoader.Available("Plane_YF23")) g = GlbLoader.Spawn("Plane_YF23", 18f, parent, pos, yaw, true, false);
            if (g == null) g = BuildFallback(parent, pos, yaw);
            g.name = "FlyableJet";
            g.AddComponent<PlaneFlight>();
            return g;
        }

        // مجسم بديل بسيط إن لم يُوضَع ملف الـ GLB بعد
        static GameObject BuildFallback(Transform parent, Vector3 pos, float yaw)
        {
            var root = new GameObject("FlyableJet");
            root.transform.SetParent(parent, false);
            var mesh = new GameObject("Mesh");
            mesh.transform.SetParent(root.transform, false);
            var grey = new Color(.18f, .19f, .21f);
            Gfx.Prim(PrimitiveType.Cube, mesh.transform, new Vector3(0, 1.4f, 0), new Vector3(1.6f, 1.3f, 14f), grey, false);
            Gfx.Prim(PrimitiveType.Cube, mesh.transform, new Vector3(0, 1.2f, -1f), new Vector3(12f, .25f, 5f), grey, false);
            Gfx.Prim(PrimitiveType.Cube, mesh.transform, new Vector3(-1.4f, 2.3f, -6f), new Vector3(.2f, 2f, 2f), grey, false);
            Gfx.Prim(PrimitiveType.Cube, mesh.transform, new Vector3(1.4f, 2.3f, -6f), new Vector3(.2f, 2f, 2f), grey, false);
            Gfx.Prim(PrimitiveType.Cube, mesh.transform, new Vector3(0, 1.4f, 7.5f), new Vector3(.9f, .9f, 3f), new Color(.1f, .1f, .12f), false);
            var bc = root.AddComponent<BoxCollider>();
            bc.size = new Vector3(12f, 3f, 16f); bc.center = new Vector3(0, 1.5f, 0);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return root;
        }

        void Start()
        {
            homePos = transform.position; homeYaw = transform.eulerAngles.y;
            visual = transform.childCount > 0 ? transform.GetChild(0) : null;
            if (visual != null) visualBasePos = visual.localPosition;
            yawOffset = PlayerPrefs.GetFloat("jet_yaw", 0f);
            ApplyVisual();
            cols = GetComponentsInChildren<Collider>();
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

        float GroundHeight(Vector3 p, out bool water)
        {
            float h;
            if (Physics.Raycast(new Vector3(p.x, p.y + 80f, p.z), Vector3.down, out var rh, 4000f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                h = rh.point.y;
            else h = IslandTerrainStreamer.SampleHeight(p.x, p.z);
            water = h < -3f;
            return Mathf.Max(h, -3.2f);
        }

        static bool IsTerrain(Collider c) { return c != null && c.name.StartsWith("IslandCell"); }

        void Warn(string s) { warnText = s; warnUntil = Time.time + 2f; }

        // ---------- صوت المحرك ----------
        void StartEngine()
        {
            if (!clipTried)
            {
                clipTried = true;
                engineClip = Resources.Load<AudioClip>("Audio/jet_engine");
                if (engineClip == null) engineClip = Sfx.Get("uav_large_motor");
            }
            if (engineClip == null) return;
            if (engine == null) engine = gameObject.AddComponent<AudioSource>();
            engine.clip = engineClip;
            engine.loop = true; engine.playOnAwake = false;
            engine.spatialBlend = .35f; engine.dopplerLevel = 0f;
            engine.minDistance = 40f; engine.maxDistance = 900f;
            engine.volume = .4f; engine.pitch = .75f;
            engine.ignoreListenerPause = true;
            if (!engine.isPlaying) engine.Play();
        }

        void StopEngine()
        {
            if (engine != null && engine.isPlaying) engine.Stop();
        }

        // ---------- ركوب / نزول ----------
        void Enter()
        {
            FindRefs();
            if (pc == null || rig == null) return;
            Flying = true;
            pc.enabled = false;
            var cc = pc.GetComponent<CharacterController>(); if (cc != null) cc.enabled = false;
            if (ws != null) ws.enabled = false;
            if (weaponHolder != null) weaponHolder.SetActive(false);
            var gui = Object.FindFirstObjectByType<GameUI>(); if (gui != null) gui.SetFlight(true);
            if (rig.body != null) rig.body.SetVisible(false);
            rig.enabled = false;
            if (rig.cam != null) { oldFar = rig.cam.farClipPlane; rig.cam.farClipPlane = 3000f; }
            yaw = transform.eulerAngles.y; pitch = 0f; roll = 0f; yawRate = 0f; speed = 0f; throttle = 0f;
            if (cols != null) foreach (var c in cols) if (c != null) c.enabled = false;
            StartEngine();
        }

        void Exit(bool crashed)
        {
            Flying = false;
            StopEngine();
            Vector3 p = transform.position;
            if (crashed)
            {
                transform.position = homePos;
                transform.rotation = Quaternion.Euler(0, homeYaw, 0);
            }
            else
            {
                bool w;
                float gy = GroundHeight(p, out w);
                transform.position = new Vector3(p.x, gy, p.z);
                transform.rotation = Quaternion.Euler(0, yaw, 0);
            }
            speed = 0f; throttle = 0f;
            if (cols != null) foreach (var c in cols) if (c != null) c.enabled = true;
            Vector3 land = transform.position;
            if (pc != null)
            {
                pc.enabled = true;
                pc.Teleport(land + transform.right * 11f + Vector3.up * 1.2f);
            }
            if (ws != null) ws.enabled = true;
            if (weaponHolder != null) weaponHolder.SetActive(true);
            var gui2 = Object.FindFirstObjectByType<GameUI>(); if (gui2 != null) gui2.SetFlight(false);
            if (rig != null)
            {
                rig.enabled = true; rig.yaw = yaw; rig.pitch = 0f;
                if (rig.cam != null) rig.cam.farClipPlane = oldFar;
                if (rig.body != null) rig.body.SetVisible(!rig.firstPerson);
            }
        }

        void Crash()
        {
            Fx.Explosion(transform.position, 12f);
            Sfx.Play("explosion", transform.position, 1f, 1f, .9f);
            Exit(true);
        }

        // ---------- الطيران ----------
        void Update()
        {
            if (!Flying) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, .05f);
            Vector2 j = joy != null ? joy.Value : Vector2.zero;
            Vector3 pos = transform.position;

            bool water0;
            float gy0 = GroundHeight(pos, out water0);
            agl = pos.y - gy0;
            Vector3 fwd0 = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            onGround = agl < 1.0f && fwd0.y < .12f;

            if (Time.time - thrUpHeld < .15f) throttle += .55f * dt;
            if (Time.time - thrDownHeld < .15f) throttle -= .55f * dt;
            throttle = Mathf.Clamp01(throttle);
            bool boosting = Time.time - boostHeld < .15f && throttle > .5f;
            float targetSpeed = throttle * (boosting ? BoostSpeed : MaxSpeed);
            float acc = targetSpeed > speed ? (boosting ? 45f : 22f) : (onGround ? 14f : 10f);
            speed = Mathf.MoveTowards(speed, targetSpeed, acc * dt);
            speed -= Mathf.Sin(pitch * Mathf.Deg2Rad) * 7f * dt;
            speed = Mathf.Clamp(speed, 0f, BoostSpeed + 30f);

            float lift = Mathf.Clamp01((speed - StallSpeed * .7f) / (StallSpeed * .45f));
            if (onGround)
            {
                float steer = Mathf.Clamp01(speed / 18f);
                yawRate = Mathf.MoveTowards(yawRate, j.x * 38f * steer, 140f * dt);
                float wantPitch = (speed > RotateSpeed && j.y > .15f) ? j.y * 24f : 0f;
                pitch = Mathf.MoveTowards(pitch, wantPitch, 28f * dt);
                roll = Mathf.MoveTowards(roll, 0f, 60f * dt);
            }
            else
            {
                float want = Mathf.Clamp(j.y * 45f, -45f, 55f);
                want = Mathf.Lerp(-32f, want, lift);
                pitch = Mathf.MoveTowards(pitch, want, (lift < 1f ? 22f : 55f) * dt);
                roll = Mathf.MoveTowards(roll, -j.x * 65f * lift, 95f * dt);
                float targetYaw = (-roll * .5f + j.x * 8f) * lift;
                yawRate = Mathf.MoveTowards(yawRate, targetYaw, 120f * dt);
            }
            yaw += yawRate * dt;

            transform.rotation = Quaternion.Euler(-pitch, yaw, roll);
            Vector3 fwd = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            float sink = onGround ? 0f : (1f - lift) * 26f;
            Vector3 vel = fwd * speed + Vector3.down * sink;

            // اصطدام أمامي بالمباني والمركبات (الأرض تُعالَج بالارتفاع)
            if (speed > 3f && Physics.SphereCast(pos + Vector3.up * 1.2f, 2f, fwd, out var fh, speed * dt + 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && !IsTerrain(fh.collider) && !fh.collider.transform.IsChildOf(transform)
                && fh.collider.GetComponentInParent<PlayerController>() == null)
            {
                if (speed > 22f) { Crash(); return; }
                speed = 0f; throttle = Mathf.Min(throttle, .1f);
                return;
            }

            Vector3 np = pos + vel * dt;
            np.x = Mathf.Clamp(np.x, -2100f, 2100f);
            np.z = Mathf.Clamp(np.z, -2100f, 2100f);
            np.y = Mathf.Min(np.y, 1500f);
            bool water;
            float g2 = GroundHeight(np, out water);
            float pen = g2 - np.y;
            if (pen > -.05f)
            {
                bool hard = vel.y < -11f || pitch < -24f || Mathf.Abs(roll) > 38f;
                if (water || pen > 2.5f || (hard && speed > 18f)) { Crash(); return; }
                np.y = g2;
                if (pitch < 0f) pitch = Mathf.MoveTowards(pitch, 0f, 45f * dt);
            }
            transform.position = np;
            if (pc != null) pc.transform.position = np;

            if (engine != null && engine.isPlaying)
            {
                engine.pitch = Mathf.Lerp(.75f, 1.5f, Mathf.Clamp01(throttle * .8f + speed / BoostSpeed * .2f));
                engine.volume = Mathf.Lerp(.35f, 1f, throttle);
            }
        }

        void LateUpdate()
        {
            if (!Flying || rig == null || rig.cam == null) return;
            var cam = rig.cam.transform;
            if (camFpv)
            {
                cam.position = transform.position + transform.up * 2.1f + transform.forward * 3.5f;
                cam.rotation = transform.rotation;
                return;
            }
            Vector3 f = Quaternion.Euler(-pitch * .5f, yaw, 0f) * Vector3.forward;
            Vector3 want = transform.position - f * 30f + Vector3.up * 8f;
            float cg = IslandTerrainStreamer.SampleHeight(want.x, want.z) + 3f;
            if (want.y < cg) want.y = cg;
            cam.position = Vector3.Lerp(cam.position, want, 1f - Mathf.Exp(-7f * Time.deltaTime));
            Vector3 look = transform.position + f * 15f - cam.position;
            if (look.sqrMagnitude < .01f) look = f;
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(look, Vector3.up), 1f - Mathf.Exp(-9f * Time.deltaTime));
        }

        // ---------- الواجهة ----------
        void MakeStyles()
        {
            if (sBtn != null) return;
            sBtn = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.Max(12, Screen.height / 50),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            sBig = new GUIStyle(sBtn) { fontSize = Mathf.Max(14, Screen.height / 42) };
            sHud = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(12, Screen.height / 48),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }

        void OnGUI()
        {
            FindRefs();
            if (pc == null) return;
            MakeStyles();
            float W = Screen.width, H = Screen.height, gap = H * .012f;

            if (!Flying)
            {
                if ((pc.transform.position - transform.position).sqrMagnitude < 24f * 24f)
                {
                    float bw = Mathf.Clamp(W * .18f, 150f, 230f), bh = Mathf.Clamp(H * .085f, 48f, 76f);
                    float x = W - bw - 18f, y = H - bh * 2f - 44f;
                    if (GUI.Button(new Rect(x, y, bw, bh), "RIDE JET", sBig)) Enter();
                    if (GUI.Button(new Rect(x, y - bh * .8f - gap, bw, bh * .75f), "ROT 90", sBtn))
                    {
                        yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                        PlayerPrefs.SetFloat("jet_yaw", yawOffset); ApplyVisual();
                    }
                }
                return;
            }

            // لوحة القياسات
            var panel = new Rect(W * .5f - W * .22f, H * .015f, W * .44f, H * .075f);
            GUI.Box(panel, GUIContent.none);
            sHud.normal.textColor = new Color(.6f, 1f, .6f);
            GUI.Label(panel, "JET   SPD " + Mathf.RoundToInt(speed * 3.6f) + " km/h   ALT " + Mathf.RoundToInt(Mathf.Max(0f, agl)) + " m   THR " + Mathf.RoundToInt(throttle * 100f) + "%", sHud);

            // يسار: خروج / كاميرا / تدوير المجسم
            float fs = Mathf.Clamp(H * .13f, 64f, 120f);
            float lx = W * .015f, ly = H * .015f;
            if (GUI.Button(new Rect(lx, ly, fs, fs * .7f), onGround && speed < 10f ? "EXIT" : "LAND TO EXIT", sBtn))
            {
                if (onGround && speed < 10f) Exit(false);
                else Warn("LAND AND STOP TO EXIT");
            }
            if (GUI.Button(new Rect(lx, ly + (fs * .7f + gap), fs, fs * .7f), camFpv ? "CAM: COCKPIT" : "CAM: CHASE", sBtn)) camFpv = !camFpv;
            if (GUI.Button(new Rect(lx, ly + (fs * .7f + gap) * 2f, fs, fs * .7f), "ROT 90", sBtn))
            {
                yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                PlayerPrefs.SetFloat("jet_yaw", yawOffset); ApplyVisual();
            }

            // يمين (أسفل): محرك ودفع إضافي
            float rx = W - fs - W * .05f, ry = H - (fs * .8f + gap) * 3f - H * .03f;
            if (GUI.RepeatButton(new Rect(rx, ry, fs, fs * .8f), "BOOST", sBig)) boostHeld = Time.time;
            if (GUI.RepeatButton(new Rect(rx, ry + fs * .8f + gap, fs, fs * .8f), "THR +", sBig)) thrUpHeld = Time.time;
            if (GUI.RepeatButton(new Rect(rx, ry + (fs * .8f + gap) * 2f, fs, fs * .8f), "THR -", sBig)) thrDownHeld = Time.time;

            // شريط المحرك
            var old = GUI.color;
            float bx = W - W * .022f, by = H * .22f, bhh = H * .4f;
            GUI.color = new Color(0f, 0f, 0f, .55f);
            GUI.DrawTexture(new Rect(bx, by, 12f, bhh), Texture2D.whiteTexture);
            GUI.color = new Color(.3f, .9f, 1f, .95f);
            GUI.DrawTexture(new Rect(bx, by + bhh * (1f - throttle), 12f, bhh * throttle), Texture2D.whiteTexture);
            GUI.color = old;

            if (Time.time < warnUntil)
            {
                sHud.normal.textColor = new Color(1f, .85f, .2f);
                GUI.Label(new Rect(W * .3f, H * .2f, W * .4f, H * .08f), warnText, sHud);
            }
        }
    }
}
