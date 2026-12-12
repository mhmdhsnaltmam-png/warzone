using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    public enum EnemySkill { Rookie, Regular, Veteran }
    public enum EnemyState { Patrol, Investigate, Chase, Combat, Cover, Retreat, Search, Dead }

    /// عدو بذكاء اصطناعي: تجوّل، رؤية وسمع، مطاردة، إطلاق نار حقيقي، احتماء، تراجع، بحث، موت.
    public class EnemyAI : MonoBehaviour
    {
        static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        public const int EnemyLayer = 8;
        const int WorldMask = ~((1 << EnemyLayer) | (1 << 2));
        const int SightMask = ~(1 << EnemyLayer);
        const float MoveAcceleration = 8f;
        const float MoveDeceleration = 12f;
        const float EnemyCapsuleHeight = 1.8f;
        const float EnemyCapsuleRadius = .3f;
        const float EnemyGravity = -22f;
        const float GroundStickVelocity = -2f;
        static readonly float[] SteerAngles = { 0f, 40f, 80f, 120f };

        public static readonly List<EnemyAI> All = new List<EnemyAI>();
        public static int Kills;
        public static int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < All.Count; i++)
                    if (All[i] != null && All[i].health != null && !All[i].health.IsDead) n++;
                return n;
            }
        }

        public EnemySkill skill;
        public EnemyState state = EnemyState.Patrol;
        public bool IsDead { get { return state == EnemyState.Dead || (health != null && health.IsDead); } }
        float revealedUntil;
        public bool IsRevealedToPlayer => canSee || Time.time < revealedUntil;

        public void RevealFor(float seconds)
        {
            revealedUntil = Mathf.Max(revealedUntil, Time.time + Mathf.Max(0f, seconds));
        }

        Health health, playerHp;
        PlayerController pc;
        Transform pt, body, legL, legR, muzzle;
        Transform realEnemyRoot;
        Animator realEnemyAnimator;
        bool hasFireTrigger, hasHitTrigger, hasDeadTrigger;
        float observedHealth;
        Quaternion realEnemyBaseRotation;

        float sight, fov, fovDot, reaction, spread, damage, interval, walk, run, coverBias;
        float nextSee, perceptionInterval, seenSince = -1f, lastSeen = -99f, nextFire, reloadEnd, stateEnter, stateUntil;
        float strafeUntil, animT, retreatUntil, coverCooldown;
        float animationClock;
        int strafeDir = 1, avoidSign = 1, mag = 30;
        bool canSee, reloading, retreated, atCover, moving;
        // Cache obstacle steering briefly so each enemy does not issue up to seven
        // sphere casts on every rendered frame while walking.
        Vector3 steerInput, steerHeading;
        Vector3 desiredVelocity, moveVelocity;
        float currentMoveSpeed;
        CharacterController enemyController;
        float verticalVelocity;
        float nextSteerProbe;
        Vector3 target, lastKnown, coverPoint, searchPoint;

        // ---------------- إنشاء ----------------
        public void Setup(EnemySkill sk, PlayerController p, Health ph)
        {
            skill = sk; pc = p; pt = p.transform; playerHp = ph;
            float hp;
            switch (sk)
            {
                case EnemySkill.Rookie:  hp = 70f;  sight = 45f; fov = 100f; reaction = 1.2f; spread = 6f; damage = 6f;  interval = .55f; walk = 2.4f; run = 4.0f; coverBias = .2f; break;
                case EnemySkill.Veteran: hp = 130f; sight = 85f; fov = 130f; reaction = .35f; spread = 2f; damage = 10f; interval = .28f; walk = 3.2f; run = 5.4f; coverBias = .8f; break;
                default:                 hp = 100f; sight = 65f; fov = 110f; reaction = .7f;  spread = 4f; damage = 8f;  interval = .38f; walk = 2.8f; run = 4.7f; coverBias = .5f; break;
            }
            // Cache the horizontal field-of-view cosine once; perception runs for every enemy.
            fovDot = Mathf.Cos(fov * .5f * Mathf.Deg2Rad);
            health = gameObject.AddComponent<Health>();
            health.Init(hp, 0f);
            observedHealth = health.health;
            ConfigureMovementController();
            BuildModel();
            Gfx.SetLayer(gameObject, EnemyLayer);
            IgnoreOwnColliders();
            health.Changed += OnChanged;
            health.Died += OnDied;
            target = RandomRoadPoint();
            // Spread perception raycasts across frames instead of synchronizing every enemy.
            perceptionInterval = Random.Range(.18f, .26f);
            nextSee = Time.time + Random.value * perceptionInterval;
            All.Add(this);
        }

        // كبسولة الحركة لا يجب أن تصطدم بمجسمات الإصابة (الرأس/الجسم) التابعة للعدو نفسه.
        void IgnoreOwnColliders()
        {
            if (enemyController == null) return;
            Collider[] own = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < own.Length; i++)
                if (own[i] != null && own[i] != enemyController)
                    Physics.IgnoreCollision(enemyController, own[i], true);
        }

        void ConfigureMovementController()
        {
            enemyController = GetComponent<CharacterController>();
            if (enemyController == null)
                enemyController = gameObject.AddComponent<CharacterController>();
            enemyController.radius = EnemyCapsuleRadius;
            enemyController.height = EnemyCapsuleHeight;
            enemyController.center = Vector3.up * (EnemyCapsuleHeight * .5f);
            enemyController.stepOffset = .35f;
            enemyController.slopeLimit = 50f;
            enemyController.skinWidth = .08f;
            enemyController.minMoveDistance = 0f;
            enemyController.detectCollisions = true;
        }

        void OnDestroy()
        {
            if (health != null)
            {
                health.Changed -= OnChanged;
                health.Died -= OnDied;
            }
            All.Remove(this);
        }

        Transform Pivot(string n, Vector3 lp)
        {
            var t = new GameObject(n).transform;
            t.SetParent(body, false); t.localPosition = lp;
            return t;
        }

        void BuildModel()
        {
            body = new GameObject("Body").transform; body.SetParent(transform, false);
            Color cloth = skill == EnemySkill.Rookie ? new Color(.36f, .38f, .22f) : skill == EnemySkill.Regular ? new Color(.45f, .36f, .24f) : new Color(.2f, .2f, .26f);
            Color vest = new Color(.15f, .17f, .14f), skin = new Color(.85f, .68f, .52f), dark = new Color(.08f, .08f, .08f);

            legL = Pivot("LegL", new Vector3(-.12f, .85f, 0)); legR = Pivot("LegR", new Vector3(.12f, .85f, 0));
            Gfx.Prim(PrimitiveType.Cube, legL, new Vector3(0, -.4f, 0), new Vector3(.17f, .8f, .2f), cloth, true);
            Gfx.Prim(PrimitiveType.Cube, legR, new Vector3(0, -.4f, 0), new Vector3(.17f, .8f, .2f), cloth, true);
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(0, 1.15f, 0), new Vector3(.5f, .6f, .28f), vest, true);
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(-.33f, 1.15f, .05f), new Vector3(.12f, .5f, .14f), cloth, false);
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(.3f, 1.2f, .22f), new Vector3(.12f, .12f, .4f), cloth, false);
            var head = Gfx.Prim(PrimitiveType.Sphere, body, new Vector3(0, 1.6f, 0), Vector3.one * .26f, skin, true);
            head.name = "Head";
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(0, 1.72f, 0), new Vector3(.3f, .12f, .3f), dark, false);
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(0, 1.15f, -.22f), new Vector3(.38f, .5f, .2f), vest, false);
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(.2f, 1.12f, .4f), new Vector3(.06f, .08f, .7f), dark, false);
            var m = new GameObject("Muzzle").transform; m.SetParent(body, false);
            m.localPosition = new Vector3(.2f, 1.14f, .78f);
            muzzle = m;

            // استبدال العرض البدائي بنموذج عدو ثلاثي الأبعاد؛ تبقى مصادمات الرأس والجسم الأصلية للقتال.
            Renderer[] fallbackRenderers = body.GetComponentsInChildren<Renderer>();
            GameObject realEnemy = Phase1CharacterFactory.Attach(
                "EnemySoldier", body, 1.8f, out realEnemyAnimator
            );
            // لا نُخفي نموذج العدو الإجرائي لصالح GLB ثابت بلا هيكل عظمي.
            // لا نستبدله إلا بعد نجاح استيراد Humanoid مع SkinnedMeshRenderer صالح.
            if (realEnemy != null)
            {
                // Never hide the procedural soldier until the imported character is proven renderable.
                // A non-null prefab can still contain a missing/invalid skin or a non-Humanoid rig.
                SkinnedMeshRenderer[] importedSkins =
                    realEnemy.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                bool hasValidSkin = false;
                for (int i = 0; i < importedSkins.Length; i++)
                {
                    SkinnedMeshRenderer skinRenderer = importedSkins[i];
                    if (skinRenderer != null && skinRenderer.sharedMesh != null &&
                        skinRenderer.sharedMesh.vertexCount > 0 && skinRenderer.sharedMaterials.Length > 0)
                    {
                        hasValidSkin = true;
                        break;
                    }
                }
                bool hasValidHumanoid = realEnemyAnimator != null &&
                    realEnemyAnimator.avatar != null &&
                    realEnemyAnimator.avatar.isValid && realEnemyAnimator.avatar.isHuman;
                bool realEnemyHasValidHumanoidSkin = hasValidSkin && hasValidHumanoid;

                if (realEnemyHasValidHumanoidSkin)
                {
                    // The parent controller marks all character colliders as non-ground surfaces
                    // for CharGroundSnap, while also providing a stable body hit volume.
                    realEnemyRoot = realEnemy.transform;
                    for (int i = 0; i < importedSkins.Length; i++)
                        if (importedSkins[i] != null)
                            importedSkins[i].enabled = true;
                    foreach (AnimatorControllerParameter parameter in realEnemyAnimator.parameters)
                    {
                        if (parameter.type != AnimatorControllerParameterType.Trigger) continue;
                        if (parameter.name == "Fire") hasFireTrigger = true;
                        else if (parameter.name == "Hit") hasHitTrigger = true;
                        else if (parameter.name == "Dead") hasDeadTrigger = true;
                    }
                    realEnemyBaseRotation = realEnemyRoot.localRotation;
                    for (int i = 0; i < fallbackRenderers.Length; i++)
                        if (fallbackRenderers[i] != null)
                            fallbackRenderers[i].enabled = false;
                    Debug.Log("[EnemyAI] ENEMY_REAL_MODEL_OK skinned=" + importedSkins.Length);
                }
                else
                {
                    realEnemy.SetActive(false);
                    realEnemyAnimator = null;
                    realEnemyRoot = null;
                    Debug.LogWarning("[EnemyAI] ENEMY_REAL_MODEL_REJECTED; keeping visible procedural fallback");
                }
            }
        }

        // ---------------- أدوات ----------------
        public static Vector3 RandomRoadPoint()
        {
            float line = Random.Range(-4, 4) * 60f + 30f;
            float along = Random.Range(-200f, 200f);
            return Random.value < .5f ? new Vector3(line, 0, along) : new Vector3(along, 0, line);
        }

        /// صوت إطلاق نار: يجذب الأعداء غير المنشغلين
        public static void NotifyGunshot(Vector3 pos, float radius)
        {
            // Calculate the hearing radius once, not once per enemy for every shot.
            float radiusSq = radius * radius;
            for (int i = 0; i < All.Count; i++)
            {
                var e = All[i];
                if (e == null || e.health == null || e.health.IsDead) continue;
                if (e.state != EnemyState.Patrol && e.state != EnemyState.Search) continue;
                if ((e.transform.position - pos).sqrMagnitude > radiusSq) continue;
                e.lastKnown = pos + new Vector3(Random.Range(-8f, 8f), 0, Random.Range(-8f, 8f));
                e.SetState(EnemyState.Investigate);
            }
        }

        void SetState(EnemyState s) { state = s; stateEnter = Time.time; atCover = false; }

        void Face(Vector3 dir)
        {
            dir.y = 0;
            if (dir.sqrMagnitude < .0001f) return;
            var look = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }

        Vector3 Steer(Vector3 dir, float speed, float dt)
        {
            float step = speed * dt;
            // Reuse a recent clear heading when the desired direction barely changed.
            // A sharp turn or a short timeout forces a fresh obstacle query.
            float now = Time.time;
            if (now < nextSteerProbe && steerInput.sqrMagnitude > .01f &&
                Vector3.Dot(steerInput, dir) > .9063f)
                return steerHeading * speed;

            Vector3 o = transform.position + Vector3.up * .8f;
            float probe = step + .9f;
            for (int i = 0; i < SteerAngles.Length; i++)
                for (int s = 0; s < 2; s++)
                {
                    if (i == 0 && s == 1) continue;
                    float a = SteerAngles[i] * (s == 0 ? avoidSign : -avoidSign);
                    Vector3 d = Quaternion.Euler(0, a, 0) * dir;
                    if (!Physics.SphereCast(o, .3f, d, out RaycastHit _, probe, WorldMask, QueryTriggerInteraction.Ignore))
                    {
                        steerInput = dir;
                        steerHeading = d;
                        nextSteerProbe = now + Random.Range(.10f, .16f);
                        return d * speed;
                    }
                }
            avoidSign = -avoidSign;
            steerInput = dir;
            steerHeading = Vector3.zero;
            nextSteerProbe = now + .06f;
            return Vector3.zero;
        }

        bool GoTo(Vector3 p, float speed, float dt)
        {
            Vector3 to = p - transform.position; to.y = 0;
            float distSq = to.sqrMagnitude;
            // Most arrivals are close; avoid a square root for the arrival test.
            if (distSq < 3.24f) return true;
            float invDist = 1f / Mathf.Sqrt(distSq);
            desiredVelocity = Steer(to * invDist, speed, dt);
            return false;
        }

        // ---------------- الإدراك ----------------
        void Perceive(float now)
        {
            bool see = false;
            if (!playerHp.IsDead && !playerHp.Invulnerable)
            {
                Vector3 eye = transform.position + Vector3.up * 1.6f;
                Vector3 chest = pt.position + Vector3.up * (pc.EyeHeight * .6f);
                Vector3 to = chest - eye;
                float distanceSq = to.sqrMagnitude;
                float stealth = pc.stance == Stance.Prone ? .5f : pc.stance == Stance.Crouch ? .7f : 1f;
                float maxSight = sight * stealth;

                // Reject out-of-range targets before calculating a square root or doing FOV work.
                if (distanceSq < maxSight * maxSight && distanceSq > .01f)
                {
                    float d = Mathf.Sqrt(distanceSq);
                    bool engaged = state == EnemyState.Combat || state == EnemyState.Chase || state == EnemyState.Cover;
                    Vector3 flatTo = new Vector3(to.x, 0f, to.z);
                    float flatLengthSq = flatTo.sqrMagnitude;
                    float forwardDot = Vector3.Dot(transform.forward, flatTo);
                    // The close-range and FOV tests use squared distances; no extra square root or acos.
                    bool closeRange = distanceSq < 49f;
                    bool insideFov = flatLengthSq > .0001f && forwardDot > 0f &&
                        forwardDot * forwardDot > fovDot * fovDot * flatLengthSq;
                    bool inFov = engaged || closeRange || insideFov;

                    if (inFov && Physics.Raycast(eye, to / d, out RaycastHit hit, d + .5f, SightMask, QueryTriggerInteraction.Ignore))
                    {
                        Transform hitTransform = hit.collider != null ? hit.collider.transform : null;
                        // The player root is cached in Setup; avoid a component-hierarchy lookup on every sight ray.
                        see = hitTransform == pt || (hitTransform != null && hitTransform.IsChildOf(pt));
                    }
                }
            }
            if (see && !canSee) seenSince = now;
            canSee = see;
            if (see)
            {
                lastKnown = pt.position; lastSeen = now;
                if (state == EnemyState.Patrol || state == EnemyState.Investigate || state == EnemyState.Search || state == EnemyState.Chase)
                    SetState(EnemyState.Combat);
            }
            else if (playerHp.IsDead && state != EnemyState.Patrol && state != EnemyState.Dead)
            {
                SetState(EnemyState.Patrol); target = RandomRoadPoint();
            }
        }

        // ---------------- الحلقة الرئيسية ----------------
        void Update()
        {
            if (state == EnemyState.Dead || health == null || health.IsDead || pt == null) return;
            float dt = Time.deltaTime, now = Time.time;
            desiredVelocity = Vector3.zero;
            if (now >= nextSee)
            {
                nextSee = now + perceptionInterval;
                Perceive(now);
            }
            if (reloading && now >= reloadEnd) { reloading = false; mag = 30; }

            switch (state)
            {
                case EnemyState.Patrol:
                    if (now < stateUntil) break;
                    if (GoTo(target, walk, dt) || now - stateEnter > 25f)
                    {
                        stateUntil = now + Random.Range(1f, 3f);
                        target = RandomRoadPoint(); stateEnter = now + 3f;
                    }
                    break;

                case EnemyState.Investigate:
                    if (GoTo(lastKnown, run, dt) || now - stateEnter > 15f)
                    { searchPoint = lastKnown; stateUntil = now + 7f; SetState(EnemyState.Search); }
                    break;

                case EnemyState.Search:
                    if (now > stateUntil) { target = RandomRoadPoint(); SetState(EnemyState.Patrol); break; }
                    if (GoTo(searchPoint, walk, dt))
                        searchPoint = lastKnown + new Vector3(Random.Range(-12f, 12f), 0, Random.Range(-12f, 12f));
                    break;

                case EnemyState.Chase:
                    if (GoTo(lastKnown, run, dt) || now - lastSeen > 12f)
                    { searchPoint = lastKnown; stateUntil = now + 8f; SetState(EnemyState.Search); }
                    break;

                case EnemyState.Combat: DoCombat(now, dt); break;

                case EnemyState.Cover:
                    if (!atCover)
                    {
                        if (GoTo(coverPoint, run, dt) || now - stateEnter > 8f) { atCover = true; stateUntil = now + Random.Range(1.5f, 3f); }
                    }
                    else
                    {
                        if (mag <= 0 && !reloading) StartReload(now);
                        if (now >= stateUntil) SetState(canSee ? EnemyState.Combat : EnemyState.Chase);
                    }
                    break;

                case EnemyState.Retreat:
                    {
                        Vector3 away = transform.position - pt.position; away.y = 0;
                        if (away.sqrMagnitude < .01f) away = transform.forward;
                        GoTo(transform.position + away.normalized * 15f, run, dt);
                        if (now >= retreatUntil)
                        {
                            health.Heal(health.maxHealth * .3f);   // ضمادة
                            if (FindCover()) { SetState(EnemyState.Cover); atCover = false; }
                            else { searchPoint = lastKnown; stateUntil = now + 6f; SetState(EnemyState.Search); }
                        }
                    }
                    break;
            }
            ApplyMovement(dt);
            // Keep nearby combat animation at full frame rate. Distant soldiers
            // update their procedural pose less often to reduce per-frame transform work.
            animationClock += dt;
            float distanceSq = (transform.position - pt.position).sqrMagnitude;
            float animationInterval = distanceSq > 80f * 80f ? .08f :
                distanceSq > 40f * 40f ? .04f : 0f;
            if (animationInterval <= 0f || animationClock >= animationInterval)
            {
                Animate(animationClock);
                animationClock = 0f;
            }
        }

        void DoCombat(float now, float dt)
        {
            if (!canSee)
            {
                if (now - lastSeen > .8f) SetState(EnemyState.Chase);
                return;
            }
            Vector3 toP = pt.position - transform.position; toP.y = 0;
            float distSq = toP.sqrMagnitude;
            if (distSq < .0001f) return;
            float invDist = 1f / Mathf.Sqrt(distSq);
            float d = distSq * invDist;
            Vector3 toward = toP * invDist;
            Face(toP);

            if (now >= strafeUntil) { strafeDir = Random.value < .5f ? -1 : 1; strafeUntil = now + Random.Range(1f, 2.5f); }
            // Reuse one normalized direction for strafe and range correction.
            Vector3 right = Vector3.Cross(Vector3.up, toward);
            Vector3 wish = right * strafeDir * .6f;
            float pref = skill == EnemySkill.Rookie ? 22f : 28f;
            if (d > pref + 8f) wish += toward;
            else if (d < pref - 12f) wish -= toward;
            if (wish.sqrMagnitude > .01f)
            {
                desiredVelocity = Steer(wish.normalized, walk * .7f, dt);
            }

            if (reloading) return;
            if (mag <= 0)
            {
                StartReload(now);
                if (Random.value < coverBias && FindCover()) SetState(EnemyState.Cover);
                return;
            }
            if (now - seenSince >= reaction && now >= nextFire) Shoot(d);
        }

        void ApplyMovement(float dt)
        {
            if (enemyController == null || !enemyController.enabled || dt <= 0f)
            {
                currentMoveSpeed = 0f;
                moving = false;
                return;
            }

            float acceleration = desiredVelocity.sqrMagnitude > .001f
                ? MoveAcceleration : MoveDeceleration;
            moveVelocity = Vector3.MoveTowards(moveVelocity, desiredVelocity, acceleration * dt);

            if (enemyController.isGrounded && verticalVelocity < 0f)
                verticalVelocity = GroundStickVelocity;
            else
                verticalVelocity += EnemyGravity * dt;

            Vector3 previousPosition = transform.position;
            CollisionFlags collisionFlags = enemyController.Move(
                (moveVelocity + Vector3.up * verticalVelocity) * dt);
            if ((collisionFlags & CollisionFlags.Below) != 0)
                verticalVelocity = GroundStickVelocity;

            Vector3 actualMovement = transform.position - previousPosition;
            actualMovement.y = 0f;
            currentMoveSpeed = actualMovement.magnitude / dt;
            moving = currentMoveSpeed > .05f;
            if (moving && state != EnemyState.Combat) Face(actualMovement);
        }

        void PlayEnemyTrigger(string trigger, bool available)
        {
            if (realEnemyAnimator != null && realEnemyAnimator.isActiveAndEnabled && available)
                realEnemyAnimator.SetTrigger(trigger);
        }

        void StartReload(float now) { reloading = true; reloadEnd = now + 2.2f; Sfx.Play("mag_out", transform.position, .5f); }

        bool FindCover()
        {
            if (pt == null) return false;
            Vector3 chest = pt.position + Vector3.up * 1.1f;
            Vector3 me = transform.position + Vector3.up * .8f;
            Vector3 best = Vector3.zero; float bestD = 1e9f;
            for (int i = 0; i < 14; i++)
            {
                float r = Random.Range(5f, 16f);
                Vector3 c = transform.position + Quaternion.Euler(0, Random.value * 360f, 0) * Vector3.forward * r;
                c.y = 0;
                if (Physics.CheckSphere(c + Vector3.up * .8f, .4f, WorldMask, QueryTriggerInteraction.Ignore)) continue;
                Vector3 from = c + Vector3.up * 1.2f;
                Vector3 dir = chest - from;
                float dirSq = dir.sqrMagnitude;
                if (dirSq < .0001f) continue;
                float dirInv = 1f / Mathf.Sqrt(dirSq);
                if (!Physics.Raycast(from, dir * dirInv, dirSq * dirInv,
                    WorldMask, QueryTriggerInteraction.Ignore)) continue;

                Vector3 md = c + Vector3.up * .8f - me;
                float mdSq = md.sqrMagnitude;
                if (mdSq > .0001f)
                {
                    float mdInv = 1f / Mathf.Sqrt(mdSq);
                    if (Physics.Raycast(me, md * mdInv, mdSq * mdInv,
                        WorldMask, QueryTriggerInteraction.Ignore)) continue;
                }
                if (r < bestD) { bestD = r; best = c; }
            }
            if (bestD > 1e8f) return false;
            coverPoint = best;
            return true;
        }

        void Shoot(float d)
        {
            PlayEnemyTrigger("Fire", hasFireTrigger);
            mag--; nextFire = Time.time + interval * Random.Range(.9f, 1.5f);
            Vector3 o = muzzle.position;
            Vector3 tgt = pt.position + Vector3.up * (pc.EyeHeight * .6f);
            Vector3 dir = (tgt - o).normalized;
            float s = spread * (1f + d / 50f) * (pc.IsMoving ? 1.3f : 1f);
            dir = Quaternion.Euler(Random.Range(-s, s), Random.Range(-s, s), 0) * dir;
            Vector3 end = o + dir * 120f;
            if (Physics.Raycast(o, dir, out RaycastHit hit, 120f, SightMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var h = hit.collider.GetComponentInParent<Health>();
                if (h != null && h == playerHp && !playerHp.Invulnerable)
                {
                    h.Damage(damage * Mathf.Lerp(1f, .6f, Mathf.Clamp01(hit.distance / 100f)), gameObject);
                    CameraRig.Shake(.2f);
                }
                else Fx.Impact(hit.point, hit.normal, false);
            }
            Fx.Tracer(o, end);
            if (d < 45f) Fx.Muzzle(muzzle);
            Sfx.Play("shot_rifle", o, .8f, Random.Range(.9f, 1.1f));
        }

        // ---------------- أحداث الصحة ----------------
        void OnChanged(Health h)
        {
            if (h.health < observedHealth)
                PlayEnemyTrigger("Hit", hasHitTrigger);
            observedHealth = h.health;
            if (h.IsDead || state == EnemyState.Dead) return;
            float now = Time.time;
            if (state == EnemyState.Patrol || state == EnemyState.Investigate || state == EnemyState.Search)
            {
                lastKnown = pt.position; lastSeen = now; SetState(EnemyState.Chase);
            }
            else if (state == EnemyState.Combat && now > coverCooldown && Random.value < coverBias)
            {
                coverCooldown = now + 6f;
                if (FindCover()) SetState(EnemyState.Cover);
            }
            if (!retreated && h.health < h.maxHealth * .3f && state != EnemyState.Retreat)
            {
                retreated = true; retreatUntil = now + 5f; SetState(EnemyState.Retreat);
            }
        }

        void OnDied(Health h, GameObject src)
        {
            // الجثة لا تبقى حاجزاً صلباً أمام اللاعب.
            if (enemyController != null) enemyController.enabled = false;
            SetState(EnemyState.Dead);
            Kills++;
            StartCoroutine(DieRoutine());
        }

        IEnumerator DieRoutine()
        {
            Gfx.SetLayer(gameObject, 2);   // لا يحجب الرصاص بعد الموت

            // Use the imported full-body defeat animation when its dedicated state exists.
            // The controller holds the Dead state at its final frame; the procedural fall
            // remains the safe fallback for characters without a valid rig/controller.
            if (realEnemyAnimator != null && realEnemyAnimator.isActiveAndEnabled && hasDeadTrigger)
            {
                PlayEnemyTrigger("Dead", true);
                yield return new WaitForSeconds(12f);
                Destroy(gameObject);
                yield break;
            }

            Quaternion from = body.localRotation;
            int k = Random.Range(0, 3);
            Quaternion to = k == 0 ? Quaternion.Euler(-90, 0, 0) : k == 1 ? Quaternion.Euler(90, 0, 0) : Quaternion.Euler(0, 0, 90);
            for (float t = 0; t < .45f; t += Time.deltaTime)
            {
                body.localRotation = Quaternion.Slerp(from, to, t / .45f);
                body.localPosition = new Vector3(0, .14f * (t / .45f), 0);
                yield return null;
            }
            body.localRotation = to; body.localPosition = new Vector3(0, .14f, 0);
            yield return new WaitForSeconds(12f);
            Destroy(gameObject);
        }

        void Animate(float dt)
        {
            bool runningState = state == EnemyState.Chase ||
                state == EnemyState.Retreat || state == EnemyState.Investigate;
            float animationReferenceSpeed = state == EnemyState.Combat
                ? walk * .7f
                : runningState ? run : walk;
            float sp = moving
                ? Mathf.Clamp01(currentMoveSpeed / Mathf.Max(.01f, animationReferenceSpeed))
                : 0f;
            if (realEnemyAnimator != null)
            {
                realEnemyAnimator.SetFloat(MoveSpeedHash, sp * (runningState ? 1f : .55f), .12f, dt);
                float enemyAnimTarget = moving ? Mathf.Clamp(sp, .65f, 1.25f) : 1f;
                realEnemyAnimator.speed = Mathf.Lerp(realEnemyAnimator.speed, enemyAnimTarget, 1f - Mathf.Exp(-8f * dt));
            }
            animT += dt * (runningState ? 10f : 6f) * sp;
            float sw = Mathf.Sin(animT) * 30f * sp;
            legL.localRotation = Quaternion.Euler(sw, 0, 0);
            legR.localRotation = Quaternion.Euler(-sw, 0, 0);
            if (realEnemyRoot != null)
            {
                float sway = sp > 0f ? Mathf.Sin(animT) * 2.2f : 0f;
                realEnemyRoot.localRotation = realEnemyBaseRotation *
                    Quaternion.Euler(0f, 0f, sway);
            }
            moving = false;
        }
    }

    /// يوزّع الأعداء على الطرق ويطلق موجة جديدة بعد القضاء على الجميع.
    public class EnemyDirector : MonoBehaviour
    {
        Transform root; PlayerController pc; Health playerHp;
        int baseCount, wave = 1; float emptyAt = -1f;

        public static int ConfiguredCount => Mathf.Clamp(PlayerPrefs.GetInt("enemies", 10), 1, 40);
        public static int Wave = 1;

        public void Init(Transform r, PlayerController p, Health hp)
        {
            root = r; pc = p; playerHp = hp;
            EnemyAI.All.Clear(); EnemyAI.Kills = 0;
            baseCount = ConfiguredCount; Wave = 1;
            SpawnWave(baseCount);
        }

        void Update()
        {
            if (pc == null) return;
            if (EnemyAI.AliveCount == 0)
            {
                if (emptyAt < 0f) emptyAt = Time.time;
                else if (Time.time - emptyAt > 6f)
                {
                    wave++; Wave = wave; emptyAt = -1f;
                    SpawnWave(Mathf.Min(40, ConfiguredCount + (wave - 1) * 2));
                }
            }
            else emptyAt = -1f;
        }

        bool FindEncounterPoint(Vector3 center, List<Vector3> taken, out Vector3 point)
        {
            const float minDistance = 26f;
            const float maxDistance = 42f;
            const float crowdRadiusSqr = 8f * 8f;
            int worldMask = ~((1 << EnemyAI.EnemyLayer) | (1 << 2));

            // First pass: randomized positions keep encounters from appearing in a ring.
            for (int attempt = 0; attempt < 80; attempt++)
            {
                float angle = Random.Range(0f, 360f);
                float distance = Random.Range(minDistance, maxDistance);
                Vector3 candidate = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                candidate.x = Mathf.Clamp(candidate.x, -215f, 215f);
                candidate.z = Mathf.Clamp(candidate.z, -215f, 215f);
                candidate.y = IslandTerrainStreamer.SampleHeight(candidate.x, candidate.z);

                if (!IsEncounterPointClear(candidate, center, taken, worldMask, crowdRadiusSqr))
                    continue;

                point = candidate;
                return true;
            }

            // Second pass: deterministic alternatives. Never force-spawn inside a wall
            // just because random sampling failed (for example, in a dense building block).
            for (int ring = 0; ring < 3; ring++)
            {
                float distance = minDistance + ring * 8f;
                for (int slice = 0; slice < 16; slice++)
                {
                    float angle = slice * 22.5f + ring * 11.25f;
                    Vector3 candidate = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                    candidate.x = Mathf.Clamp(candidate.x, -215f, 215f);
                    candidate.z = Mathf.Clamp(candidate.z, -215f, 215f);
                    candidate.y = IslandTerrainStreamer.SampleHeight(candidate.x, candidate.z);

                    if (!IsEncounterPointClear(candidate, center, taken, worldMask, crowdRadiusSqr))
                        continue;

                    point = candidate;
                    return true;
                }
            }

            point = Vector3.zero;
            return false;
        }

        static bool IsEncounterPointClear(Vector3 candidate, Vector3 center,
            List<Vector3> taken, int worldMask, float crowdRadiusSqr)
        {
            if ((candidate - center).sqrMagnitude < 22f * 22f)
                return false;

            if (Physics.CheckSphere(candidate + Vector3.up * .9f, .65f,
                worldMask, QueryTriggerInteraction.Ignore))
                return false;

            for (int i = 0; i < taken.Count; i++)
                if ((taken[i] - candidate).sqrMagnitude < crowdRadiusSqr)
                    return false;

            return true;
        }

        void SpawnWave(int n)
        {
            var taken = new List<Vector3>();
            for (int i = 0; i < n; i++)
            {
                if (!FindEncounterPoint(pc.transform.position, taken, out Vector3 p))
                {
                    Debug.LogWarning("[EnemyDirector] No clear spawn point found; skipped enemy " + i);
                    continue;
                }
                taken.Add(p);
                float r = Random.value;
                var skill = r < .5f ? EnemySkill.Rookie : r < .85f ? EnemySkill.Regular : EnemySkill.Veteran;
                var go = new GameObject("Enemy");
                go.transform.SetParent(root);
                go.transform.position = p;
                go.transform.rotation = Quaternion.Euler(0, Random.value * 360f, 0);
                go.AddComponent<EnemyAI>().Setup(skill, pc, playerHp);
            }
        }
    }
}
