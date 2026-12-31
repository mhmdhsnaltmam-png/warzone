using UnityEngine;

namespace WarZone
{
    /// كاميرا منظور أول/ثالث مع انتقال ناعم وارتداد وتصويب واهتزاز تدريجي.
    // EventSystem / HUD (0) -> look (10) -> movement (20) -> animation (30).
    // LateUpdate commits the lens before the weapon presentation (100).
    [DefaultExecutionOrder(10)]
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
        float pivotY, filteredPace, unsupported;
        internal VehicleOrbit VehicleView;

        internal void LookPad(Vector2 pixels)
        {
            if (isActiveAndEnabled) { AddLook(pixels); return; }
            if (Screen.height <= 0 || Time.timeScale <= 0f ||
                !(TrainingCar.Instance || (JetFlight.Instance && JetFlight.Instance.Piloted))) return;
            float scale = 200f / Screen.height * Sens;
            VehicleView.Drag(pixels.x * scale, -pixels.y * scale);
        }
        Vector2 touchThisFrame;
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

        float eyeY, eyeBlend;
        bool nearBody;
        internal float SightWeight { get; private set; }
        float dropTilt;
        bool cameraReady;

        float bobPhase;
        float bobBlend;
        float aimEase;
        CameraBoom obstruction;
        float centreWeight, shoulderHold;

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
            dropTilt = 0f; obstruction = default;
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

        // Keep the overlay independent of animated weapon bones. Fade the
        // bezel instead of flipping it fully on when FOV passes one threshold.
        internal float BezelOpacity => Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(.38f, .72f, AdsProgress));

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
            touchThisFrame = Vector2.zero;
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
            touchThisFrame = recoil = Vector2.zero;
            shake = 0f;
            frame = default;
            departure = dropTilt = 0f;
            restoreAim = cameraReady = nearBody = false;
            obstruction = default;
            centreWeight = shoulderHold = 0f;
            aimEase = eyeBlend = SightWeight = bobBlend = 0f;
            RefreshBody();
        }

        public void ToggleView()
        {
            frame = default;
            firstPerson = !firstPerson;
            bobBlend = 0f;
            departure = dropTilt = 0f;
        }

        internal void CancelLook() => touchThisFrame = Vector2.zero;
        void OnApplicationFocus(bool focused) { if (!focused) CancelLook(); }
        void OnApplicationPause(bool paused) { if (paused) CancelLook(); }

        internal void RefreshBody()
        {
            if (!body || !isActiveAndEnabled) return;
            bool show = !transportView && !firstPerson && !nearBody && !(combat && combat.ScopeHidden);
            if (body.BodyVisible != show) body.SetVisible(show);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!player || !cam || dt <= 0f) { CancelLook(); return; }

            // Pixel deltas are displacements. No per-event loss or post-release tail.
            yaw += touchThisFrame.x;
            pitch = Mathf.Clamp(pitch + touchThisFrame.y, -80f, 80f);
            CancelLook();
            if (player.OnTransport) return;

            Vector2 recoilStep = recoil * (1f - Mathf.Exp(-9f * dt));
            recoil -= recoilStep;
            pitch = Mathf.Clamp(pitch - recoilStep.x, -80f, 80f);
            yaw += recoilStep.y;
            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!player || !cam || dt <= 0f) return;

            if (transportView != player.OnTransport)
            {
                frame = default;
                departure = !player.OnTransport && player.Dropping && !firstPerson && !aiming ? 1f : 0f;
                exitAge = 0f;
                if (departure > 0) dropTilt = Mathf.Clamp(18f+pitch,5f,65f)-pitch;
                transportView=player.OnTransport;
                centreWeight = shoulderHold = 0f;
                nearBody = cameraReady = false;
                obstruction = default;
                RefreshBody();
            }
            if (transportView)
            {
                var orbit=Quaternion.Euler(Mathf.Clamp(18f+pitch,5f,65f),yaw,0f);
                cam.transform.SetPositionAndRotation(player.transform.position+orbit*Vector3.back*69f,orbit);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov, 1f - Mathf.Exp(-10f * dt));
                return;
            }

            // A long render stall must not skip all intermediate sight or release poses.
            // This clock affects presentation only, never touch, recoil or character travel.
            float blendDt = Mathf.Min(dt, .05f);
            bool firing = combat && combat.isActiveAndEnabled && combat.TriggerActive;
            bool precise = firstPerson || aiming || restoreAim || !player.isActiveAndEnabled;
            if (precise) { frame = default; departure = 0f; }
            else
            {
                // Reduce the chase arm before touchdown, not after crossing a trunk.
                // Reuse the terrain sample even when a collider has not streamed in.
                float altitude = player.DropClearance;
                if (player.Dropping && Physics.Raycast(player.transform.position, Vector3.down,
                        out var ground, 16f, IgnoreMask, QueryTriggerInteraction.Ignore) && ground.normal.y > .5f)
                    altitude = Mathf.Min(altitude, ground.distance);
                frame.Tick(blendDt, player.GroundedNow, player.Dropping, player.HorizontalSpeed, altitude);
                if (departure > 0f)
                {
                    exitAge += dt;
                    departure = 1f - Mathf.SmoothStep(0f, 1f, exitAge / 1.45f);
                }
            }
            float flight = frame.Flight;
            dropTilt = precise || firing ? 0f :
                Mathf.Lerp(dropTilt, player.Dropping ? 13f * flight : 0f, 1f - Mathf.Exp(-7f * blendDt));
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
                1f - Mathf.Exp(-12f * blendDt)
            );

            aimEase = Mathf.MoveTowards(aimEase, aiming ? 1f : 0f, blendDt * 7f);
            float aimK = aimEase * aimEase * (3f - 2f * aimEase);

            bool mounted = (aiming || eyeBlend > 0f) && !firstPerson &&
                combat && combat.isActiveAndEnabled && combat.HasMountedHolo;
            bool moveToEye = firstPerson || (mounted && aiming);
            float target = moveToEye ? 1f : 0f;
            eyeBlend = cameraReady ? Mathf.MoveTowards(eyeBlend, target, blendDt * 6f) : target;
            float eyeK = Mathf.SmoothStep(0f, 1f, eyeBlend);
            SightWeight = mounted && (aiming || SightWeight > 0f) ? eyeK : 0f;
            // If the physical eye overlaps a lintel, start from the controller's
            // interior and find a safe eye below it. Never cast out through a wall.
            float lensRadius = CameraClearance.Corner(cam.nearClipPlane, cam.aspect, cam.fieldOfView);
            if (Physics.CheckSphere(pivot, lensRadius, IgnoreMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 lower = pivot - Vector3.up * Mathf.Min(.4f, player.EyeHeight * .45f);
                if (!Physics.CheckSphere(lower, lensRadius, IgnoreMask, QueryTriggerInteraction.Ignore))
                    pivot = CameraClearance.Offset(cam, lower, pivot - lower, Mathf.Max(lensRadius, .21f), IgnoreMask);
            }
            // A momentary loss of ground contact on stairs should not bypass
            // the vertical filter for one frame. Track jumps and chutes immediately.
            unsupported = player.GroundedNow ? 0f : unsupported + dt;
            bool followHeight = player.Rising || player.Dropping || unsupported > .055f;
            Vector3 eye = pivot;
            Vector3 finalPosition = eye;
            if (eyeK < 1f)
            {
                // منبطحاً أو منحنياً: لا تنزل كاميرا المنظور الثالث إلى مستوى رأس الجندي.
                float height = Mathf.Max(pivot.y, player.transform.position.y + .95f);
                // Preserve the existing vertical filter on foot. No lag on ADS or fast drops.
                if (!cameraReady || restoreAim || followHeight || Mathf.Abs(height - pivotY) > 1.2f)
                    pivotY = height;
                else pivotY = Mathf.Lerp(pivotY, height, 1f - Mathf.Exp(-14f * dt));
                // When prone the desired pivot may lie above a low ceiling. Start at the actual eye.
                float lift = pivotY - pivot.y;
                if (Mathf.Abs(lift) > .001f)
                    pivot = CameraClearance.Offset(cam, pivot, Vector3.up * lift, Mathf.Max(.1f, lensRadius), IgnoreMask);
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
                    Vector3.up * ((eye.y + .001f < player.transform.position.y + player.EyeHeight ? 0f : .2f) - .54f * focus + 1.35f * flight + wide * 1.6f) * (1f-departure);
                float requested = off.magnitude;
                Vector3 direction = off / Mathf.Max(requested, .0001f);
                float clear = CameraClearance.Reach(cam, pivot, direction, requested, .21f, IgnoreMask);
                // A door jamb, tree or parked aircraft can catch the right shoulder
                // while the centre lane is still free. Recast before moving laterally.
                // Do not alter the aim direction or interpolate through the jamb.
                bool recenter = false;
                if (clear < 1.55f && shoulder > .01f && departure <= 0f && flight < .01f)
                {
                    Vector3 centred = off - rot * new Vector3(shoulder, 0f, 0f);
                    float length = centred.magnitude;
                    float available = CameraClearance.Reach(cam, pivot, centred / length, length, .21f, IgnoreMask);
                    if (available > clear + (centreWeight > 0f ? .08f : .24f))
                    {
                        recenter = true;
                        // A thin edge can alternate between hit and miss each frame.
                        // Wait for sustained clearance before returning the shoulder.
                        shoulderHold = .10f;
                        centreWeight = 1f;
                        direction = centred / length;
                        requested = length;
                        clear = available;
                    }
                }
                if (!recenter && centreWeight > 0f)
                {
                    float release = Mathf.Max(0f, blendDt - shoulderHold);
                    shoulderHold = Mathf.Max(0f, shoulderHold - blendDt);
                    centreWeight = Mathf.MoveTowards(centreWeight, 0f, 4f * release);
                    off -= rot * new Vector3(shoulder * centreWeight, 0f, 0f);
                    requested = off.magnitude;
                    direction = off / requested;
                    clear = CameraClearance.Reach(cam, pivot, direction, requested, .21f, IgnoreMask);
                }
                // On steps the damped pivot and eye may lie on opposite sides
                // of a sill. Validate the direct eye segment before releasing.
                if ((pivot - eye).sqrMagnitude > .0001f && departure <= 0f)
                {
                    Vector3 end = pivot + direction * clear;
                    Vector3 line = end - eye;
                    float visible = CameraClearance.Reach(cam, eye, line.normalized, line.magnitude, lensRadius, IgnoreMask);
                    if (visible + .001f < line.magnitude)
                    {
                        pivot = eye;
                        direction = line.normalized;
                        clear = Mathf.Min(clear, visible);
                    }
                }
                float smoothDist = obstruction.Resolve(requested, clear, blendDt);
                finalPosition = pivot + direction * smoothDist;
            }
            else
            {
                pivotY = eye.y;
                obstruction = default;
                centreWeight = shoulderHold = 0f;
            }

            if (eyeK > 0f)
            {
                // Never derive the eye from a hand bone, a weapon or its animated sight.
                if (!cameraReady || followHeight || Mathf.Abs(eyeY - eye.y) > .5f)
                    eyeY = eye.y;
                else eyeY = Mathf.Lerp(eyeY, eye.y, 1f - Mathf.Exp(-30f * dt));
                Vector3 close = new Vector3(eye.x, eyeY, eye.z);
                if (firstPerson) close += GetHeadBob(rot, dt);
                finalPosition = ConstrainEye(eye, Vector3.Lerp(finalPosition, close, eyeK));
            }
            else eyeY = eye.y;
            restoreAim = false;
            cameraReady = true;

            Vector3 tremor = Vector3.ClampMagnitude(GetSmoothShake(dt), .075f) * (1f - .65f * focus);
            finalPosition = CameraClearance.Offset(cam, finalPosition, tremor, .09f, IgnoreMask);
            // Hide only the local body (including backpack/sling) while the lens
            // crosses the head or a wall pushes it into the character.
            float boundary = eyeK > 0f || firstPerson
                ? (nearBody ? 1.14f : .96f)
                : (nearBody ? .76f : .60f);
            nearBody = (finalPosition - eye).sqrMagnitude < boundary * boundary;
            RefreshBody();

            // اهتزاز تنفّس خفيف عند المنظار المكبّر (أقل عند الانحناء/الانبطاح).
            if (aiming && adsFov < 30f)
            {
                float steady = player.stance == Stance.Prone ? .25f : player.stance == Stance.Crouch ? .55f : 1f;
                float amp = Mathf.InverseLerp(30f, 8f, adsFov) * .09f * steady * aimK;
                float t = Time.time;
                rot *= Quaternion.Euler(Mathf.Sin(t * 1.3f) * amp, Mathf.Sin(t * .9f + 1.7f) * amp, 0f);
            }

            cam.transform.SetPositionAndRotation(finalPosition, rot);
        }

        // Shared by head bob and the physical reflex sight. Both displacements start at the eye.
        Vector3 ConstrainEye(Vector3 eye, Vector3 desired)
        {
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
