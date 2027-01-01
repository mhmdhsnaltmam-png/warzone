using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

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
        const float EnemyCapsuleHeight = Phase1CharacterFactory.StandingHeight;
        const float EnemyCapsuleRadius = .3f;
        const float EnemyGravity = -22f;
        GroundContactFx contacts;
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

        internal void JamFire(float seconds)
        {
            nextFire = Mathf.Max(nextFire,Time.time+seconds);
        }

        public void RevealFor(float seconds)
        {
            revealedUntil = Mathf.Max(revealedUntil, Time.time + Mathf.Max(0f, seconds));
        }

        Health health, playerHp;
        bool remoteCoopTarget;
        float coopEyeHeight;
        bool coopTargetMoving;
        Stance coopTargetStance;
        Action<float> coopDamage;
        internal float BotHealth => health ? health.health : 0f;
        internal float BotMaxHealth => health ? health.maxHealth : 1f;
        internal float BotMotion => currentMoveSpeed;
        internal Health BotHealthComponent => health;

        internal void SetCoopTarget(Transform targetPlayer, Health targetHealth, float eyeHeight, Stance stance,
            bool movingTarget, bool remote, Action<float> damageReceiver)
        {
            if (targetPlayer == null || targetHealth == null) return;
            if (pt != targetPlayer)
            {
                canSee = false; seenSince = -1f; nextSee = 0f;
            }
            pt = targetPlayer; playerHp = targetHealth; remoteCoopTarget = remote;
            coopEyeHeight = eyeHeight; coopTargetStance = stance; coopTargetMoving = movingTarget;
            coopDamage = damageReceiver;
        }

        internal void ApplyBotReplica(float hp, float maxHp, EnemyState pose, float motion, float dt)
        {
            if (health == null) return;
            if (health.health > hp && hp > 0f) PlayEnemyTrigger("Hit", hasHitTrigger);
            health.maxHealth = maxHp;
            health.health = hp;
            if (pose == EnemyState.Dead && state != EnemyState.Dead)
            {
                state = pose;
                if (enemyController) enemyController.enabled = false;
                if (hasDeadTrigger) PlayEnemyTrigger("Dead", true);
                else if (body) body.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Gfx.SetLayer(gameObject, 2);
            }
            else if (pose != EnemyState.Dead) state = pose;
            if (state != EnemyState.Dead)
            {
                currentMoveSpeed = motion;
                moving = motion > .05f;
                Animate(dt);
            }
        }

        float TargetEyeHeight => remoteCoopTarget ? coopEyeHeight : pc.EyeHeight;
        Stance TargetStance => remoteCoopTarget ? coopTargetStance : pc.stance;
        bool TargetMoving => remoteCoopTarget ? coopTargetMoving : pc.IsMoving;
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
                case EnemySkill.Rookie:  hp = 70f;  sight = 45f; fov = 100f; reaction = 1.2f; spread = 6f; damage = 2f;  interval = .55f; walk = 2.4f; run = 4.0f; coverBias = .2f; break;
                case EnemySkill.Veteran: hp = 130f; sight = 85f; fov = 130f; reaction = .35f; spread = 2f; damage = 4f;  interval = .28f; walk = 3.2f; run = 5.4f; coverBias = .8f; break;
                default:                 hp = 100f; sight = 65f; fov = 110f; reaction = .7f;  spread = 4f; damage = 3f;  interval = .38f; walk = 2.8f; run = 4.7f; coverBias = .5f; break;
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
            target = PatrolPoint(transform.position);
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
            legL = Pivot("LegL", new Vector3(-.12f, .85f, 0)); legR = Pivot("LegR", new Vector3(.12f, .85f, 0));
            var head = Pivot("Head", Vector3.up * 1.6f);
            head.gameObject.AddComponent<SphereCollider>().radius = .13f;
            var m = new GameObject("Muzzle").transform; m.SetParent(body, false);
            m.localPosition = new Vector3(.2f, 1.14f, .78f);
            muzzle = m;

            GameObject realEnemy = Phase1CharacterFactory.Attach(
                "EnemySoldier", body, Phase1CharacterFactory.StandingHeight, out realEnemyAnimator
            );
            if (realEnemy != null)
            {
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
                    Debug.Log("[EnemyAI] ENEMY_REAL_MODEL_OK skinned=" + importedSkins.Length);
                }
                else
                {
                    realEnemy.SetActive(false);
                    realEnemyAnimator = null;
                    realEnemyRoot = null;
                    Debug.LogWarning("[EnemyAI] ENEMY_REAL_MODEL_REJECTED; using imported static soldier");
                }
            }
            if (realEnemyRoot == null)
                GlbLoader.Spawn("Enemy_Soldier", Phase1CharacterFactory.StandingHeight, body, body.position, body.eulerAngles.y, false, true);
        }

        // ---------------- أدوات ----------------
        public static Vector3 RandomRoadPoint() => PatrolPoint(Vector3.zero);

        static Vector3 PatrolPoint(Vector3 origin)
        {
            Vector2 p=new Vector2(origin.x,origin.z);
            float best=float.PositiveInfinity;
            Vector2 goal=p;
            foreach(var segment in HeadlandRoutes.Roads)
            {
                var a=new Vector2(segment.x,segment.y);
                var axis=new Vector2(segment.z,segment.w)-a;
                float t=Mathf.Clamp01(Vector2.Dot(p-a,axis)/axis.sqrMagnitude);
                float cost=(p-a-axis*t).sqrMagnitude;
                if(cost>best) continue;
                float score=cost+Random.Range(0f,225f);
                if(score>=best) continue;
                best=score;
                float step=Random.Range(19f,48f)/axis.magnitude;
                float dest=t+(Random.value<.5f ? step : -step);
                if(dest<=0 || dest>=1) dest=t+(t<.5f ? step : -step);
                goal=a+axis*Mathf.Clamp01(dest);
            }
            return new Vector3(goal.x,IslandTerrainStreamer.MeshHeight(goal.x,goal.y),goal.y);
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
            if (!playerHp.IsDead)
            {
                Vector3 eye = transform.position + Vector3.up * 1.6f;
                Vector3 chest = pt.position + Vector3.up * (TargetEyeHeight * .6f);
                Vector3 to = chest - eye;
                float distanceSq = to.sqrMagnitude;
                float stealth = TargetStance == Stance.Prone ? .5f : TargetStance == Stance.Crouch ? .7f : 1f;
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
                SetState(EnemyState.Patrol); target = PatrolPoint(transform.position);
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
            if (reloading && now >= reloadEnd) { reloading = false; mag = 30; Sfx.Play("aks_in", transform.position, .45f, 1f, 1f); }

            switch (state)
            {
                case EnemyState.Patrol:
                    if (now < stateUntil) break;
                    if (GoTo(target, walk, dt) || now - stateEnter > 25f)
                    {
                        stateUntil = now + Random.Range(1f, 3f);
                        target = PatrolPoint(transform.position); stateEnter = now + 3f;
                    }
                    break;

                case EnemyState.Investigate:
                    if (GoTo(lastKnown, run, dt) || now - stateEnter > 15f)
                    { searchPoint = lastKnown; stateUntil = now + 7f; SetState(EnemyState.Search); }
                    break;

                case EnemyState.Search:
                    if (now > stateUntil) { target = PatrolPoint(transform.position); SetState(EnemyState.Patrol); break; }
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

            contacts.Sample(transform.position,transform.right,!enemyController.isGrounded,false,true);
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

        void StartReload(float now) { reloading = true; reloadEnd = now + 2.2f; Sfx.Play("aks_out", transform.position, .5f); }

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
            Vector3 tgt = pt.position + Vector3.up * (TargetEyeHeight * .6f);
            Vector3 dir = (tgt - o).normalized;
            float s = spread * (1f + d / 50f) * (TargetMoving ? 1.3f : 1f);
            dir = Quaternion.Euler(Random.Range(-s, s), Random.Range(-s, s), 0) * dir;
            Vector3 end = o + dir * 120f;
            if (Physics.Raycast(o, dir, out RaycastHit hit, 120f, SightMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var h = hit.collider.GetComponentInParent<Health>();
                if (h != null && h == playerHp)
                {
                    float amount = damage * Mathf.Lerp(1f, .6f, Mathf.Clamp01(hit.distance / 100f));
                    if (remoteCoopTarget) coopDamage?.Invoke(amount);
                    else { h.Damage(amount, gameObject); CameraRig.Shake(.2f); }
                }
                else Fx.Impact(hit.point, hit.normal, false);
            }
            Fx.Tracer(o, end);
            Fx.BulletPass(o, end);
            if (d < 45f) Fx.Muzzle(muzzle);
            Sfx.Play("shot_rifle", o, .8f, Random.Range(.9f, 1.1f));
        }

        // ---------------- أحداث الصحة ----------------
        void OnChanged(Health h)
        {
            if (h.health < observedHealth)
                PlayEnemyTrigger("Hit", hasHitTrigger);
            observedHealth = h.health;
            if (h.IsDead || state == EnemyState.Dead || pt == null) return;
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
                yield return new WaitForSeconds(45f);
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
        readonly List<Vector3> wavePositions = new List<Vector3>(40);
        int pending;
        int baseCount, wave = 1; float emptyAt = -1f;
        const int CoopWaveSize=10;
        const float CoopDuration=1800f;
        bool onlineCoop, coopFinal, coopVictory;
        float coopStarted=-1f, nextCoopSpawn;
        int coopKilled, coopWaveEpoch;
        readonly List<EnemyAI> coopWaveBots=new List<EnemyAI>(CoopWaveSize);
        readonly HashSet<EnemyAI> coopKilledBots=new HashSet<EnemyAI>();
        internal bool CoopVictory => onlineCoop && coopVictory;
        internal byte CoopPhase => !onlineCoop || coopStarted<0f ? (byte)0 : coopVictory ? (byte)3 : coopFinal ? (byte)2 : (byte)1;
        internal int CoopWave => wave;
        internal int CoopKilled => coopKilled;
        internal int CoopSeconds => coopStarted<0f ? (int)CoopDuration :
            Mathf.Max(0,Mathf.CeilToInt(CoopDuration-(Time.unscaledTime-coopStarted)));

        internal void SetOnlineWave(bool active, bool online)
        {
            onlineCoop=online; enabled=active;
            pending=0; emptyAt=-1f; wave=Wave=1;
            coopStarted=-1f; nextCoopSpawn=0f;
            coopFinal=coopVictory=false; coopKilled=0; coopWaveEpoch++;
            coopWaveBots.Clear(); coopKilledBots.Clear(); wavePositions.Clear();
            if(active && !online) SpawnWave(ConfiguredCount);
        }

        void StartCoopWave(bool final)
        {
            coopFinal=final; coopKilled=0; coopWaveEpoch++;
            coopWaveBots.Clear(); coopKilledBots.Clear(); emptyAt=-1f;
            nextCoopSpawn=Time.unscaledTime;
            SpawnWave(CoopWaveSize);
        }

        void TickCoop()
        {
            if(coopVictory)return;
            if(coopStarted<0f)
            {
                if(!Net.NetLobby.CoopPlayersLanded)return;
                coopStarted=Time.unscaledTime;
                StartCoopWave(false);
            }
            // Replace a missing, uncredited spawn rather than counting it as a kill.
            for(int i=coopWaveBots.Count-1;i>=0;i--)
            {
                EnemyAI bot=coopWaveBots[i];
                if(bot)continue;
                if(!coopKilledBots.Contains(bot))pending++;
                coopWaveBots.RemoveAt(i);
            }
            if(pending>0)
            {
                if(Time.unscaledTime>=nextCoopSpawn && Net.NetLobby.CoopSpawnCenter(out Vector3 centre))
                {
                    nextCoopSpawn=Time.unscaledTime+.25f;
                    SpawnNext(centre);
                }
                return;
            }
            if(coopKilled<CoopWaveSize)return;
            if(coopFinal){coopVictory=true;enabled=false;return;}
            if(emptyAt<0f)emptyAt=Time.unscaledTime;
            if(Time.unscaledTime-emptyAt<6f)return;
            wave++;Wave=wave;
            // Finish the current live wave; the first new wave after 30 minutes is the final ten.
            StartCoopWave(CoopSeconds<=0);
        }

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
            if(onlineCoop){TickCoop();return;}
            if (pc == null || pc.Dropping || Time.timeScale <= 0f) return;
            if (pending > 0)
            {
                if (pc.GroundedNow) SpawnNext(pc.transform.position);
                return;
            }
            if (EnemyAI.AliveCount == 0)
            {
                if (emptyAt < 0f) emptyAt = Time.time;
                else if (Time.time - emptyAt > 6f)
                {
                    wave++; Wave = wave; emptyAt = -1f;
                    SpawnWave(Mathf.Min(onlineCoop ? 10 : 40, ConfiguredCount + (wave - 1) * 2));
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
                float distance = Random.Range(minDistance, onlineCoop ? 65f : maxDistance);
                Vector3 candidate = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                candidate.x = Mathf.Clamp(candidate.x, -1970f, 1970f);
                candidate.z = Mathf.Clamp(candidate.z, -1970f, 1970f);
                candidate.y = IslandTerrainStreamer.SampleHeight(candidate.x, candidate.z);

                if (!IsEncounterPointClear(candidate, center, taken, worldMask, crowdRadiusSqr))
                    continue;

                point = candidate;
                return true;
            }

            // Second pass: deterministic alternatives. Never force-spawn inside a wall
            // just because random sampling failed (for example, in a dense building block).
            for (int ring = 0; ring < (onlineCoop ? 10 : 3); ring++)
            {
                float distance = minDistance + ring * 8f;
                for (int slice = 0; slice < 16; slice++)
                {
                    float angle = slice * 22.5f + ring * 11.25f;
                    Vector3 candidate = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                    candidate.x = Mathf.Clamp(candidate.x, -1970f, 1970f);
                    candidate.z = Mathf.Clamp(candidate.z, -1970f, 1970f);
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
            if (candidate.y < -.1f || River.Distance(candidate.x,candidate.z)<16f ||
                !Physics.Raycast(candidate+Vector3.up*.5f,Vector3.down,out var floor,.9f,worldMask,QueryTriggerInteraction.Ignore) ||
                floor.normal.y<.82f || !IslandTerrainStreamer.IsTerrain(floor.collider)) return false;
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
            wavePositions.Clear();
            pending=n;
        }

        void SpawnNext(Vector3 centre)
        {
            if(!onlineCoop)pending--;
            if (!FindEncounterPoint(centre, wavePositions, out Vector3 p))
            {
                if(!onlineCoop)Debug.LogWarning("[EnemyDirector] No clear spawn point found; skipped enemy");
                return;
            }
            if(onlineCoop)pending--;
            wavePositions.Add(p);
            float r = Random.value;
            var skill = r < .5f ? EnemySkill.Rookie : r < .85f ? EnemySkill.Regular : EnemySkill.Veteran;
            var go = new GameObject("Enemy");
            go.transform.SetParent(root);
            go.transform.position = p;
            go.transform.rotation = Quaternion.Euler(0, Random.value * 360f, 0);
            EnemyAI spawned=go.AddComponent<EnemyAI>();
            spawned.Setup(skill,pc,playerHp);
            if(onlineCoop)
            {
                int epoch=coopWaveEpoch;
                coopWaveBots.Add(spawned);
                spawned.BotHealthComponent.Died+=(h,source)=>{
                    if(onlineCoop && epoch==coopWaveEpoch && coopKilledBots.Add(spawned))coopKilled++;
                };
            }
        }
    }
}

