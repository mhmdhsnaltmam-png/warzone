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
        float dropView;
        bool transportView;
        public bool aiming;

        float adsFov = 45f;
        float requestedAdsFov = 45f;
        float shake;
        float shakeClock;

        Vector2 recoil;
        Vector2 pendingLook;
        float followHeight;
        bool heightReady;

        void OnDisable()
        {
            pendingLook = recoil = Vector2.zero;
            shake = 0f;
            cameraReady = heightReady = false;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) pendingLook = Vector2.zero;
        }

        Vector3 smoothPosition;
        Vector3 positionVelocity;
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
            cam.farClipPlane = 1500f;
            cam.useOcclusionCulling = true; // Only baked occluders participate.

            if (body != null)
                body.SetVisible(!firstPerson);

            cameraReady = false;
            positionVelocity = Vector3.zero; distReady = false;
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

            // Accumulate angular displacement, not a per-event speed.
            pendingLook += new Vector2(px.x * k, -px.y * k);
        }

        public void AddRecoil(float up, float side)
        {
            recoil += new Vector2(up, side);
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
            aiming = a;
            requestedAdsFov = zoomFov;
            float magnification = optic == Optic.Scope8 ? 8f : optic == Optic.Acog ? 4f : 1f;
            adsFov = magnification > 1f
                ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * .5f) / magnification)
                : Mathf.Min(zoomFov, baseFov - 1f);
            activeOptic = optic;
        }

        public void ToggleView()
        {
            firstPerson = !firstPerson;

            if (body != null)
                body.SetVisible(!firstPerson);

            cameraReady = false;
            positionVelocity = Vector3.zero; distReady = false;
        }

        void LateUpdate()
        {
            if (player == null || cam == null)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                pendingLook = Vector2.zero;
                return;
            }
            // Preserve the integral of touch and gyro input across uneven frame rates.
            Vector2 turn = pendingLook * (1f - Mathf.Exp(-48f * dt));
            pendingLook -= turn;
            if (pendingLook.sqrMagnitude < 1e-6f)
            {
                turn += pendingLook;
                pendingLook = Vector2.zero;
            }
            yaw += turn.x;
            pitch = Mathf.Clamp(pitch + turn.y, -80f, 80f);
            if (Mathf.Abs(pitch) >= 80f) pendingLook.y = 0f;

            if (transportView != player.OnTransport)
            {
                transportView=player.OnTransport;
                if (body != null) body.SetVisible(!transportView && !firstPerson);
                cameraReady=false;
            }
            if (transportView)
            {
                var orbit=Quaternion.Euler(Mathf.Clamp(18f+pitch,5f,65f),yaw,0f);
                cam.transform.SetPositionAndRotation(player.transform.position+orbit*Vector3.back*69f,orbit);
                cam.fieldOfView=baseFov;
                return;
            }

            // ارتداد السلاح بشكل تدريجي.
            Vector2 recoilStep = recoil * (1f - Mathf.Exp(-11f * dt));
            recoil -= recoilStep;

            pitch = Mathf.Clamp(pitch - recoilStep.x, -80f, 80f);
            yaw += recoilStep.y;

            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            dropView = Mathf.MoveTowards(dropView, player.Dropping && !firstPerson && !aiming ? 1f : 0f, dt*3.5f);
            Quaternion rot = Quaternion.Euler(Mathf.Clamp(pitch + 18f*dropView,-80f,80f), yaw, 0f);

            Vector3 pivot = player.transform.position
                            + Vector3.up * player.EyeHeight;

            // انتقال ناعم لدرجة التكبير عند التصويب.
            float targetFov = aiming ? adsFov : baseFov;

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
                heightReady = false;
                desiredPosition = pivot + GetHeadBob(rot, dt);
            }
            else
            {
                // منبطحاً أو منحنياً: لا تنزل كاميرا المنظور الثالث إلى مستوى رأس الجندي.
                pivot.y = Mathf.Max(pivot.y, player.transform.position.y + .95f);

                // Keep planar movement immediate. Bound the vertical lag at steps and ledges.
                if (!heightReady || !cameraReady || player.Dropping || Mathf.Abs(pivot.y - followHeight) > .6f)
                    followHeight = pivot.y;
                else
                {
                    float rate = player.GroundedNow ? 15f : 34f;
                    followHeight = Mathf.Lerp(followHeight, pivot.y, 1f - Mathf.Exp(-rate * dt));
                    followHeight = Mathf.Clamp(followHeight, pivot.y - .09f, pivot.y + .09f);
                }
                heightReady = true;
                pivot.y = followHeight;

                Vector3 desired =
                    pivot
                    + rot * Vector3.right * Mathf.Lerp(.65f, .45f, aimK)
                    - rot * Vector3.forward * Mathf.Lerp(Mathf.Lerp(1.75f,1.35f,aimK),8f,dropView)
                    + Vector3.up * (1.35f*dropView)
                    + Vector3.up * .2f;

                Vector3 direction = desired - pivot;
                float distance = direction.magnitude;

                if (distance > .001f)
                {
                    direction /= distance;

                    bool onGround = false;
                    float groundY = 0f;
                    if (Physics.SphereCast(
                        pivot,
                        .2f,
                        direction,
                        out RaycastHit hit,
                        distance,
                        IgnoreMask,
                        QueryTriggerInteraction.Ignore))
                    {
                        // الأرض ليست جداراً: لا نسحب الكاميرا إلى رأس الجندي، بل نبقيها فوق الأرض.
                        onGround = hit.normal.y > .6f;
                        if (onGround) groundY = hit.point.y + .25f;
                        else distance = Mathf.Clamp(
                            hit.distance - .04f,
                            .3f,
                            distance
                        );
                    }

                    desiredPosition = pivot + direction * distance;
                    if (onGround) desiredPosition.y = Mathf.Max(desiredPosition.y, groundY);
                }
                else
                {
                    desiredPosition = pivot;
                }
            }

            // The desired third-person position was already sphere-cast above.
            // Avoid repeating the same physics query every rendered frame.

            // تهيئة موقع الكاميرا أول مرة أو عند تغيير المنظور.
            if (!cameraReady)
            {
                smoothPosition = desiredPosition;
                positionVelocity = Vector3.zero; distReady = false;
                cameraReady = true;
            }

            // ثبات الكاميرا: لا تأخير في موضع الكاميرا حتى لا يهتز الجندي على الشاشة أثناء الحركة.
            if (firstPerson)
            {
                float ky = Mathf.Abs(smoothPosition.y - desiredPosition.y) > .6f ? 1f : 1f - Mathf.Exp(-24f * dt);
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
                else smoothPosition = desiredPosition;
            }

            // Avoid a second rotation on top of the aim and recoil used for raycasts.
            Vector3 finalPosition = smoothPosition + GetSmoothShake(dt) * (1f - .85f * aimK);

            cam.transform.SetPositionAndRotation(finalPosition, rot);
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
            amount *= .22f * (1f - aimEase);

            float vertical = -Mathf.Abs(Mathf.Sin(bobPhase)) * amount * 1.6f * bobBlend + amount * .8f * bobBlend;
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
