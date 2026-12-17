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
        public bool aiming;

        float adsFov = 45f;
        float shake;
        float shakeClock;

        Vector2 recoil;

        Vector3 smoothPosition;
        Vector2 pendingLook;
        Vector2 remainingLook;
        float lean;
        float adsSensitivity = 1f, scopeSensitivity = 1f, smoothing = 0f;
        static float sensitivity = 1f;
        bool cameraReady;

        float bobPhase;
        float bobBlend;
        float aimEase;
        float smoothDist;
        bool distReady;

        const int IgnoreMask = ~(1 << 2);

        public static float Sens
        {
            get => sensitivity;
            set { sensitivity = Mathf.Clamp(value, .3f, 2.5f); PlayerPrefs.SetFloat("sens", sensitivity); }
        }

        public float AdsSensitivity
        {
            get => adsSensitivity;
            set { adsSensitivity = Mathf.Clamp(value, .2f, 2f); PlayerPrefs.SetFloat("ads_sens", adsSensitivity); }
        }

        public float ScopeSensitivity
        {
            get => scopeSensitivity;
            set { scopeSensitivity = Mathf.Clamp(value, .2f, 2f); PlayerPrefs.SetFloat("scope_sens", scopeSensitivity); }
        }

        public float LookSmoothing
        {
            get => smoothing;
            set { smoothing = Mathf.Clamp(value, 0f, .1f); PlayerPrefs.SetFloat("look_smoothing", smoothing); }
        }

        public void Init(PlayerController p, SoldierModel b, Camera c)
        {
            I = this;
            sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("sens", 1f), .3f, 2.5f);
            adsSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("ads_sens", 1f), .2f, 2f);
            scopeSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("scope_sens", 1f), .2f, 2f);
            smoothing = Mathf.Clamp(PlayerPrefs.GetFloat("look_smoothing", 0f), 0f, .1f);
            player = p;
            body = b;
            cam = c;

            baseFov = PlayerPrefs.GetFloat("fov", 70f);

            cam.fieldOfView = baseFov;
            cam.nearClipPlane = .03f;
            cam.farClipPlane = 800f;

            if (body != null)
                body.SetVisible(!firstPerson);

            cameraReady = false;
            distReady = false;
        }

        /// إدخال السحب بالبكسل، مستقل عن دقة الشاشة.
        public void AddLook(Vector2 px)
        {
            if (isActiveAndEnabled && Time.timeScale > 0f) pendingLook += px;
        }

        void ClearLook()
        {
            pendingLook = remainingLook = Vector2.zero;
            lean = 0f;
        }

        void OnDisable() => ClearLook();
        void OnApplicationFocus(bool focused) { if (!focused) ClearLook(); }
        void OnApplicationPause(bool paused) { if (paused) ClearLook(); }

        void ApplyLook(float dt)
        {
            if (pendingLook.sqrMagnitude > 0f)
            {
                const float halfAngle = Mathf.Deg2Rad * .5f;
                float ratio = Mathf.Tan(cam.fieldOfView * halfAngle) /
                    Mathf.Tan(Mathf.Clamp(baseFov, 1f, 170f) * halfAngle);
                float multiplier = aiming ? (adsFov < 25f ? scopeSensitivity : adsSensitivity) : 1f;
                remainingLook += pendingLook * (200f * Sens * ratio * multiplier / Mathf.Max(1, Screen.height));
                pendingLook = Vector2.zero;
            }
            float blend = smoothing <= 0f ? 1f : 1f - Mathf.Exp(-dt / smoothing);
            Vector2 step = remainingLook * blend;
            remainingLook -= step;
            if (remainingLook.sqrMagnitude < 1e-10f) remainingLook = Vector2.zero;
            yaw += step.x;
            pitch = Mathf.Clamp(pitch - step.y, -80f, 80f);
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

        public void SetAim(bool a, float zoomFov)
        {
            aiming = a;
            adsFov = zoomFov;
        }

        public void ToggleView()
        {
            firstPerson = !firstPerson;

            if (body != null)
                body.SetVisible(!firstPerson);

            cameraReady = false;
            distReady = false;
        }

        void LateUpdate()
        {
            if (player == null || cam == null)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f) { ClearLook(); return; }
            ApplyLook(dt);

            // ارتداد السلاح بشكل تدريجي.
            Vector2 recoilStep = recoil * (1f - Mathf.Exp(-18f * dt));
            recoil -= recoilStep;

            pitch = Mathf.Clamp(pitch - recoilStep.x, -80f, 80f);
            yaw += recoilStep.y;

            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            Vector3 pivot = player.transform.position
                            + Vector3.up * player.EyeHeight;

            lean = Mathf.Lerp(lean, player.Peek, 1f - Mathf.Exp(-16f * dt));
            if (Mathf.Abs(lean) > .001f)
            {
                Vector3 side = player.transform.right * Mathf.Sign(lean);
                float shift = Mathf.Abs(lean) * .32f;
                if (Physics.SphereCast(pivot, .1f, side, out RaycastHit wall, shift,
                    IgnoreMask, QueryTriggerInteraction.Ignore))
                    shift = Mathf.Max(0f, wall.distance - .02f);
                pivot += side * shift;
                rot *= Quaternion.Euler(0f, 0f, -lean * 7f);
            }

            // Match the scope visibility threshold before moving into the character.
            bool scopeEye = aiming && adsFov < 25f &&
                Mathf.InverseLerp(baseFov, adsFov, cam.fieldOfView) > .55f;
            bool eyeView = firstPerson || scopeEye;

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

            if (eyeView)
            {
                desiredPosition = scopeEye ? pivot : pivot + GetHeadBob(rot, dt);
            }
            else
            {
                Vector3 desired =
                    pivot
                    + rot * Vector3.right * Mathf.Lerp(.65f, .45f, aimK)
                    - rot * Vector3.forward * Mathf.Lerp(3f, 1.6f, aimK)
                    + Vector3.up * .2f;

                Vector3 direction = desired - pivot;
                float distance = direction.magnitude;

                if (distance > .001f)
                {
                    direction /= distance;

                    if (Physics.SphereCast(
                        pivot,
                        .2f,
                        direction,
                        out RaycastHit hit,
                        distance,
                        IgnoreMask,
                        QueryTriggerInteraction.Ignore))
                    {
                        distance = Mathf.Clamp(
                            hit.distance - .04f,
                            .3f,
                            distance
                        );
                    }

                    desiredPosition = pivot + direction * distance;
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
                distReady = false;
                cameraReady = true;
            }

            // ثبات الكاميرا: لا تأخير في موضع الكاميرا حتى لا يهتز الجندي على الشاشة أثناء الحركة.
            if (eyeView)
            {
                smoothPosition = desiredPosition;
                distReady = false;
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

            Vector3 finalPosition = smoothPosition + GetSmoothShake(dt);

            // اهتزاز تنفّس خفيف عند المنظار المكبّر (أقل عند الانحناء/الانبطاح).
            if (aiming && adsFov < 30f)
            {
                float steady = player.stance == Stance.Prone ? .25f : player.stance == Stance.Crouch ? .55f : 1f;
                float amp = Mathf.InverseLerp(30f, 8f, adsFov) * .16f * steady;
                float t = Time.time;
                rot *= Quaternion.Euler(Mathf.Sin(t * 1.3f) * amp, Mathf.Sin(t * .9f + 1.7f) * amp, 0f);
            }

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
            bobPhase += hs * dt * Mathf.PI / stepLen;

            float amount = player.sprinting ? .022f : (player.stance == Stance.Stand ? .013f : .008f);
            if (aiming) amount *= .25f;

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
