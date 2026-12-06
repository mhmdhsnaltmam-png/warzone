using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// مسيّرة رباعية المراوح قابلة للقيادة اليدوية.
    public class MiniDroneProjectile : MonoBehaviour
    {
        PlayerController player;
        CameraRig cameraRig;
        TouchJoystick joystick;
        Health sourceHealth;
        MiniDroneSystem owner;

        Transform[] rotors = new Transform[4];
        AudioSource motorAudio;

        float yaw;
        float pitch;
        float roll;
        float speed = 12f;

        bool fpv;
        bool finished;
        bool detonated;

        GUIStyle buttonStyle;

        public static MiniDroneProjectile Create(
            Vector3 position,
            float initialYaw,
            PlayerController player,
            CameraRig cameraRig,
            TouchJoystick joystick,
            Health sourceHealth,
            MiniDroneSystem owner)
        {
            GameObject root = new GameObject("MiniDrone_Manual_Quadcopter");
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, initialYaw, 0f);

            MiniDroneProjectile drone =
                root.AddComponent<MiniDroneProjectile>();

            drone.player = player;
            drone.cameraRig = cameraRig;
            drone.joystick = joystick;
            drone.sourceHealth = sourceHealth;
            drone.owner = owner;
            drone.yaw = initialYaw;

            drone.BuildVisual();
            drone.StartMotor();

            return drone;
        }

        void BuildVisual()
        {
            Transform root = transform;

            // جسم المسيّرة
            Gfx.Prim(
                PrimitiveType.Cube, root,
                Vector3.zero,
                new Vector3(.38f, .13f, .48f),
                new Color(.12f, .17f, .14f),
                false, .5f, .65f
            );

            // مقدمة حمراء
            Gfx.Prim(
                PrimitiveType.Sphere, root,
                new Vector3(0f, 0f, .27f),
                new Vector3(.12f, .10f, .12f),
                new Color(1f, .18f, .05f),
                false
            );

            float[] sides = { -1f, 1f };
            int index = 0;

            foreach (float x in sides)
            {
                foreach (float z in sides)
                {
                    Vector3 motorPos =
                        new Vector3(x * .43f, 0f, z * .38f);

                    var arm = Gfx.Prim(
                        PrimitiveType.Cube, root,
                        motorPos * .5f,
                        new Vector3(.075f, .065f, .075f),
                        new Color(.18f, .21f, .19f),
                        false
                    );

                    arm.transform.localRotation =
                        Quaternion.LookRotation(new Vector3(x, 0f, z));

                    Gfx.Prim(
                        PrimitiveType.Cylinder, root,
                        motorPos,
                        new Vector3(.13f, .055f, .13f),
                        new Color(.3f, .33f, .3f),
                        false, .5f, .7f
                    );

                    GameObject rotor =
                        new GameObject("Spinning_Propeller");

                    rotor.transform.SetParent(root, false);
                    rotor.transform.localPosition =
                        motorPos + Vector3.up * .065f;

                    Gfx.Prim(
                        PrimitiveType.Cube, rotor.transform,
                        Vector3.zero,
                        new Vector3(.68f, .018f, .055f),
                        new Color(.07f, .08f, .07f),
                        false
                    );

                    rotors[index++] = rotor.transform;
                }
            }

            // الضوء الخلفي
            Gfx.Prim(
                PrimitiveType.Sphere, root,
                new Vector3(0f, -.02f, -.27f),
                Vector3.one * .09f,
                new Color(.1f, .4f, 1f),
                false
            );
        }

        void StartMotor()
        {
            motorAudio = gameObject.AddComponent<AudioSource>();
            motorAudio.clip = Sfx.Get("drone_motor");
            motorAudio.loop = true;
            motorAudio.volume = .55f;
            motorAudio.pitch = 1f;
            motorAudio.spatialBlend = .9f;
            motorAudio.minDistance = 3f;
            motorAudio.maxDistance = 150f;

            if (motorAudio.clip != null)
                motorAudio.Play();
        }

        void Update()
        {
            if (finished)
                return;

            float dt = Time.deltaTime;
            Vector2 j = joystick != null
                ? joystick.Value
                : Vector2.zero;

            // نفس أسلوب قيادة الطائرة الكبيرة.
            yaw += j.x * 30f * dt;

            float targetPitch =
                Mathf.Clamp(j.y * 28f, -28f, 28f);

            pitch = Mathf.MoveTowards(
                pitch, targetPitch, 35f * dt
            );

            roll = Mathf.MoveTowards(
                roll, -j.x * 25f, 50f * dt
            );

            transform.rotation =
                Quaternion.Euler(-pitch, yaw, roll);

            Vector3 forward =
                Quaternion.Euler(-pitch, yaw, 0f) *
                Vector3.forward;

            float step = speed * dt;

            // تجنب الاصطدامات دون تفجير تلقائي.
            if (Physics.Raycast(
                transform.position,
                forward,
                out var hit,
                step + .8f,
                ~(1 << 2),
                QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform) &&
                    hit.collider.GetComponentInParent<PlayerController>() == null)
                {
                    transform.position += hit.normal * .35f;
                    yaw += 12f;
                    Fx.Impact(hit.point, hit.normal, false);
                    Sfx.Play("hit", hit.point, .5f, .8f, .8f);
                    forward = Quaternion.Euler(-pitch, yaw, 0f) *
                              Vector3.forward;
                }
            }

            Vector3 next = transform.position + forward * step;

            next.x = Mathf.Clamp(next.x, -215f, 215f);
            next.z = Mathf.Clamp(next.z, -215f, 215f);
            next.y = Mathf.Clamp(next.y, 3f, 120f);

            transform.position = next;

            // إبقاء موقع اللاعب متزامناً مع المسيّرة مثل الطائرة الكبيرة.
            if (player != null)
                player.transform.position = next;

            // دوران المراوح.
            foreach (Transform rotor in rotors)
            {
                if (rotor != null)
                    rotor.Rotate(
                        Vector3.up,
                        1800f * Time.deltaTime,
                        Space.Self
                    );
            }

            // تغيير نغمة المحرك بحسب حركة العصا.
            if (motorAudio != null)
            {
                float load = Mathf.Clamp01(
                    Mathf.Abs(j.x) * .35f +
                    Mathf.Abs(j.y) * .65f
                );

                motorAudio.pitch = Mathf.Lerp(.85f, 1.35f, load);
                motorAudio.volume = Mathf.Lerp(.45f, .68f, load);
            }
        }

        void LateUpdate()
        {
            if (finished || cameraRig == null || cameraRig.cam == null)
                return;

            Transform cam = cameraRig.cam.transform;
            Vector3 forward = transform.forward;

            if (fpv)
            {
                cam.position =
                    transform.position +
                    forward * .55f +
                    Vector3.up * .22f;

                cam.rotation = Quaternion.LookRotation(forward);
            }
            else
            {
                Vector3 desired =
                    transform.position -
                    forward * 8f +
                    Vector3.up * 3f;

                cam.position = Vector3.Lerp(
                    cam.position,
                    desired,
                    1f - Mathf.Exp(-5f * Time.deltaTime)
                );

                Vector3 lookPoint =
                    transform.position +
                    forward * 4f;

                cam.rotation = Quaternion.Slerp(
                    cam.rotation,
                    Quaternion.LookRotation(
                        lookPoint - cam.position
                    ),
                    1f - Mathf.Exp(-6f * Time.deltaTime)
                );
            }
        }

        void OnGUI()
        {
            if (finished)
                return;

            if (buttonStyle == null)
            {
                buttonStyle = new GUIStyle(GUI.skin.button);
                buttonStyle.fontSize = Mathf.Clamp(
                    Screen.height / 45, 16, 28
                );
                buttonStyle.fontStyle = FontStyle.Bold;
            }

            float w = Screen.width;
            float h = Screen.height;
            float bw = Mathf.Clamp(w * .19f, 120f, 190f);
            float bh = Mathf.Clamp(h * .075f, 48f, 75f);
            float x = w - bw - 20f;

            if (GUI.Button(
                new Rect(x, h - bh * 3f - 35f, bw, bh),
                "خروج",
                buttonStyle))
            {
                ExitFlight();
                return;
            }

            if (GUI.Button(
                new Rect(x, h - bh * 2f - 25f, bw, bh),
                fpv ? "كاميرا خلفية" : "كاميرا FPV",
                buttonStyle))
            {
                fpv = !fpv;
            }

            if (GUI.Button(
                new Rect(x, h - bh - 15f, bw, bh),
                "تفجير",
                buttonStyle))
            {
                Detonate();
            }
        }

        void Detonate()
        {
            if (finished || detonated)
                return;

            detonated = true;

            Vector3 point = transform.position;

            if (motorAudio != null)
                motorAudio.Stop();

            const float radius = 5.5f;
            const float damage = 115f;

            Fx.Explosion(point, radius);
            Sfx.Play("explosion", point, .85f, 1.25f, .9f);

            var damaged = new HashSet<Health>();

            foreach (Collider col in Physics.OverlapSphere(point, radius))
            {
                Health hp = col.GetComponentInParent<Health>();

                if (hp == null ||
                    hp == sourceHealth ||
                    !damaged.Add(hp))
                    continue;

                float distance =
                    Vector3.Distance(point, col.ClosestPoint(point));

                float amount =
                    damage * (1f - Mathf.Clamp01(distance / radius));

                if (amount > 0f)
                    hp.Damage(amount, player != null ? player.gameObject : null);
            }

            ExitFlight();
        }

        void ExitFlight()
        {
            if (finished)
                return;

            finished = true;

            if (motorAudio != null)
                motorAudio.Stop();

            if (owner != null)
                owner.OnDroneExit(this, yaw);

            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (motorAudio != null)
                motorAudio.Stop();
        }
    }
}
