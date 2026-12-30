using UnityEngine;

namespace WarZone
{
    /// كاميرا منظور أول/ثالث مع انتقال ناعم وارتداد وتصويب واهتزاز تدريجي.
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig I;

        public PlayerController player;
        public SoldierModel body;
        public Camera cam;

        // PUBG-style default: keep the third-person soldier visible on spawn.
        // The existing view toggle still allows switching to first-person.
        public bool firstPerson = false;
        public float yaw, pitch, baseFov = 70f;
        TraversalFrame frame;
        float pivotY, filteredPace;
        internal VehicleOrbit VehicleView;

        internal void LookPad(Vector2 pixels)
        {
            if (isActiveAndEnabled) { AddLook(pixels); return; }
            if (Screen.height <= 0 || Time.timeScale <= 0f ||
                !(TrainingCar.Instance || (JetFlight.Instance && JetFlight.Instance.Piloted))) return;
            float scale = 200f / Screen.height * Sens;
            VehicleView.Drag(pixels.x * scale, -pixels.y * scale);
        }
        Vector2 pendingLook, touchThisFrame;
        bool restoreAim;
        bool transportView;
        float departure, exitAge;
        WeaponSystem combat;
        internal void BindCombat(WeaponSystem weapons) => combat = weapons;
        public bool aiming;

        float adsFov = 45f;
        float requestedAdsFov = 45f;
        float shake;
        float shakeClock;

        Vector2 recoil;

        Vector3 smoothPosition;
        float dropTilt;
        bool cameraReady;

        float bobPhase;
        float bobBlend;
        float aimEase;
        float smoothDist;
        bool distReady;

        const int IgnoreMask = ~(1 << 2);
        static float sensitivity = 1f;
        Optic activeOptic;
        public float ironSensitivity, holoSensitivity, reflexSensitivity, mediumSensitivity, sniperSensitivity;
        public static float Sens
        {
            get => sensitivity;
            set { sensitivity = Mathf.Clamp(value, .3f, 2.5f); PlayerPrefs.SetFloat("sens", sensitivity); }
        }

        public void Init(PlayerController p, SoldierModel b, Camera c)
        {
            I = this;
            player = p;
            body = b;
            cam = c;
            sensitivity = PlayerPrefs.GetFloat("sens", 1f);
            reflexSensitivity = PlayerPrefs.GetFloat("adsReflex", 1f);
            ironSensitivity = PlayerPrefs.GetFloat("adsIron", reflexSensitivity);
            holoSensitivity = PlayerPrefs.GetFloat("adsHolo", reflexSensitivity);
            mediumSensitivity = PlayerPrefs.GetFloat("adsMedium", 1f);
            sniperSensitivity = PlayerPrefs.GetFloat("adsSniper", 1f);
            baseFov = PlayerPrefs.GetFloat("fov", 70f);

            cam.fieldOfView = baseFov;
            cam.nearClipPlane = .03f;
            cam.farClipPlane = 2400f;
            cam.useOcclusionCulling = true; // Only baked occluders participate.

            if (body != null)
                body.SetVisible(!firstPerson);

            cameraReady = false;
            dropTilt = 0f; distReady = false;
        }

        /// إدخال السحب بالبكسل، مستقل عن دقة الشاشة.
        public void AddLook(Vector2 px)
        {
            // الحساسية تتناسب مع التكبير: منظار 8x أبطأ بكثير من نقطة حمراء.
            if (!isActiveAndEnabled || Time.timeScale <= 0f || Screen.height <= 0) return;
            float current = cam != null ? cam.fieldOfView : baseFov;
            float zoomK = Mathf.Clamp(Mathf.Tan(current * Mathf.Deg2Rad * .5f) /
                Mathf.Tan(Mathf.Max(1f, baseFov) * Mathf.Deg2Rad * .5f), .06f, 1f);
            float gain;
            switch (activeOptic)
            {
                case Optic.Scope8: gain = sniperSensitivity; break;
                case Optic.Acog: gain = mediumSensitivity; break;
                case Optic.Holo: gain = holoSensitivity; break;
                case Optic.RedDot: gain = reflexSensitivity; break;
                default: gain = ironSensitivity; break;
            }
            float k = 200f / Screen.height * Sens * zoomK * Mathf.Lerp(1f, gain, aimEase);

            if (frame.Drag(px.x * k, -px.y * k, pitch)) return;
            touchThisFrame += new Vector2(px.x * k, -px.y * k);
        }

        public void AddRecoil(float up, float side)
        {
            recoil += new Vector2(up, side * .45f);
        }

        public static void Shake(float m)
        {
            if (I != null)
                I.shake = Mathf.Max(I.shake, m);
        }

        internal float AdsProgress => cam == null ? 0f :
            Mathf.InverseLerp(baseFov, adsFov, cam.fieldOfView);

        internal void SetBaseFov(float value)
        {
            baseFov = Mathf.Clamp(value, 60f, 100f);
            // Settings can change while the current optic is still active.
            if (aiming) SetAim(true, requestedAdsFov, activeOptic);
        }

        public void SetAim(bool a, float zoomFov, Optic optic = Optic.Iron)
        {
            if (a) CombatView();
            aiming = a;
            requestedAdsFov = zoomFov;
            float magnification = optic == Optic.Scope8 ? 8f : optic == Optic.Acog ? 4f : 1f;
            adsFov = magnification > 1f
                ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * .5f) / magnification)
                : Mathf.Min(zoomFov, baseFov - 1f);
            activeOptic = optic;
        }

        internal bool Viewing => frame.Viewing || restoreAim;
        internal bool OffsetView => Viewing || Mathf.Abs(dropTilt) > .01f || departure > 0;

        internal void SelectFrame(TraversalFrame.Mode mode)
        {
            if (firstPerson || !isActiveAndEnabled || !player || player.OnTransport || aiming) return;
            touchThisFrame = pendingLook = Vector2.zero;
            frame.Select(mode, pitch);
        }

        // Also covers actions requested before this frame's LateUpdate (grenade/melee).
        internal Ray CombatView()
        {
            restoreAim |= OffsetView;
            if (restoreAim) { frame = default; departure = dropTilt = 0f; }
            if (restoreAim && player)
                return new Ray(player.transform.position + Vector3.up * player.EyeHeight,
                    Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward);
            return cam ? new Ray(cam.transform.position, cam.transform.forward) : default;
        }

        void OnDisable() => ResetFraming();

        internal void ResetFraming()
        {
            VehicleView = default;
            touchThisFrame = pendingLook = recoil = Vector2.zero;
            shake = 0f;
            frame = default;
            departure = dropTilt = 0f;
            restoreAim = cameraReady = distReady = false;
        }

        public void ToggleView()
        {
            frame = default;
            firstPerson = !firstPerson;

            if (body != null)
                body.SetVisible(!firstPerson && !transportView);

            cameraReady = false;
            departure = dropTilt = 0f; distReady = false;
        }

        void LateUpdate()
        {
            if (player == null || cam == null)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            // Apply most of the angular delta in this frame. Filter only the
            // residual. Never integrate displacement as a rate or discard slow scope drags.
            float direct=aiming ? .48f : .72f;
            Vector2 step=touchThisFrame*direct;
            pendingLook+=touchThisFrame-step;
            touchThisFrame=Vector2.zero;
            Vector2 tail=pendingLook*(1f-Mathf.Exp(-58f*dt));
            pendingLook-=tail;
            step+=tail;
            yaw+=step.x;
            pitch=Mathf.Clamp(pitch+step.y,-80f,80f);
            if ((pitch>=80f && pendingLook.y>0f) || (pitch<=-80f && pendingLook.y<0f)) pendingLook.y=0f;

            if (transportView != player.OnTransport)
            {
                frame = default;
                departure = !player.OnTransport && player.Dropping && !firstPerson && !aiming ? 1f : 0f;
                exitAge = 0f;
                if (departure > 0) dropTilt = Mathf.Clamp(18f+pitch,5f,65f)-pitch;
                transportView=player.OnTransport;
                if (body != null) body.SetVisible(!transportView && !firstPerson);
                cameraReady = distReady = false;
            }
            if (transportView)
            {
                var orbit=Quaternion.Euler(Mathf.Clamp(18f+pitch,5f,65f),yaw,0f);
                cam.transform.SetPositionAndRotation(player.transform.position+orbit*Vector3.back*69f,orbit);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov, 1f - Mathf.Exp(-10f * dt));
                return;
            }

            // ارتداد السلاح بشكل تدريجي.
            Vector2 recoilStep = recoil * (1f - Mathf.Exp(-9f * dt));
            recoil -= recoilStep;

            pitch = Mathf.Clamp(pitch - recoilStep.x, -80f, 80f);
            yaw += recoilStep.y;

            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            bool firing = combat && combat.isActiveAndEnabled && combat.TriggerActive;
            bool precise = firstPerson || aiming || restoreAim || !player.isActiveAndEnabled;
            if (precise) { frame = default; departure = 0f; }
            else
            {
                frame.Tick(dt, player.GroundedNow, player.Dropping, player.HorizontalSpeed);
                if (departure > 0f)
                {
                    exitAge += dt;
                    departure = 1f - Mathf.SmoothStep(0f, 1f, exitAge / 1.45f);
                }
            }
            float flight = frame.Flight;
            dropTilt = precise || firing ? 0f :
                Mathf.Lerp(dropTilt, player.Dropping ? 13f : 0f, 1f - Mathf.Exp(-7f * dt));
            float wide = frame.Wide;
            float focus = frame.Focus;
            // Dampen speed noise in the lens and boom together. Input and aiming stay immediate.
            filteredPace = cameraReady ? Mathf.Lerp(filteredPace, frame.Pace, 1f-Mathf.Exp(-12f*dt)) : frame.Pace;
            float pace = filteredPace;
            Quaternion rot = Quaternion.Euler(Mathf.Clamp(pitch + frame.Elevation + dropTilt * (1f - focus), -80f, 80f),
                yaw + frame.Orbit, 0f);
            Vector3 pivot = player.transform.position + Vector3.up * player.EyeHeight;
            float targetFov = aiming ? adsFov : Mathf.Min(105f, baseFov + pace * 1.2f + flight * 4f + wide * 5f);
            cam.fieldOfView = Mathf.Lerp(
                cam.fieldOfView,
                targetFov,
                1f - Mathf.Exp(-12f * dt)
            );

            aimEase = Mathf.MoveTowards(aimEase, aiming ? 1f : 0f, dt * 7f);
            float aimK = aimEase * aimEase * (3f - 2f * aimEase);

            Vector3 desiredPosition;

            if (firstPerson)
            {
                desiredPosition = pivot + GetHeadBob(rot, dt);
            }
            else
            {
                // منبطحاً أو منحنياً: لا تنزل كاميرا المنظور الثالث إلى مستوى رأس الجندي.
                float height = Mathf.Max(pivot.y, player.transform.position.y + .95f);
                // Preserve the existing vertical filter on foot. No lag on ADS or fast drops.
                if (!cameraReady || aiming || restoreAim || !player.GroundedNow || Mathf.Abs(height - pivotY) > 1.2f)
                    pivotY = height;
                else pivotY = Mathf.Lerp(pivotY, height, 1f - Mathf.Exp(-14f * dt));
                // When prone the desired pivot may lie above a low ceiling. Start at the actual eye.
                float lift = pivotY - pivot.y;
                float clearance = Mathf.Max(.1f, CameraClearance.Corner(cam.nearClipPlane, cam.aspect, cam.fieldOfView));
                if (lift > .001f && !Physics.CheckSphere(pivot, clearance, IgnoreMask, QueryTriggerInteraction.Ignore))
                {
                    if (Physics.SphereCast(pivot, clearance, Vector3.up, out var ceiling, lift, IgnoreMask,
                        QueryTriggerInteraction.Ignore)) lift = Mathf.Max(0f, ceiling.distance - .03f);
                    pivot.y += lift;
                }
                else if (lift < 0f) pivot = CameraClearance.Offset(cam, pivot, Vector3.up * lift, clearance, IgnoreMask);
                float shoulder = Mathf.Lerp(.65f, .45f, aimK) * (1f - focus) * (1f-departure);
                // At the default 70° lens a 1.8 m body occupies about 46% of the frame.
                // Keep the original shoulder and ADS distances for precision shots.
                float fit = Mathf.Max(2.82f,2.00f / Mathf.Tan(baseFov * Mathf.Deg2Rad * .5f));
                float boom = Mathf.Lerp(fit + .12f * pace, 1.35f, aimK);
                boom = Mathf.Lerp(boom, 9.4f, flight);
                boom = Mathf.Lerp(boom, Mathf.Lerp(3.15f + 2.4f * flight, 5.4f + 4f * flight, wide), focus);
                // Interpolate apparent size, avoiding a 4-5 m first-frame lurch on aircraft exit.
                if (departure > 0f) boom *= Mathf.Pow(69f / boom, departure);
                pivot.y -= (pivot.y - player.transform.position.y) * departure;
                Vector3 off = rot * new Vector3(shoulder, 0f, -boom) +
                    Vector3.up * (.2f - .54f * focus + 1.35f * flight + wide * 1.6f) * (1f-departure);
                desiredPosition = CameraClearance.Offset(cam, pivot, off, .21f, IgnoreMask);
            }
            restoreAim = false;

            // The desired third-person position was already sphere-cast above.
            // Contract immediately on contact and release gradually over the same safe segment.
            if (!cameraReady)
            {
                smoothPosition = desiredPosition;
                distReady = false;
                cameraReady = true;
            }

            // ثبات الكاميرا: لا تأخير في موضع الكاميرا حتى لا يهتز الجندي على الشاشة أثناء الحركة.
            if (firstPerson)
            {
                float ky = 1f - Mathf.Exp(-30f * dt);
                smoothPosition = new Vector3(
                    desiredPosition.x,
                    Mathf.Lerp(smoothPosition.y, desiredPosition.y, ky),
                    desiredPosition.z);
            }
            else
            {
                Vector3 off = desiredPosition - pivot;
                float len = off.magnitude;
                if (len > .001f)
                {
                    // الاقتراب من الجدار فوري، والابتعاد تدريجي.
                    if (!distReady || len < smoothDist) smoothDist = len;
                    else smoothDist = Mathf.Lerp(smoothDist, len, 1f - Mathf.Exp(-10f * dt));
                    distReady = true;
                    smoothPosition = pivot + off / len * smoothDist;
                }
                else
                {
                    // A blocked first frame must also start the damped release at zero.
                    smoothPosition = desiredPosition;
                    smoothDist = 0f;
                    distReady = true;
                }
            }

            Vector3 tremor = Vector3.ClampMagnitude(GetSmoothShake(dt), .075f) * (1f - .65f * focus);
            Vector3 finalPosition = firstPerson ? smoothPosition + tremor :
                CameraClearance.Offset(cam, smoothPosition, tremor, .09f, IgnoreMask);

            // اهتزاز تنفّس خفيف عند المنظار المكبّر (أقل عند الانحناء/الانبطاح).
            if (aiming && adsFov < 30f)
            {
                float steady = player.stance == Stance.Prone ? .25f : player.stance == Stance.Crouch ? .55f : 1f;
                float amp = Mathf.InverseLerp(30f, 8f, adsFov) * .09f * steady * aimK;
                float t = Time.time;
                rot *= Quaternion.Euler(Mathf.Sin(t * 1.3f) * amp, Mathf.Sin(t * .9f + 1.7f) * amp, 0f);
            }

            cam.transform.SetPositionAndRotation(firstPerson ? ConstrainEye(finalPosition) : finalPosition, rot);
        }

        // Shared by head bob and the physical reflex sight. Both displacements start at the eye.
        internal Vector3 ConstrainEye(Vector3 desired)
        {
            if (!player) return desired;
            Vector3 eye = player.transform.position + Vector3.up * player.EyeHeight;
            return cam ? CameraClearance.Offset(cam, eye, desired - eye, .105f, IgnoreMask) : desired;
        }

        Vector3 GetHeadBob(Quaternion rotation, float dt)
        {
            float hs = player.HorizontalSpeed;
            bool walking = player.IsMoving && player.GroundedNow && hs > .4f;

            bobBlend = Mathf.MoveTowards(
                bobBlend,
                walking ? 1f : 0f,
                dt * (walking ? 5f : 8f)
            );

            // الاهتزاز مرتبط بالمسافة المقطوعة فعلاً: خطوة كل ~0.85م مشياً و ~1.2م جرياً.
            float stepLen = player.sprinting ? 1.2f : (player.stance == Stance.Stand ? .85f : .6f);
            if (walking)
                bobPhase = Mathf.Repeat(bobPhase + hs * dt * Mathf.PI / stepLen, 2f * Mathf.PI);

            float amount = player.sprinting ? .022f : (player.stance == Stance.Stand ? .013f : .008f);
            amount *= Mathf.Lerp(1f, .08f, aimEase);

            float vertical = Mathf.Cos(2f*bobPhase) * amount * .62f * bobBlend;
            float horizontal = Mathf.Cos(bobPhase) * amount * .6f * bobBlend;

            return rotation * new Vector3(horizontal, vertical, 0f);
        }

        Vector3 GetSmoothShake(float dt)
        {
            if (shake <= .001f)
            {
                shake = 0f;
                return Vector3.zero;
            }

            shakeClock += dt * 24f;

            Vector3 wave = new Vector3(
                Mathf.Sin(shakeClock * 1.13f),
                Mathf.Sin(shakeClock * 1.71f + 1.2f),
                Mathf.Sin(shakeClock * .83f + 2.4f)
            );

            Vector3 offset = wave * shake * .05f;

            shake = Mathf.MoveTowards(
                shake,
                0f,
                dt * 2.5f
            );

            return offset;
        }
    }
}
