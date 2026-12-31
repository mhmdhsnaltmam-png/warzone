using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// مسيّرة رباعية المراوح قابلة للقيادة اليدوية.
    public partial class MiniDroneProjectile : MonoBehaviour
    {
        PlayerController player;
        CameraRig cameraRig;
        TouchJoystick joystick;
        Health sourceHealth;
        MiniDroneSystem owner;

        Transform[] rotors = new Transform[4];
        AudioSource motorAudio;

        float yaw;
        float yawRate;
        float pitch;
        float roll;
        float speed = 15f;
        float currentSpeed;
        float verticalSpeed;
        float liftInput;
        float liftInputUntil;

        bool fpv = true;
        bool finished;
        bool detonated;

        bool targetInSight;
        float targetDistance;

        // Target lock and guided dive are isolated from normal manual flight.
        EnemyAI lockedTarget;
        bool diveActive;
        const float guidedDiveSpeed = 22f;
        float nextTargetCheck;
        float nextMotorAudioUpdate;
        float nextCollisionFeedback;

        GUIStyle buttonStyle;
        GUIStyle targetStyle;

        // مخزن ثابت لتفادي إنشاء مصفوفة Colliders عند كل تفجير.
        static readonly Collider[] blastBuffer = new Collider[128];
        readonly HashSet<Health> damagedHealth = new HashSet<Health>();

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
            drone.currentSpeed = 0f;

            drone.BuildVisual();
            drone.StartMotor(); drone.BuildHud();

            return drone;
        }

        void BuildVisual()
        {
            Transform root = transform;

            // مجسم المسيّرة الجديد (GLB): الشكل فقط، الحركة كما هي.
            GameObject glbDrone = GlbLoader.Available("Prop_MiniDrone") ? GlbLoader.Clone("Prop_MiniDrone", root) : null;
            if (glbDrone != null)
            {
                glbDrone.transform.localScale = Vector3.one * 1.5f;
                foreach (var rr in glbDrone.GetComponentsInChildren<Renderer>())
                { rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; rr.receiveShadows = false; }
                foreach (var c in glbDrone.GetComponentsInChildren<Collider>()) Destroy(c);
                int ri = 0;
                foreach (var tr in glbDrone.GetComponentsInChildren<Transform>())
                    if (tr.name.StartsWith("Prop") && ri < rotors.Length) rotors[ri++] = tr;
                if (ri == 0)
                    for (int ix = -1; ix <= 1; ix += 2)
                        for (int iz = -1; iz <= 1; iz += 2)
                        {
                            var r = new GameObject("Spinning_Propeller");
                            r.transform.SetParent(root, false);
                            r.transform.localPosition = new Vector3(ix * .43f, .065f, iz * .38f);
                            rotors[ri++] = r.transform;
                        }
                return;
            }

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
                    // شفرتان متعاكستان لكل مروحة مع غطاء محور صغير؛
                    // تفاصيل قليلة الكلفة وتظهر دوران المراوح بوضوح.
                    var blade2 = Gfx.Prim(
                        PrimitiveType.Cube, rotor.transform,
                        Vector3.zero,
                        new Vector3(.68f, .018f, .055f),
                        new Color(.09f, .1f, .09f),
                        false
                    );
                    blade2.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    Gfx.Prim(PrimitiveType.Sphere, rotor.transform,
                        Vector3.zero, Vector3.one * .105f,
                        new Color(.28f, .32f, .29f), false, .5f, .65f);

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
            motorAudio.playOnAwake = false;
            motorAudio.loop = true;
            motorAudio.volume = .85f;
            motorAudio.pitch = 1f;
            motorAudio.spatialBlend = .55f;
            motorAudio.dopplerLevel = .08f;
            motorAudio.minDistance = 1.5f;
            motorAudio.maxDistance = 55f;
            motorAudio.priority = 64;
            motorAudio.ignoreListenerPause = true;

            if (motorAudio.clip != null)
                motorAudio.Play();
            else
                Debug.LogError("MiniDrone: drone_motor audio clip is missing");
        }

        void Update()
        {
            if (finished)
                return;

            float dt = Time.deltaTime;
            if (diveActive)
            {
                UpdateGuidedDive(dt);
                return;
            }

            if (lockedTarget != null && lockedTarget.IsDead)
            {
                lockedTarget = null;
                RefreshLockButtonVisual();
            }

            Vector2 j = joystick != null
                ? joystick.Value
                : Vector2.zero;

            // نفس أسلوب قيادة الطائرة الكبيرة.
            // تسارع دوران المراوح تدريجي لتكون استجابة الدرون أنعم وأكثر واقعية.
            float targetYawRate = j.x * 30f;
            yawRate = Mathf.MoveTowards(yawRate, targetYawRate, 110f * dt);
            yaw += yawRate * dt;

            // ميلان بصري فقط: الأنف ينزل قليلاً عند الدفع للأمام.
            float targetPitch =
                Mathf.Clamp(j.y * 20f, -20f, 20f);

            pitch = Mathf.MoveTowards(
                pitch, targetPitch, 35f * dt
            );

            roll = Mathf.MoveTowards(
                roll, -j.x * 25f, 50f * dt
            );

            transform.rotation =
                Quaternion.Euler(pitch, yaw, roll);

            // اتجاه الحركة أفقي دائماً: الدفع للأمام لا يرفع المسيّرة.
            // الارتفاع يتحكم به زرا التسريع/التبطيء فقط.
            Vector3 forward =
                Quaternion.Euler(0f, yaw, 0f) *
                Vector3.forward;

            // المسيّرة الرباعية تحوم عند ترك العصا؛ الدفع الأمامي/الخلفي
            // يتدرج مع العصا بدلاً من استمرارها بسرعة ثابتة دون إدخال.
            currentSpeed = Mathf.MoveTowards(currentSpeed, j.y * speed, 22f * dt);
            Vector3 moveDirection = currentSpeed >= 0f ? forward : -forward;
            float step = Mathf.Abs(currentSpeed) * dt;

            // SphereCast يغطي عرض الهيكل. عند وجود عائق نتحرك فقط للمسافة الآمنة
            // ثم ننزلق بمحاذاة السطح بدلاً من متابعة خطوة كاملة داخل الجدار.
            float allowedStep = step;
            if (Physics.SphereCast(
                transform.position,
                .22f,
                moveDirection,
                out var hit,
                step + .8f,
                ~(1 << 2),
                QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform) &&
                    hit.collider.GetComponentInParent<PlayerController>() == null)
                {
                    allowedStep = Mathf.Min(step, Mathf.Max(0f, hit.distance - .24f));
                    Vector3 slide = Vector3.ProjectOnPlane(moveDirection, hit.normal);
                    if (slide.sqrMagnitude > .001f)
                    {
                        forward = slide.normalized;
                        allowedStep *= .65f;
                    }
                    else
                    {
                        allowedStep = 0f;
                    }
                    transform.position += hit.normal * .025f;

                    // لا نعيد إنشاء مؤثرات وصوت اصطدام في كل إطار أثناء ملامسة الجدار.
                    if (Time.time >= nextCollisionFeedback)
                    {
                        nextCollisionFeedback = Time.time + .18f;
                        Fx.Impact(hit.point, hit.normal, false);
                        Sfx.Play("hit", hit.point, .35f, .8f, .8f);
                    }
                }
            }

            Vector3 next = transform.position + moveDirection * allowedStep;

            next.x = Mathf.Clamp(next.x, -1990f, 1990f);
            next.z = Mathf.Clamp(next.z, -1990f, 1990f);
            if (Time.unscaledTime > liftInputUntil) liftInput = 0f;
            verticalSpeed = Mathf.MoveTowards(verticalSpeed, liftInput * 8f, 20f * dt);
            float dy = verticalSpeed * dt;
            // النزول: نتوقف قبل أي سطح تحت المسيّرة (أرض أو سطح) بدل حد مطلق 3 م.
            if (dy < 0f &&
                Physics.SphereCast(
                    next + Vector3.up * .3f, .22f, Vector3.down, out var downHit,
                    -dy + .55f, ~(1 << 2), QueryTriggerInteraction.Ignore) &&
                !downHit.collider.transform.IsChildOf(transform) &&
                downHit.collider.GetComponentInParent<PlayerController>() == null)
            {
                dy = -Mathf.Max(0f, downHit.distance - .3f - .15f);
                verticalSpeed = 0f;
            }
            next.y = Mathf.Clamp(next.y + dy, .6f, 240f);
            if (next.y >= 239.99f && verticalSpeed > 0f) verticalSpeed = 0f;

            transform.position = next;

            // فحص خط الرؤية 10 مرات/ثانية بدلاً من كل إطار لتخفيف Raycasts.
            if (Time.time >= nextTargetCheck)
            {
                nextTargetCheck = Time.time + .1f;
                UpdateTargetIndicator(forward);
            }

            // إبقاء موقع اللاعب متزامناً مع المسيّرة مثل الطائرة الكبيرة.
            if (player != null)
                player.transform.position = next;

            // دوران المراوح.
            foreach (Transform rotor in rotors)
            {
                if (rotor != null)
                    rotor.Rotate(
                        Vector3.up,
                        (650f + Mathf.Abs(currentSpeed) * 95f + Mathf.Abs(j.x) * 350f) * Time.deltaTime,
                        Space.Self
                    );
            }

            // تحديث صوت المحرك 12.5 مرة/ثانية يكفي لتتبع الحمل
            // ويمنع إعادة ضبط خصائص AudioSource في كل إطار.
            if (motorAudio != null && Time.time >= nextMotorAudioUpdate)
            {
                nextMotorAudioUpdate = Time.time + .08f;
                float load = Mathf.Clamp01(
                    Mathf.Abs(j.x) * .25f +
                    Mathf.Abs(j.y) * .45f +
                    Mathf.Abs(liftInput) * .30f
                );

                motorAudio.pitch = Mathf.Lerp(.9f, 1.4f, load);
                motorAudio.volume = Mathf.Lerp(.78f, 1f, load);
            }
        }

        void ToggleTargetLock()
        {
            if (finished || diveActive) return;

            // الضغط مرة أخرى على زر القفل يلغي الهدف الحالي.
            if (lockedTarget != null && !lockedTarget.IsDead)
            {
                lockedTarget = null;
                RefreshLockButtonVisual();
                return;
            }

            lockedTarget = FindClosestVisibleEnemy();
            RefreshLockButtonVisual();
        }

        EnemyAI FindClosestVisibleEnemy()
        {
            EnemyAI best = null;
            float bestDistance = 120f;
            Vector3 origin = transform.position + Vector3.up * .05f;
            Vector3 forward = transform.forward;
            const float halfFov = 38f;

            for (int i = 0; i < EnemyAI.All.Count; i++)
            {
                EnemyAI enemy = EnemyAI.All[i];
                if (enemy == null || enemy.IsDead || !enemy.IsRevealedToPlayer)
                    continue;

                Health hp = enemy.GetComponent<Health>();
                if (hp == null || hp.IsDead || hp == sourceHealth)
                    continue;

                Vector3 aimPoint = enemy.transform.position + Vector3.up * 1.15f;
                Vector3 toTarget = aimPoint - origin;
                float distance = toTarget.magnitude;
                if (distance < .5f || distance > bestDistance)
                    continue;

                if (Vector3.Angle(forward, toTarget) > halfFov)
                    continue;

                if (!Physics.Raycast(origin, toTarget / distance,
                    out RaycastHit hit, distance + .35f, ~(1 << 2),
                    QueryTriggerInteraction.Ignore))
                    continue;

                if (hit.collider == null ||
                    hit.collider.GetComponentInParent<EnemyAI>() != enemy)
                    continue;

                best = enemy;
                bestDistance = distance;
            }

            return best;
        }

        void BeginDiveOrDetonate()
        {
            if (finished || detonated) return;

            if (lockedTarget == null || lockedTarget.IsDead)
            {
                lockedTarget = null;
                Detonate(); // السلوك الأصلي عند عدم وجود قفل.
                return;
            }

            diveActive = true;
            yawRate = 0f;
            liftInput = 0f;
            currentSpeed = guidedDiveSpeed;
        }

        void UpdateGuidedDive(float dt)
        {
            if (lockedTarget == null || lockedTarget.IsDead)
            {
                lockedTarget = null;
                diveActive = false;
                currentSpeed = 0f;
                RefreshLockButtonVisual();
                return;
            }

            Vector3 aimPoint = lockedTarget.transform.position + Vector3.up * 1.15f;
            Vector3 toTarget = aimPoint - transform.position;
            float distance = toTarget.magnitude;

            if (distance <= 1.7f)
            {
                transform.position = aimPoint;
                if (player != null) player.transform.position = transform.position;
                Detonate();
                return;
            }

            Vector3 direction = toTarget / Mathf.Max(distance, .001f);
            Quaternion desiredRotation = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, desiredRotation, 260f * dt);

            yaw = transform.eulerAngles.y;
            pitch = -Mathf.DeltaAngle(0f, transform.eulerAngles.x);
            roll = 0f;

            float step = guidedDiveSpeed * dt;
            if (Physics.SphereCast(transform.position, .22f, direction,
                out RaycastHit hit, step + .35f, ~(1 << 2),
                QueryTriggerInteraction.Ignore) && hit.distance <= step + .001f)
            {
                if (hit.collider != null &&
                    hit.collider.GetComponentInParent<EnemyAI>() == lockedTarget)
                {
                    float safeStep = Mathf.Min(step, Mathf.Max(0f, hit.distance - .12f));
                    transform.position += direction * safeStep;
                    if (player != null) player.transform.position = transform.position;
                    Detonate();
                    return;
                }

                // لا نخترق الجدران: نوقف الانقضاض ونترك للمستخدم التحكم مجدداً.
                if (hit.collider != null &&
                    !hit.collider.transform.IsChildOf(transform) &&
                    hit.collider.GetComponentInParent<PlayerController>() == null)
                {
                    float safeStep = Mathf.Min(step, Mathf.Max(0f, hit.distance - .25f));
                    transform.position += direction * safeStep;
                    diveActive = false;
                    currentSpeed = 0f;
                    return;
                }
            }

            transform.position += direction * step;
            if (player != null)
                player.transform.position = transform.position;

            foreach (Transform rotor in rotors)
            {
                if (rotor != null)
                    rotor.Rotate(Vector3.up, 1050f * dt, Space.Self);
            }

            if (motorAudio != null && Time.time >= nextMotorAudioUpdate)
            {
                nextMotorAudioUpdate = Time.time + .08f;
                motorAudio.pitch = 1.4f;
                motorAudio.volume = 1f;
            }

            if (Vector3.Distance(transform.position, aimPoint) <= 1.7f)
                Detonate();
        }

        void UpdateTargetIndicator(Vector3 forward)
        {
            targetInSight = false;
            targetDistance = 0f;

            Vector3 origin = transform.position + forward * .9f;

            if (Physics.Raycast(
                origin,
                forward,
                out RaycastHit hit,
                120f,
                ~(1 << 2),
                QueryTriggerInteraction.Ignore))
            {
                // تجاهل جسم المسيّرة واللاعب.
                if (hit.collider.transform.IsChildOf(transform) ||
                    hit.collider.GetComponentInParent<PlayerController>() != null)
                    return;

                EnemyAI enemy = hit.collider.GetComponentInParent<EnemyAI>();
                Health hp = hit.collider.GetComponentInParent<Health>();

                if (enemy != null && hp != null && !hp.IsDead)
                {
                    targetInSight = true;
                    targetDistance = hit.distance;
                }
            }
        }

        void DrawTargetIndicator()
        {
            float cx = Screen.width * .5f;
            float cy = Screen.height * .5f;

            Color color = lockedTarget != null && !lockedTarget.IsDead
                ? Color.cyan
                : (targetInSight ? Color.green : Color.red);
            Color previous = GUI.color;
            GUI.color = color;

            float gap = 9f;
            float length = 19f;
            float thickness = 3f;

            // أربعة أذرع حول نقطة التصويب.
            GUI.DrawTexture(new Rect(cx - gap - length, cy - thickness / 2f,
                length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx + gap, cy - thickness / 2f,
                length, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - thickness / 2f, cy - gap - length,
                thickness, length), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - thickness / 2f, cy + gap,
                thickness, length), Texture2D.whiteTexture);

            if (targetStyle == null)
            {
                targetStyle = new GUIStyle(GUI.skin.label);
                targetStyle.fontSize = Mathf.Clamp(Screen.height / 48, 16, 25);
                targetStyle.fontStyle = FontStyle.Bold;
                targetStyle.alignment = TextAnchor.MiddleCenter;
            }

            targetStyle.normal.textColor = color;

            string message = lockedTarget != null && !lockedTarget.IsDead
                ? "هدف مقفول  " + Mathf.RoundToInt(Vector3.Distance(transform.position, lockedTarget.transform.position)) + " م"
                : (targetInSight
                    ? "هدف أمامك  " + Mathf.RoundToInt(targetDistance) + " م"
                    : "لا يوجد هدف");

            GUI.Label(
                new Rect(cx - 150f, cy + 32f, 300f, 38f),
                message,
                targetStyle
            );

            GUI.color = previous;
        }

        void LateUpdate()
        {
            if (finished || cameraRig == null || cameraRig.cam == null || cameraRig.enabled)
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
            if(fpv && !GameUI.SettingsOpen) CameraArtOverlay.Draw(true);

            if (buttonStyle == null)
            {
                const int n = 24;
                var face = new Texture2D(n, n, TextureFormat.RGBA32, false);
                face.name = "MiniDrone_Button_Beveled";
                face.filterMode = FilterMode.Bilinear;
                face.wrapMode = TextureWrapMode.Clamp;
                for (int y = 0; y < n; y++)
                for (int px = 0; px < n; px++)
                {
                    bool edge = px < 2 || y < 2 || px >= n - 2 || y >= n - 2;
                    Color pixel = edge
                        ? (y >= n - 2 ? new Color(.35f, .85f, 1f, 1f) : new Color(.02f, .1f, .18f, 1f))
                        : new Color(.025f, .09f, .15f, .98f);
                    face.SetPixel(px, y, pixel);
                }
                face.Apply(false, true);
                buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = Mathf.Clamp(Screen.height / 45, 16, 28),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { background = face, textColor = Color.white },
                    hover = { background = face, textColor = Color.white },
                    active = { background = face, textColor = new Color(.35f, .9f, 1f) },
                    border = new RectOffset(4, 4, 4, 4),
                    padding = new RectOffset(5, 5, 3, 3)
                };
            }

            DrawTargetIndicator(); if (hudBuilt) return;

            float w = Screen.width;
            float h = Screen.height;
            float bw = Mathf.Clamp(w * .19f, 120f, 190f);
            float bh = Mathf.Clamp(h * .075f, 48f, 75f);
            float x = w - bw - 20f;

            // زر قفل احتياطي إذا لم يوجد EventSystem لإنشاء أزرار اللمس.
            if (GUI.Button(
                new Rect(x, 18f, bw, bh),
                lockedTarget != null && !lockedTarget.IsDead ? "إلغاء قفل الهدف" : "قفل أقرب هدف",
                buttonStyle))
            {
                ToggleTargetLock();
            }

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
                lockedTarget != null && !lockedTarget.IsDead ? "انقضاض موجّه" : "تفجير",
                buttonStyle))
            {
                BeginDiveOrDetonate();
            }

            // التحكم بالارتفاع على الحافة اليسرى؛ الضغط المستمر يرفع/يخفض
            // المسيّرة بسلاسة مع تثبيت الارتفاع عند ترك الزر.
            // Place altitude controls in the upper-left safe strip, above the
            // movement joystick hit zone. This prevents a single touch from
            // activating both altitude and movement at once.
            float liftW = Mathf.Clamp(w * .15f, 100f, 150f);
            float liftH = Mathf.Clamp(bh * .82f, 42f, 62f);
            float liftX = 16f;
            float liftY = h * .12f;
            float liftGap = Mathf.Max(8f, h * .012f);
            if (GUI.RepeatButton(new Rect(liftX, liftY, liftW, liftH), "ارتفاع +", buttonStyle))
            {
                liftInput = 1f;
                liftInputUntil = Time.unscaledTime + .12f;
            }
            if (GUI.RepeatButton(new Rect(liftX, liftY + liftH + liftGap, liftW, liftH), "ارتفاع -", buttonStyle))
            {
                liftInput = -1f;
                liftInputUntil = Time.unscaledTime + .12f;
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

            const float radius = 9f;
            const float maxDamage = 240f;
            const float minDamage = 160f;

            Fx.Explosion(point, radius);
            Net.NetWorldSync.Explosion(point, radius);
            Sfx.Play("explosion", point, 1.2f, .9f, .35f);

            damagedHealth.Clear();
            int hitCount = Physics.OverlapSphereNonAlloc(
                point, radius, blastBuffer, ~0,
                QueryTriggerInteraction.Collide
            );

            // المسار المعتاد بلا تخصيص GC؛ نحتفظ بمسار احتياطي إذا امتلأ المخزن.
            if (hitCount >= blastBuffer.Length)
            {
                foreach (Collider col in Physics.OverlapSphere(
                    point, radius, ~0, QueryTriggerInteraction.Collide))
                    ApplyBlastDamage(col, point, radius, maxDamage, minDamage);
            }
            else
            {
                for (int i = 0; i < hitCount; i++)
                    ApplyBlastDamage(blastBuffer[i], point, radius, maxDamage, minDamage);
            }

            damagedHealth.Clear();

            ExitFlight();
        }

        void ApplyBlastDamage(
            Collider col, Vector3 point, float radius,
            float maxDamage, float minDamage)
        {
            if (col == null) return;

            EnemyAI enemy = col.GetComponentInParent<EnemyAI>();
            Health hp = col.GetComponentInParent<Health>();

            if (enemy == null || hp == null || hp == sourceHealth ||
                hp.IsDead || !damagedHealth.Add(hp))
                return;

            float distance = Vector3.Distance(
                point, col.ClosestPoint(point));
            float normalizedDistance = Mathf.Clamp01(distance / radius);

            // ضرر متدرج حسب المسافة، مع إصابة كل عدو مرة واحدة فقط.
            float amount = Mathf.Lerp(
                maxDamage, minDamage, normalizedDistance);

            hp.Damage(
                amount,
                player != null ? player.gameObject : null
            );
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
