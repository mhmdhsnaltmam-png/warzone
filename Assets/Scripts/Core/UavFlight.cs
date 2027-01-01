using UnityEngine;

namespace WarZone
{
    /// تحكم عن بعد مع بقاء المشغّل في موقعه.
    public class UavFlight : MonoBehaviour
    {
        public bool Flying;
        PlayerController pc; CameraRig rig; WeaponSystem ws; TouchJoystick joy;
        Transform visual; Vector3 visualBasePos; float yawOffset;
        float yaw, pitch, roll, yawRate, speed = 42f, curSpeed = 42f, hp = 150f, nextGun, nextMissile, hitFlash;
        float gunHeld; Health playerHealth;
        float nextTargetRefresh;
        float nextHudEnemyCount;
        float nextEngineAudioUpdate;
        float nextCollisionDamage;
        int cachedNearbyEnemies;
        int missileAmmo = 80;
        int bombAmmo = 60;
        EnemyAI lockedTarget;
        bool camFpv; float cameraFov=70f, cameraZoom=70f; float scanUntil, nextScan, flashUntil, nextBomb;
        readonly System.Collections.Generic.List<EnemyAI> scanned = new System.Collections.Generic.List<EnemyAI>(44);
        GUIStyle sBtn, sBtnBig, sHud, sTag;
        Vector3 home; GameObject weaponHolder;
        Collider[] cols;
        AudioSource engineAudio;

        public static GameObject Create(Transform parent, Vector3 pos)
        {
            var g = GlbLoader.Spawn("Prop_UAV", 7f, parent, pos, 20f, true, false);
            if (g == null) return null;
            g.name = "FlyableUav";
            g.AddComponent<UavFlight>();
            return g;
        }

        void Start()
        {
            home = transform.position;
            visual = transform.childCount > 0 ? transform.GetChild(0) : null;
            if (visual != null) visualBasePos = visual.localPosition;
            yawOffset = PlayerPrefs.GetFloat("uav_yaw", 0f);
            ApplyVisual();
            cols = GetComponents<Collider>();
        }

        void StartEngineAudio()
        {
            if (engineAudio == null)
                engineAudio = gameObject.AddComponent<AudioSource>();

            engineAudio.clip = Sfx.Get("uav_large_motor");
            engineAudio.loop = true;
            engineAudio.playOnAwake = false;
            engineAudio.spatialBlend = 0.65f;
            engineAudio.volume = 0.65f;
            engineAudio.pitch = 0.9f;
            engineAudio.dopplerLevel = 0.3f;
            engineAudio.minDistance = 10f;
            engineAudio.maxDistance = 180f;
            engineAudio.ignoreListenerPause = true;

            if (!engineAudio.isPlaying)
                engineAudio.Play();
        }

        void UpdateEngineAudio()
        {
            if (engineAudio == null || !engineAudio.isPlaying ||
                Time.time < nextEngineAudioUpdate) return;

            // AudioSource لا يحتاج إعادة ضبط خصائصه كل إطار؛ 12.5Hz
            // يحافظ على تغير صوت المحرك مع تخفيف عمل CPU على الهاتف.
            nextEngineAudioUpdate = Time.time + .08f;
            float load = Mathf.InverseLerp(0f, speed * 1.5f, curSpeed);
            engineAudio.pitch = Mathf.Lerp(0.82f, 1.18f, load);
            engineAudio.volume = Mathf.Lerp(0.48f, 0.82f, load);
        }

        void StopEngineAudio()
        {
            if (engineAudio != null && engineAudio.isPlaying)
                engineAudio.Stop();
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
            if (playerHealth == null && pc != null) playerHealth = pc.GetComponent<Health>();
        }

        internal bool Summon(Vector3 point,float heading)
        {
            FindRefs();
            if(Flying || !pc || !pc.isActiveAndEnabled || !pc.GroundedNow || !rig) return false;
            transform.SetPositionAndRotation(point,Quaternion.Euler(0,heading,0));
            Enter();
            return Flying;
        }

        void Enter()
        {
            FindRefs();
            if (pc == null || rig == null) return;
            ResetRepeatTouch();
            Flying = true;
            if(visual) visual.gameObject.SetActive(true);
            camFpv=true;
            if(rig.cam) cameraZoom=cameraFov=rig.cam.fieldOfView;
            StartEngineAudio();
            pc.BeginRemote(transform);
            if (ws != null) { ws.PressFire(false); ws.enabled = false; }
            if (weaponHolder != null) weaponHolder.SetActive(false);
            flightUI = Object.FindFirstObjectByType<GameUI>();
            if (flightUI != null) flightUI.SetFlight(true, this);
            if (rig.body != null) rig.body.SetVisible(true);
            rig.enabled = false;
            yaw = transform.eulerAngles.y; pitch = 6f; roll = 0f; yawRate = 0f; hp = 150f; curSpeed = speed;
            transform.position += Vector3.up * 3f;
            if (cols != null) foreach (var c in cols) c.enabled = false;
        }

        internal void StopControl() { if (Flying) Exit(false); }
        internal void Intercept() { if (Flying) { Exit(true); } }

        void Exit(bool crashed)
        {
            ResetRepeatTouch();
            Flying = false;
            Net.NetWorldSync.ReleaseDrone();
            StopEngineAudio();
            Vector3 p = transform.position;
            float gy = 0f;
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 400f, ~(1 << 2))) gy = hit.point.y;
            Vector3 land = new Vector3(p.x, gy, p.z);
            if (crashed || Net.NetLobby.InRoom) land = home;
            transform.position = land; transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (cols != null) foreach (var c in cols) c.enabled = true;
            bool alive = !playerHealth || !playerHealth.IsDead;
            if (pc) pc.EndRemote(alive);
            if (ws) ws.enabled = alive;
            if (weaponHolder != null) weaponHolder.SetActive(true);
            if (flightUI != null) flightUI.SetFlight(false);
            flightUI = null;
            if (rig != null)
            {
                if(rig.cam) rig.cam.fieldOfView=cameraFov;
                rig.enabled = true;
                if (rig.body != null) rig.body.SetVisible(!rig.firstPerson);
            }
        }

        void Update()
        {
            if (!Flying)
            {
                bool parked=!Net.NetLobby.InRoom;
                if(visual && visual.gameObject.activeSelf!=parked) visual.gameObject.SetActive(parked);
                if(cols!=null) foreach(var col in cols) if(col && col.enabled!=parked) col.enabled=parked;
                return;
            }
            Vector2 j = joy != null ? joy.Value : Vector2.zero;
            float dt = Time.deltaTime;
            // تحكم ناعم: العصا تُنعَّم ولا تدور بحدّة
            // تسارع دوران تدريجي يعطي إحساس وزن الطائرة ويخفف تغير الاتجاه الحاد.
            float targetYawRate = j.x * 47f;
            yawRate = Mathf.MoveTowards(yawRate, targetYawRate, 100f * dt);
            yaw += yawRate * dt;
            float targetPitch = Mathf.Clamp(j.y * 28f, -28f, 28f);
            pitch = Mathf.MoveTowards(pitch, targetPitch, 35f * dt);
            roll = Mathf.MoveTowards(roll, -j.x * 25f, 50f * dt);
            transform.rotation = Quaternion.Euler(-pitch, yaw, roll);

            Vector3 fwd = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            // Gamepad magnitude controls the fictional aircraft cruise rate smoothly.
            float inputMagnitude=Mathf.Clamp01(j.magnitude);
            float cruise=Mathf.Lerp(speed*.60f,speed*1.35f,Mathf.SmoothStep(0f,1f,inputMagnitude));
            curSpeed = Mathf.MoveTowards(curSpeed, cruise, 22f * dt);
            UpdateEngineAudio();
            // Keep horizontal travel and camera pitch independent of sink rate.
            Vector3 travel = fwd * (curSpeed * dt);
            if (travel.y < 0f)
            {
                Vector3 here = transform.position;
                float ground = Mathf.Max(0f, IslandTerrainStreamer.MeshHeight(here.x, here.z));
                float clearance = here.y - ground;
                travel.y *= Mathf.SmoothStep(.15f, .5f, Mathf.InverseLerp(4f, 24f, clearance));
            }
            float step = travel.magnitude;
            Vector3 sweep = step > .00001f ? travel / step : fwd;
            // فحص حجمي يحمي أجنحة/جسم الطائرة من اختراق الحواف؛ استعلام واحد لكل إطار.
            if (Physics.SphereCast(transform.position, 1.05f, sweep, out var hit, step + 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform) && hit.collider.transform != transform
                && hit.collider.GetComponentInParent<PlayerController>() == null)
            {
                // اصطدام: إيقاف آمن مع فترة حماية تمنع استنزاف الصحة كل إطار
                // إذا بقي جسم الطائرة ملاصقاً للعائق.
                curSpeed = 0f;
                if (Time.time >= nextCollisionDamage)
                {
                    nextCollisionDamage = Time.time + .8f;
                    hp -= 20f;
                    hitFlash = Time.time + .4f;
                    transform.position += hit.normal * 1.2f;
                    yaw += 12f;
                    Fx.Impact(hit.point, hit.normal, false);
                    Sfx.Play("hit", hit.point, .7f, .6f, .9f);
                    if (hp <= 0f) { Fx.Explosion(transform.position, 8f); Net.NetWorldSync.Explosion(transform.position, 8f); Exit(true); return; }
                }
                return;
            }
            Vector3 np = transform.position + travel;
            np.x = Mathf.Clamp(np.x, -1990f, 1990f); np.z = Mathf.Clamp(np.z, -1990f, 1990f);
            np.y = Mathf.Clamp(np.y, 4f, 300f);
            transform.position = np;

            // تحديث قفل الهدف بمعدل ثابت بدلاً من فحص كل عدو وإطلاق Raycast كل إطار.
            if (Time.time >= nextTargetRefresh)
            {
                nextTargetRefresh = Time.time + .12f;
                lockedTarget = FindMissileTarget(CurFwd());
            }

            if (gunHeld > Time.time - .2f && Time.time >= nextGun) { nextGun = Time.time + .09f; FireGun(fwd); }
        }

        Vector3 Nose(Vector3 fwd) => transform.position + fwd * 3.5f - Vector3.up * .6f;

        void FireGun(Vector3 fwd)
        {
            Vector3 o = Nose(fwd);
            Vector3 d = (fwd + Random.insideUnitSphere * .012f).normalized;
            Vector3 end = o + d * 220f;
            if (Physics.Raycast(o, d, out var h, 220f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                end = h.point;
                var hp2 = h.collider.GetComponentInParent<Health>();
                if (hp2 != null && hp2 != playerHealth) { hp2.Damage(45f, pc != null ? pc.gameObject : null); Fx.Impact(h.point, h.normal, true); }
                else Fx.Impact(h.point, h.normal, false);
            }
            Fx.Tracer(o, end);
            Sfx.Play("shot_rifle", o, .7f, 1.1f, .8f);
            WeaponSystem.NetShot?.Invoke(o, end, "shot_rifle");
        }

        Vector3 CurFwd() => Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;

        EnemyAI FindMissileTarget(Vector3 forward)
        {
            // اختر أقرب عدو داخل مخروط التوجيه أولاً، ثم نفّذ Raycast واحداً
            // للتحقق من خط الرؤية بدلاً من Raycast متكرر لكل مرشح.
            EnemyAI best = null;
            float bestDistance = 260f * 260f;
            Vector3 origin = Nose(forward);
            Vector3 aimForward = forward.sqrMagnitude > .001f
                ? forward.normalized
                : transform.forward;

            // احتفظ بالقفل الحالي ما دام الهدف حياً وضمن مخروط التوجيه وخط الرؤية.
            // هذا يتجنب المرور على قائمة الأعداء كاملة في كل تحديث أثناء ثبات القفل.
            if (lockedTarget != null && !lockedTarget.IsDead)
            {
                Vector3 lockedPoint = lockedTarget.transform.position + Vector3.up;
                Vector3 lockedDelta = lockedPoint - origin;
                float lockedSqrDistance = lockedDelta.sqrMagnitude;
                if (lockedSqrDistance > .01f &&
                    lockedSqrDistance <= 260f * 260f &&
                    Vector3.Dot(aimForward, lockedDelta.normalized) >= .90f)
                {
                    float lockedDistance = Mathf.Sqrt(lockedSqrDistance);
                    if (Physics.Raycast(origin, lockedDelta / lockedDistance,
                        out var lockedHit, lockedDistance,
                        ~(1 << 2), QueryTriggerInteraction.Ignore) &&
                        lockedHit.collider.GetComponentInParent<EnemyAI>() == lockedTarget)
                        return lockedTarget;
                }
            }

            foreach (var e in EnemyAI.All)
            {
                if (e == null || e.IsDead) continue;

                Vector3 aimPoint = e.transform.position + Vector3.up;
                Vector3 toTarget = aimPoint - origin;
                float sqrDistance = toTarget.sqrMagnitude;
                if (sqrDistance > bestDistance || sqrDistance < .01f) continue;

                float invDistance = 1f / Mathf.Sqrt(sqrDistance);
                float dot = Vector3.Dot(aimForward, toTarget * invDistance);
                if (dot < .90f) continue;

                best = e;
                bestDistance = sqrDistance;
            }

            if (best == null) return null;

            Vector3 bestPoint = best.transform.position + Vector3.up;
            Vector3 bestDelta = bestPoint - origin;
            float distance = Mathf.Sqrt(bestDistance);
            Vector3 direction = bestDelta / Mathf.Max(.001f, distance);

            if (!Physics.Raycast(origin, direction, out var hit,
                distance, ~(1 << 2), QueryTriggerInteraction.Ignore))
                return null;

            return hit.collider.GetComponentInParent<EnemyAI>() == best
                ? best
                : null;
        }

        void LaunchMissile()
        {
            if (Time.time < nextMissile) return;

            if (missileAmmo <= 0)
            {
                Sfx.Play2D("empty", .8f);
                return;
            }

            // استخدم قفل الهدف الذي يتم تحديثه دورياً أثناء الطيران؛
            // لا نكرر فحص جميع الأعداء وRaycast إضافياً عند ضغط زر الإطلاق.
            if (lockedTarget == null || lockedTarget.IsDead)
                lockedTarget = FindMissileTarget(CurFwd());

            if (lockedTarget == null)
            {
                Sfx.Play2D("bolt", .6f, .8f);
                return;
            }

            nextMissile = Time.time + 1.8f;
            var fwd = CurFwd();
            Missile.Spawn(Nose(fwd), fwd, 110f, 9f, 170f,
                pc != null ? pc.gameObject : null, playerHealth, lockedTarget, missileAudio: true);
            missileAmmo--;
            Sfx.Play("uav_launch", transform.position, .9f, 1f, .8f);
            Net.NetWorldSync.UavLaunch(transform.position);
        }

        void DropBomb()
        {
            if (Time.time < nextBomb) return;
            if (bombAmmo <= 0) { Sfx.Play2D("bolt", .6f, .8f); return; }

            var fwd = CurFwd();
            // القنبلة تستفيد من نفس قفل الهدف الدوري لتجنب مسح إضافي للأعداء.
            var target = lockedTarget;
            if (target == null || target.IsDead)
                target = FindMissileTarget(fwd);
            if (target == null) { Sfx.Play2D("bolt", .6f, .8f); return; }

            nextBomb = Time.time + 2.5f;
            var d = (fwd * .35f + Vector3.down).normalized;
            Missile.Spawn(transform.position - Vector3.up * 1.2f, d, 55f, 11f, 220f,
                pc != null ? pc.gameObject : null, playerHealth, target, 75f);
            bombAmmo--;
        }

        // مسح المنطقة: يكشف الأعداء القريبين لمدة 20 ثانية (علامات حمراء على الشاشة حتى خلف الجدران)
        GameUI flightUI;
        internal bool HasContact(EnemyAI enemy) =>
            Time.time < scanUntil && scanned.Contains(enemy);

        void Scan()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + 25f; scanUntil = Time.time + 20f; flashUntil = Time.time + .25f;
            scanned.Clear();
            foreach (var e in EnemyAI.All)
                if (e != null && !e.IsDead)
                {
                    e.RevealFor(20f);
                    scanned.Add(e);
                }
            Sfx.Play2D("bolt", .8f, .7f);
        }

        public class Missile : MonoBehaviour
        {
            // مخزن مشترك لتجنب إنشاء مصفوفة Colliders عند كل انفجار.
            // HashSet لكل صاروخ يمنع تكرار ضرر الهدف ذي عدة Colliders.
            static readonly Collider[] overlapBuffer = new Collider[128];
            static readonly System.Collections.Generic.Stack<Missile> pool =
                new System.Collections.Generic.Stack<Missile>(24);
            const int MaxPoolSize = 24;
            readonly System.Collections.Generic.HashSet<Health> damagedHealth =
                new System.Collections.Generic.HashSet<Health>();
            Vector3 dir; float speed, radius, damage, life = 7f; GameObject src; Health ignoreHp;
            EnemyAI target; float turnRate = 130f;
            bool missileAudio;
            TrailRenderer trail;
            GameObject guidedVisual, bombVisual;

            static Missile CreatePooled()
            {
                var g = new GameObject("UavMissile");
                var bomb = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                bomb.transform.SetParent(g.transform,false);
                bomb.GetComponent<Collider>().enabled=false;
                bomb.transform.localScale=new Vector3(.22f,.55f,.22f);
                bomb.GetComponent<Renderer>().sharedMaterial=Gfx.Mat(new Color(.25f,.27f,.22f),.5f,.6f);
                var tr = g.AddComponent<TrailRenderer>();
                tr.time = .35f;
                tr.startWidth = .25f;
                tr.endWidth = 0f;
                tr.sharedMaterial = Gfx.Mat(new Color(1f, .7f, .3f), .1f);
                tr.startColor = Color.white;
                tr.endColor = new Color(1f, 1f, 1f, 0f);
                var missile = g.AddComponent<Missile>();
                missile.bombVisual=bomb;
                missile.guidedVisual=Fleet.AttachMissile(g.transform,false,1.1f);
                missile.trail = tr;
                g.SetActive(false);
                return missile;
            }

            public static void Spawn(Vector3 pos, Vector3 direction, float speed, float radius,
                float damage, GameObject src, Health ignoreHp, EnemyAI target = null,
                float turnRate = 130f, bool missileAudio = false)
            {
                Missile m = null;
                while (pool.Count > 0 && m == null) m = pool.Pop();
                if (m == null) m = CreatePooled();
                Transform missileTransform = m.transform;
                missileTransform.position = pos;
                missileTransform.rotation = Quaternion.LookRotation(direction) *
                    Quaternion.Euler(90f, 0f, 0f);
                if (m.trail != null) m.trail.Clear();
                m.dir = direction.normalized;
                m.speed = speed;
                m.radius = radius;
                m.damage = damage;
                m.life = 7f;
                m.src = src;
                m.ignoreHp = ignoreHp;
                m.target = target;
                m.turnRate = turnRate;
                m.missileAudio = missileAudio;
                m.trail.enabled = !missileAudio;
                if(missileAudio) Fx.Ignite(pos,false);
                // Bombs and guided missiles reuse the same pool.
                m.guidedVisual.SetActive(missileAudio);
                m.bombVisual.SetActive(!missileAudio);
                m.damagedHealth.Clear();
                m.gameObject.SetActive(true);
            }

            void Update()
            {
                float dt = Time.deltaTime, step = speed * dt;
                life -= dt;

                if (target != null && !target.IsDead)
                {
                    Vector3 aimPoint = target.transform.position + Vector3.up;
                    Vector3 desired = (aimPoint - transform.position).normalized;
                    dir = Vector3.RotateTowards(dir, desired, turnRate * Mathf.Deg2Rad * dt, 0f).normalized;
                    transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(90f, 0f, 0f);
                }
                else target = null;

                // فحص حجمي صغير يطابق عرض جسم الصاروخ ويقلل احتمال اختراق
                // الأجسام عند السرعات العالية دون إضافة أكثر من استعلام واحد للإطار.
                if (Physics.SphereCast(transform.position, .11f, dir, out var h,
                    step + .3f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                    && h.collider.GetComponentInParent<PlayerController>() == null)
                { Boom(h.point); return; }
                if(missileAudio) Fx.Motor(transform.position,transform.position+dir*step,.55f);
                transform.position += dir * step;
                if (life <= 0f || transform.position.y < -1f) Boom(transform.position);
            }

            Vector3 endPoint;

            void ApplyDamage(Collider c)
            {
                if (c == null) return;
                var health = c.GetComponentInParent<Health>();
                if (health == null || health == ignoreHp ||
                    !damagedHealth.Add(health)) return;

                float dist = Vector3.Distance(endPoint, c.bounds.ClosestPoint(endPoint));
                health.Damage(damage * (1f - Mathf.Clamp01(dist / radius)), src);
            }

            void Boom(Vector3 end)
            {
                endPoint = end;
                Fx.Explosion(end, radius);
                if (missileAudio) Net.NetWorldSync.UavImpact(end, radius);
                else Net.NetWorldSync.Explosion(end, radius);
                Sfx.Play(missileAudio ? "uav_impact" : "explosion", end, 1f, 1f, .9f);
                damagedHealth.Clear();
                int count = Physics.OverlapSphereNonAlloc(
                    end, radius, overlapBuffer, ~0,
                    QueryTriggerInteraction.Collide);

                // عند امتلاء المخزن نستخدم المسار الكامل حتى لا نفقد أهدافاً
                // في منطقة شديدة الازدحام؛ الحالة المعتادة بلا تخصيص GC.
                if (count >= overlapBuffer.Length)
                {
                    foreach (var c in Physics.OverlapSphere(
                        end, radius, ~0, QueryTriggerInteraction.Collide))
                    {
                        ApplyDamage(c);
                    }
                }
                else
                {
                    for (int i = 0; i < count; i++)
                        ApplyDamage(overlapBuffer[i]);
                }

                damagedHealth.Clear();
                target = null;
                src = null;
                ignoreHp = null;
                if (pool.Count < MaxPoolSize)
                {
                    if (trail != null) trail.Clear();
                    gameObject.SetActive(false);
                    pool.Push(this);
                }
                else
                {
                    Destroy(gameObject);
                }
            }
        }

        void LateUpdate()
        {
            if (!Flying || rig == null || rig.cam == null || rig.enabled) return;
            var cam = rig.cam.transform;
            rig.cam.fieldOfView=Mathf.Lerp(rig.cam.fieldOfView,camFpv ? cameraZoom : cameraFov,1f-Mathf.Exp(-10f*Time.deltaTime));
            if (camFpv)
            {
                Vector3 f2 = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                cam.position = transform.position + f2 * 4f - Vector3.up * .3f;
                cam.rotation = Quaternion.LookRotation(f2, Vector3.up);
                return;
            }
            Vector3 fwd = Quaternion.Euler(-pitch * .6f, yaw, 0) * Vector3.forward;
            Vector3 want = transform.position - fwd * 16f + Vector3.up * 5f;
            cam.position = Vector3.Lerp(cam.position, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
            var look = transform.position + fwd * 12f - cam.position;
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        static Texture2D uavButtonFace;
        static Texture2D BuildUavButtonFace()
        {
            if (uavButtonFace != null) return uavButtonFace;
            const int n = 32;
            uavButtonFace = new Texture2D(n, n, TextureFormat.RGBA32, false);
            uavButtonFace.name = "UAV_Button_Beveled";
            uavButtonFace.filterMode = FilterMode.Bilinear;
            uavButtonFace.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool edge = x < 2 || y < 2 || x >= n - 2 || y >= n - 2;
                float shade = .72f + .28f * (y / (float)(n - 1));
                Color col = edge
                    ? (y >= n - 2 ? new Color(.42f, .82f, 1f, 1f) : new Color(.025f, .12f, .2f, 1f))
                    : new Color(.025f * shade, .105f * shade, .17f * shade, .98f);
                uavButtonFace.SetPixel(x, y, col);
            }
            uavButtonFace.Apply(false, true);
            return uavButtonFace;
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> uavTex =
            new System.Collections.Generic.Dictionary<string, Texture2D>();
        GUIStyle sFlightLabel;

        static Texture2D UavTex(string n)
        {
            Texture2D t;
            if (uavTex.TryGetValue(n, out t)) return t;
            t = Resources.Load<Texture2D>("HUD_UAV/" + n);
            uavTex[n] = t;
            return t;
        }

        // Unity's IMGUI repeat button only tracks the emulated primary pointer.
        // Mobile HUD repeat controls own their own contact, independent of the joystick.
        HudHoldContact repeatTouch;
        int repeatTouchFrame=-1;
        bool repeatTouchValue;
        void ResetRepeatTouch()
        {
            repeatTouch.Reset(); repeatTouchFrame=-1; repeatTouchValue=false;
        }
        bool RepeatTouch(Rect rect)
        {
            if(Time.timeScale<=0f) { ResetRepeatTouch(); return false; }
            if (repeatTouchFrame==Time.frameCount) return repeatTouchValue;
            repeatTouchFrame=Time.frameCount;
            repeatTouch.BeginFrame(Screen.width,Screen.height);
            for (int i=0;i<Input.touchCount;i++)
            {
                Touch touch=Input.GetTouch(i);
                bool active=touch.phase!=TouchPhase.Ended && touch.phase!=TouchPhase.Canceled;
                Vector2 point=new Vector2(touch.position.x,Screen.height-touch.position.y);
                repeatTouch.Sample(touch.fingerId,touch.phase==TouchPhase.Began,active,rect.Contains(point));
            }
            return repeatTouchValue=repeatTouch.EndFrame();
        }
        void OnApplicationFocus(bool focused) { if(!focused) ResetRepeatTouch(); }
        void OnApplicationPause(bool paused) { if(paused) ResetRepeatTouch(); }
        void OnDisable() => ResetRepeatTouch();

        // زر بصورة جاهزة؛ إن غابت الصورة يعود للزر القديم.
        bool FBtn(Rect r, string tex, string label, bool repeat, GUIStyle fallback)
        {
            bool multiTouch=repeat && (Input.touchCount>0 || repeatTouch.Active);
            Texture2D t = UavTex(tex);
            if (t == null)
            {
                if (multiTouch) { GUI.Box(r,label,fallback); return RepeatTouch(r); }
                return repeat ? GUI.RepeatButton(r, label, fallback) : GUI.Button(r, label, fallback);
            }

            float asp = t.width / (float)t.height;
            Rect d = r;
            if (r.width / r.height > asp) { d.width = r.height * asp; d.x = r.x + (r.width - d.width) * .5f; }
            else { d.height = r.width / asp; d.y = r.y + (r.height - d.height) * .5f; }
            GUI.DrawTexture(d, t, ScaleMode.StretchToFill, true);

            if (sFlightLabel == null)
                sFlightLabel = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow
                };
            sFlightLabel.fontSize = Mathf.Max(10, Mathf.RoundToInt(d.height * .15f));
            Rect lr = new Rect(d.x, d.y + d.height * .70f, d.width, d.height * .22f);
            sFlightLabel.normal.textColor = new Color(0f, 0f, 0f, .85f);
            GUI.Label(new Rect(lr.x + 1f, lr.y + 1f, lr.width, lr.height), label, sFlightLabel);
            sFlightLabel.normal.textColor = new Color(.6f, 1f, .95f, 1f);
            GUI.Label(lr, label, sFlightLabel);

            if (multiTouch) return RepeatTouch(r);
            return repeat
                ? GUI.RepeatButton(r, GUIContent.none, GUIStyle.none)
                : GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void MakeStyles()
        {
            if (sBtn != null) return;
            Texture2D face = BuildUavButtonFace();
            sBtn = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.Max(11, Screen.height / 55),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = face, textColor = Color.white },
                hover = { background = face, textColor = Color.white },
                active = { background = face, textColor = new Color(.35f, .9f, 1f) },
                border = new RectOffset(5, 5, 5, 5),
                padding = new RectOffset(5, 5, 3, 3)
            };
            sBtnBig = new GUIStyle(sBtn) { fontSize = Mathf.Max(13, Screen.height / 45) };
            sHud = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 50), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            sTag = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(10, Screen.height / 62), fontStyle = FontStyle.Bold };
        }

        void OnGUI()
        {
            if (GameUI.SettingsOpen) { ResetRepeatTouch(); return; }
            FindRefs();
            if (pc == null || (Flying && flightUI != null && flightUI.IslandMapOpen)) { ResetRepeatTouch(); return; }
            MakeStyles();
            float H = Screen.height, W = Screen.width;
            float bw = W * .10f, bh = H * .085f, gap = H * .012f;

            if (!Flying)
            {
                if (Net.NetLobby.InRoom || !pc.enabled || !pc.GroundedNow || pc.Dropping || (ws && ws.Aiming)) return;   // اللاعب داخل مركبة أخرى
                if ((pc.transform.position - transform.position).sqrMagnitude < 14f * 14f)
                {
                    // زر التحكم على الحافة اليمنى السفلية؛ يترك مركز الرؤية خالياً.
                    float enterW = Mathf.Clamp(W * .18f, 150f, 230f);
                    float enterH = Mathf.Clamp(H * .085f, 48f, 76f);
                    if (GUI.Button(new Rect(W - enterW - 18f, H - enterH - 22f,
                        enterW, enterH), ArabicText.Fix("تحكم عن بعد"), sBtnBig)) Enter();
                }
                return;
            }

            bool hasFrame = camFpv && !GameUI.SettingsOpen && CameraArtOverlay.Draw(false);

            // لوحة جهاز التحكم (أعلى الوسط)
            if (Time.time >= nextHudEnemyCount)
            {
                nextHudEnemyCount = Time.time + .5f;
                int count = 0;
                foreach (var e in EnemyAI.All)
                    if (e != null && !e.IsDead && e.IsRevealedToPlayer &&
                        (e.transform.position - transform.position).sqrMagnitude < 140f * 140f) count++;
                cachedNearbyEnemies = count;
            }
            int near = cachedNearbyEnemies;
            var panel = new Rect(W * .5f - W * .21f, H * .015f, W * .42f, H * .075f);
            GUI.Box(panel, GUIContent.none);
            sHud.normal.textColor = Time.time < hitFlash ? Color.red : new Color(.6f, 1f, .6f);
            GUI.Label(panel, "UAV  HP " + Mathf.CeilToInt(Mathf.Max(0, hp)) + "   ALT " + Mathf.RoundToInt(transform.position.y) + "m   SPD " + Mathf.RoundToInt(curSpeed)
                + "   ENEMY " + near + "   " + (lockedTarget != null && !lockedTarget.IsDead ? "LOCK" : "SEARCH")
                + "   MSL " + missileAmmo + "   BMB " + bombAmmo, sHud);

            // يسار (أعلى): خروج / كاميرا / دوران الموديل
            // الشكل فقط صور جديدة؛ الاستدعاءات والوظائف كما هي.
            float fs = Mathf.Clamp(H * .15f, 70f, 150f);
            float lx = W * .015f, ly = H * .015f;
            if (FBtn(new Rect(lx, ly, fs, fs), "uav_exit", "EXIT", false, sBtn)) Exit(false);
            if (FBtn(new Rect(lx, ly + (fs + gap), fs, fs), "uav_cam", camFpv ? "CAM: FPV" : "CAM: CHASE", false, sBtn)) camFpv = !camFpv;
            if(camFpv)
            {
                float zw=Mathf.Clamp(H*.09f,42f,82f), zh=Mathf.Clamp(H*.066f,34f,60f);
                float zx=lx+fs+gap, zy=ly+fs+gap;
                if(GUI.Button(new Rect(zx,zy,zw,zh),"ZOOM +",sBtn)) cameraZoom=Mathf.Max(25f,cameraZoom-8f);
                if(GUI.Button(new Rect(zx,zy+zh+gap,zw,zh),"ZOOM -",sBtn)) cameraZoom=Mathf.Min(cameraFov,cameraZoom+8f);
            }
            if (FBtn(new Rect(lx, ly + (fs + gap) * 2f, fs, fs), "uav_turn", "TURN 90", false, sBtn))
            {
                yawOffset = Mathf.Repeat(yawOffset + 90f, 360f);
                PlayerPrefs.SetFloat("uav_yaw", yawOffset); ApplyVisual();
            }

            // يمين (أسفل): شبكة 2×2 صغيرة
            float rx = W - fs * 2f - gap - W * .015f, ry = H - fs * 2f - gap - H * .03f;
            if (FBtn(new Rect(rx, ry, fs, fs), "uav_gun", "GUN", true, sBtnBig)) gunHeld = Time.time;
            if (FBtn(new Rect(rx + fs + gap, ry, fs, fs), "uav_msl", Time.time < nextMissile ? "..." : "MSL " + missileAmmo, false, sBtn)) LaunchMissile();
            if (FBtn(new Rect(rx, ry + fs + gap, fs, fs), "uav_bmb", Time.time < nextBomb ? "..." : "BMB " + bombAmmo, false, sBtn)) DropBomb();
            if (FBtn(new Rect(rx + fs + gap, ry + fs + gap, fs, fs), "uav_scan", Time.time < nextScan ? "SCAN " + Mathf.CeilToInt(nextScan - Time.time) : "SCAN", false, sBtn)) Scan();

            // منظومة مؤشرات التصويب المستقلة
            {
                Color previousColor = GUI.color;
                float cx = W * .5f;
                float cy = H * .5f;

                // GUN: شعيرة الرشاش في مركز الشاشة
                if (!hasFrame)
                {
                    GUI.color = new Color(1f, 1f, 1f, .95f);
                    GUI.DrawTexture(new Rect(cx - 17, cy - 1, 11, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx + 6, cy - 1, 11, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx - 1, cy - 17, 2, 11), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx - 1, cy + 6, 2, 11), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx - 2, cy - 2, 4, 4), Texture2D.whiteTexture);
                    sTag.normal.textColor = Color.white;
                    GUI.Label(new Rect(cx + 20, cy + 10, 90, 22), "GUN", sTag);
                }

                // MSL و BMB: علامات مستقلة حول الهدف المقفول
                if (lockedTarget != null && !lockedTarget.IsDead &&
                    rig != null && rig.cam != null)
                {
                    Vector3 targetScreen = rig.cam.WorldToScreenPoint(
                        lockedTarget.transform.position + Vector3.up
                    );

                    if (targetScreen.z > 0f)
                    {
                        float tx = targetScreen.x;
                        float ty = H - targetScreen.y;
                        float size = Mathf.Clamp(300f / targetScreen.z * H / 540f, 18f, 54f);

                        // MSL: إطار أخضر لقفل الصاروخ
                        GUI.color = new Color(.1f, 1f, .25f, .95f);
                        Rect missileBox = new Rect(tx - size * .5f, ty - size * .5f, size, size);
                        GUI.DrawTexture(new Rect(missileBox.x, missileBox.y, size, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(missileBox.x, missileBox.yMax - 2, size, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(missileBox.x, missileBox.y, 2, size), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(missileBox.xMax - 2, missileBox.y, 2, size), Texture2D.whiteTexture);
                        sTag.normal.textColor = new Color(.2f, 1f, .3f);
                        GUI.Label(new Rect(tx + size * .5f + 4, ty - 24, 110, 22),
                            "MSL LOCK", sTag);

                        // BMB: إطار سماوي أكبر للقنبلة الموجهة
                        GUI.color = new Color(0f, .85f, 1f, .9f);
                        float outer = size + 18f;
                        Rect bombBox = new Rect(tx - outer * .5f, ty - outer * .5f, outer, outer);
                        GUI.DrawTexture(new Rect(bombBox.x, bombBox.y, 9, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.xMax - 9, bombBox.y, 9, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.x, bombBox.yMax - 2, 9, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.xMax - 9, bombBox.yMax - 2, 9, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.x, bombBox.y, 2, 9), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.xMax - 2, bombBox.y, 2, 9), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.x, bombBox.yMax - 9, 2, 9), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(bombBox.xMax - 2, bombBox.yMax - 9, 2, 9), Texture2D.whiteTexture);
                        sTag.normal.textColor = new Color(0f, .9f, 1f);
                        GUI.Label(new Rect(tx + outer * .5f + 4, ty + 2, 110, 22),
                            "BMB GUIDED", sTag);
                    }
                }

                GUI.color = previousColor;
            }

            // علامات الأعداء بعد المسح
            if (Time.time < scanUntil && rig != null && rig.cam != null)
            {
                for (int i = scanned.Count - 1; i >= 0; i--)
                {
                    var e = scanned[i];
                    if (e == null || e.IsDead) { scanned.RemoveAt(i); continue; }
                    Vector3 sp = rig.cam.WorldToScreenPoint(e.transform.position + Vector3.up * 1f);
                    if (sp.z <= 0f) continue;
                    float x = sp.x, y = H - sp.y, sz = Mathf.Clamp(260f / sp.z * H / 540f, 14f, 46f);
                    var r = new Rect(x - sz * .5f, y - sz * .5f, sz, sz);
                    var old = GUI.color; GUI.color = new Color(1f, .15f, .1f, .9f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - 2, r.width, 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.y, 2, r.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.xMax - 2, r.y, 2, r.height), Texture2D.whiteTexture);
                    GUI.color = old;
                    sTag.normal.textColor = new Color(1f, .3f, .2f);
                    GUI.Label(new Rect(r.xMax + 3, r.y - 2, 90, 22), Mathf.RoundToInt(sp.z) + "m", sTag);
                }
            }
            // وميض الصورة (تصوير)
            if (Time.time < flashUntil)
            {
                var old = GUI.color; GUI.color = new Color(1, 1, 1, (flashUntil - Time.time) * 3f);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = old;
            }
        }
    }
}
