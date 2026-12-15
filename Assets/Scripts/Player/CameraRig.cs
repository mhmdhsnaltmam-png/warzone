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
        Vector3 positionVelocity;
        bool cameraReady;

        float bobPhase;
        float bobBlend;

        const int IgnoreMask = ~(1 << 2);

        public static float Sens
        {
            get => PlayerPrefs.GetFloat("sens", 1f);
            set => PlayerPrefs.SetFloat("sens", value);
        }

        public void Init(PlayerController p, SoldierModel b, Camera c)
        {
            I = this;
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
            positionVelocity = Vector3.zero;
        }

        /// إدخال السحب بالبكسل، مستقل عن دقة الشاشة.
        public void AddLook(Vector2 px)
        {
            // الحساسية تتناسب مع التكبير: منظار 8x أبطأ بكثير من نقطة حمراء.
            float zoomK = aiming ? Mathf.Clamp(adsFov / Mathf.Max(1f, baseFov), .1f, .8f) : 1f;
            float k = 200f / Screen.height * Sens * zoomK;

            yaw += px.x * k;
            pitch = Mathf.Clamp(pitch - px.y * k, -80f, 80f);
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
            positionVelocity = Vector3.zero;
        }

        void LateUpdate()
        {
            if (player == null || cam == null)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            // ارتداد السلاح بشكل تدريجي.
            Vector2 recoilStep = recoil * (1f - Mathf.Exp(-18f * dt));
            recoil -= recoilStep;

            pitch = Mathf.Clamp(pitch - recoilStep.x, -80f, 80f);
            yaw += recoilStep.y;

            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

            Vector3 pivot = player.transform.position
                            + Vector3.up * player.EyeHeight;

            // انتقال ناعم لدرجة التكبير عند التصويب.
            float targetFov = aiming ? adsFov : baseFov;

            cam.fieldOfView = Mathf.Lerp(
                cam.fieldOfView,
                targetFov,
                1f - Mathf.Exp(-12f * dt)
            );

            Vector3 desiredPosition;

            if (firstPerson)
            {
                desiredPosition = pivot + GetHeadBob(rot, dt);
            }
            else
            {
                Vector3 desired =
                    pivot
                    + rot * Vector3.right * (aiming ? .45f : .65f)
                    - rot * Vector3.forward * (aiming ? 1.6f : 3f)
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
                positionVelocity = Vector3.zero;
                cameraReady = true;
            }

            // عند وجود عائق نُبعد الكاميرا فورًا لتجنب دخول الجدار.
            if (!firstPerson)
            {
                Vector3 currentOffset = smoothPosition - pivot;
                float allowedDistanceSq = (desiredPosition - pivot).sqrMagnitude;

                if (currentOffset.sqrMagnitude > allowedDistanceSq)
                    smoothPosition = desiredPosition;
            }

            float smoothTime = firstPerson ? .035f : .085f;

            smoothPosition = Vector3.SmoothDamp(
                smoothPosition,
                desiredPosition,
                ref positionVelocity,
                smoothTime,
                100f,
                dt
            );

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
            float input = player.IsMoving ? 1f : 0f;

            float targetBlend =
                input > 0f && player.GroundedNow ? 1f : 0f;

            bobBlend = Mathf.MoveTowards(
                bobBlend,
                targetBlend,
                dt * (targetBlend > bobBlend ? 5f : 8f)
            );

            float speed = player.sprinting ? 11f : 8f;
            bobPhase += dt * speed;

            float amount = player.sprinting ? .022f : .012f;

            if (aiming)
                amount *= .25f;

            float vertical = Mathf.Sin(bobPhase * 2f) * amount * bobBlend;
            float horizontal = Mathf.Cos(bobPhase) * amount * .3f * bobBlend;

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
